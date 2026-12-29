using UnityEngine;

namespace Emberdelve.Art
{
    /// <summary>
    /// The Ember Keeper's thrown ball of lightning: the Flight loop while it flies, the Explode clip
    /// where it meets the floor or a body. This is the visual and a standalone flight for review;
    /// in a raid the server owns the projectile and its contact and only calls <see cref="Burst"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EmberKeeperFireball : MonoBehaviour, Emberdelve.Combat.IProjectileBurst
    {
        public static readonly int ExplodeTrigger = Animator.StringToHash("Explode");

        public Animator animator;
        public Transform ballBone;
        public Transform flashBone;
        [Tooltip("The low blaze of the burst: it keeps the light on while the fire burns.")]
        public Transform fireBone;
        public Light glow;
        [Tooltip("The parts of the burst that belong to a floor (the wave of fire, the small fires it leaves); hidden for a hit on a body.")]
        public Renderer[] groundOnly;
        [Min(0f)] public float flightIntensity = 2.4f;
        [Min(0f)] public float burstIntensity = 16f;
        [Min(0f)] public float fireIntensity = 9f;
        [Min(0.01f)] public float radius = 0.085f;
        [Min(0.1f)] public float burstSeconds = 1.8f;
        [Min(0.5f)] public float lifeSeconds = 6f;
        public LayerMask contactMask = ~0;

        public bool Flying { get; private set; }
        public bool Bursting { get; private set; }
        public bool Finished { get; private set; }
        public float FlightSeconds { get; private set; }
        public Vector3 ContactPoint { get; private set; }
        public Collider ContactCollider { get; private set; }
        public bool ContactOnGround { get; private set; }

        private Vector3 velocity;
        private Transform thrower;
        private float burstAge;
        private EmberKeeperImpactVisibility impactVisibility;

        /// <summary>Starts a free ballistic flight; colliders under <paramref name="from"/> are passed through.</summary>
        public void Launch(Vector3 startVelocity, Transform from)
        {
            if (impactVisibility) impactVisibility.enabled = false;
            velocity = startVelocity;
            thrower = from;
            Flying = true;
            Bursting = Finished = false;
            FlightSeconds = 0f;
        }

        /// <summary>Stops the ball at <paramref name="point"/> and plays the burst: a round ball of fire centred on the contact, kept upright
        /// so its tongues curl up; on a floor the floor itself hides the lower half.</summary>
        public void Burst(Vector3 point, Collider met = null, bool onGround = true)
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            => BurstAt(point, met, onGround, !onGround && met && met.GetComponentInParent<Emberdelve.Player.IPreviewHealth>() != null);
#else
            => BurstAt(point, met, onGround, false);
#endif

        private void BurstAt(Vector3 point, Collider met, bool onGround, bool onBody)
        {
            if (Bursting || Finished) return;
            ContactOnGround = onGround;
            if (groundOnly != null)
                foreach (Renderer part in groundOnly)
                    if (part) part.enabled = onGround;
            Flying = false;
            Bursting = true;
            burstAge = 0f;
            if (Application.isPlaying)
            {
                Emberdelve.Feedback.SceneAudio.StopAttached(transform);
                Emberdelve.Components.LocalCues.Play(Emberdelve.Feedback.WorldSound.FireballBurst, point, 1f);
            }
            ContactPoint = point;
            ContactCollider = met;
            transform.SetPositionAndRotation(point, Quaternion.identity);
            if (onBody)
            {
                if (!impactVisibility) impactVisibility = gameObject.AddComponent<EmberKeeperImpactVisibility>();
                impactVisibility.enabled = true;
            }
            if (animator) animator.SetTrigger(ExplodeTrigger);
        }

        /// <summary>
        /// In a raid the combat authority flies the ball (WeaponData.projectilePrefab) and calls this where the flight ends. A burst on
        /// anything but a body counts as on the floor when there is floor right under the point; on a wall it leaves no floor fire.
        /// </summary>
        void Emberdelve.Combat.IProjectileBurst.Burst(Vector3 point, bool onBody)
        {
            bool floor = !onBody && Physics.Raycast(point + Vector3.up * 0.2f, Vector3.down, 0.6f, contactMask, QueryTriggerInteraction.Ignore);
            BurstAt(point, null, floor, onBody);
        }

        /// <summary>The ball roars while it flies (the cue follows it and stops when it bursts).</summary>
        private void Start()
        {
            if (Application.isPlaying && !Bursting && !Finished)
                Emberdelve.Feedback.SceneAudio.PlayAttached(Emberdelve.Feedback.WorldSound.FireballFlight, transform, Vector3.zero, .8f);
        }

        private void Update() => Step(Time.deltaTime);

        private void LateUpdate() => ApplyGlow();

        /// <summary>One step of flight or burst; public so an Edit Mode review can step it by hand.</summary>
        public void Step(float dt)
        {
            if (Finished || dt <= 0f) return;
            if (Bursting)
            {
                burstAge += dt;
                if (burstAge >= burstSeconds) End();
                return;
            }
            if (!Flying) return;

            Vector3 from = transform.position;
            Vector3 move = velocity * dt + 0.5f * dt * dt * Physics.gravity;
            velocity += Physics.gravity * dt;
            FlightSeconds += dt;
            float distance = move.magnitude;
            if (distance > 1e-5f)
            {
                PhysicsScene physics = gameObject.scene.GetPhysicsScene();
                Vector3 direction = move / distance;
                float travelled = 0f;
                // A few casts at most: each one either lands the ball or steps past a collider of the thrower.
                for (int i = 0; i < 4 && travelled < distance; i++)
                {
                    if (!physics.SphereCast(from + direction * travelled, radius, direction, out RaycastHit hit,
                            distance - travelled, contactMask, QueryTriggerInteraction.Ignore))
                        break;
                    if (thrower && hit.collider.transform.IsChildOf(thrower))
                    {
                        travelled += hit.distance + 0.02f;
                        continue;
                    }
                    Burst(from + direction * (travelled + hit.distance), hit.collider, hit.normal.y > 0.6f);
                    return;
                }
            }
            transform.position = from + move;
            if (FlightSeconds >= lifeSeconds) End();
        }

        /// <summary>Light from the bones: the ball's own glow in flight, the flash of the burst, then its fire.</summary>
        public void ApplyGlow()
        {
            if (!glow) return;
            float ball = ballBone ? EmberKeeperFire.BoneStrength(ballBone) : 0f;
            float flash = flashBone ? EmberKeeperFire.BoneStrength(flashBone) : 0f;
            float fire = fireBone ? EmberKeeperFire.BoneStrength(fireBone) : 0f;
            glow.intensity = flightIntensity * Mathf.Min(ball, 1.6f) + burstIntensity * flash / 4.2f + fireIntensity * fire / 4f;
            glow.enabled = glow.intensity > 0.01f;
        }

        private void End()
        {
            Flying = Bursting = false;
            Finished = true;
            if (Application.isPlaying) Destroy(gameObject);
            else gameObject.SetActive(false);
        }
    }
}
