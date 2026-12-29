using UnityEngine;
using Emberdelve.Core;
using Emberdelve.Data;

namespace Emberdelve.Combat
{
    /// <summary>
    /// Purely cosmetic arrow: a primitive that flies from muzzle to the resolved endpoint.
    /// It carries no damage. When real weapon/art prefabs replace it, only this class changes.
    /// D2: an authority-driven arrow has NO ballistics of its own. The combat authority simulates the flight (fixed
    /// steps, gravity, walls) and places the arrow every frame with <see cref="MoveAuthoritative"/>, between the last
    /// two simulated positions, and ends it with <see cref="FinishAuthoritative"/>; the straight-line mover in Update is
    /// only the legacy path for arrows spawned without an authority.
    /// </summary>
    public sealed class ProjectileVisual : MonoBehaviour
    {
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Listen()
        {
            GameEvents.FlightStarted -= OnFlight;
            GameEvents.FlightStarted += OnFlight;
        }

        private static void OnFlight(GameEvents.FlightTrack track, Vector3 start, Vector3 end, WeaponData weapon)
        {
            var arrow = SpawnArrow(start, end, weapon, true);
            if (!arrow) return;
            track.Moved += (point, direction) => { if (arrow) arrow.MoveAuthoritative(point, direction); };
            track.Ended += (point, body, burst) => { if (arrow) arrow.FinishAuthoritative(point, body, burst); };
        }

        private Vector3 _target;
        private float _speed;
        private float _visualLength;
        private float _stuckFor;
        private bool _authorityDriven;
        private IProjectileBurst _burst;
        private bool _finished;

        public Vector3 TipPosition => transform.position + transform.forward * (_visualLength * 0.5f);

        public static ProjectileVisual SpawnArrow(Vector3 start, Vector3 end, WeaponData weapon, bool authorityDriven = false)
        {
            if (weapon == null) return null;

            Vector3 delta = end - start;
            if (delta.sqrMagnitude < 0.0001f) return null;

            if (weapon.projectilePrefab != null)
            {
                // A spell projectile (a monster's fireball): its own model, placed by its centre, bursting where the flight ends.
                GameObject model = Instantiate(weapon.projectilePrefab);
                model.name = weapon.projectilePrefab.name + "_Visual";
                ProjectileVisual flying = model.AddComponent<ProjectileVisual>();
                flying.Configure(start, delta.normalized, end, Mathf.Max(2f, weapon.projectileSpeed), 0f);
                flying._authorityDriven = authorityDriven;
                flying._burst = model.GetComponent<IProjectileBurst>();
                return flying;
            }

            float length = Mathf.Max(0.2f, weapon.projectileLength);
            GameObject arrow = CreateModel(weapon, length);
            arrow.name = "Arrow_Visual";
            MakeFlightReadable(arrow, weapon, length);

            ProjectileVisual visual = arrow.AddComponent<ProjectileVisual>();
            visual.Configure(start, delta.normalized, end, Mathf.Max(2f, weapon.projectileSpeed), length);
            visual._authorityDriven = authorityDriven;
            return visual;
        }

        // A 1.2 cm shaft at 40 m/s is a few pixels for a few frames. In flight the model is drawn thicker than the nocked or stuck
        // arrow and leaves a short pale streak; both are cosmetic (the authority's collision radius is weapon data).
        private const float FlightThickness = 2.2f;
        private const float StreakSeconds = 0.28f;
        private const float StreakWidth = 0.06f;

        private static void MakeFlightReadable(GameObject arrow, WeaponData weapon, float length)
        {
            arrow.transform.localScale = new Vector3(FlightThickness, FlightThickness, 1f);
            if (weapon.projectileTrailMaterial == null) return;

            var tail = new GameObject("FlightStreak");
            tail.transform.SetParent(arrow.transform, false);
            tail.transform.localPosition = new Vector3(0f, 0f, -length * 0.5f);
            int ignore = LayerMask.NameToLayer("Ignore Raycast");
            if (ignore >= 0) tail.layer = ignore;
            TrailRenderer streak = tail.AddComponent<TrailRenderer>();
            streak.sharedMaterial = weapon.projectileTrailMaterial;
            streak.time = StreakSeconds;
            streak.minVertexDistance = 0.05f;
            streak.widthMultiplier = 1f;
            streak.widthCurve = new AnimationCurve(new Keyframe(0f, StreakWidth), new Keyframe(1f, 0f));
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.95f, 0.80f), 0f), new GradientColorKey(new Color(1f, 0.80f, 0.55f), 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            streak.colorGradient = gradient;
            streak.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            streak.receiveShadows = false;
            streak.autodestruct = false;
        }

        // ECS may roll a shot back or move it to another buffer slot. Its streak is
        // sampled from the current trajectory, never from the previous pool occupant.
        public static GameObject CreateFlightModel(WeaponData weapon)
        {
            float length = weapon ? Mathf.Max(.2f, weapon.projectileLength) : .85f;
            if (weapon && AmmunitionGeometry.KindOf(weapon) == AmmunitionKind.Arrow)
                length = AmmunitionGeometry.NockedArrowLength;
            var model = CreateModel(weapon, length);
            // Flight points denote the tip, not the midpoint of the shaft.
            foreach (Transform child in model.transform)
                child.localPosition -= Vector3.forward * (length * .5f);
            model.transform.localScale = new Vector3(FlightThickness, FlightThickness, 1f);
            if (!weapon || !weapon.projectileTrailMaterial) return model;
            var line = model.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = weapon.projectileTrailMaterial;
            line.startWidth = StreakWidth;
            line.endWidth = 0f;
            line.startColor = new Color(1f, .95f, .80f, .95f);
            line.endColor = new Color(1f, .80f, .55f, 0f);
            line.positionCount = 9;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return model;
        }

        private static Material _fallbackMaterial;

        /// <summary>Shared cosmetic model centered on its length, pointing along local +Z: the weapon's arrow or, for a crossbow, its
        /// bolt (<see cref="AmmunitionGeometry"/>). Visual thickness is independent of the authority's collision radius.</summary>
        public static GameObject CreateModel(WeaponData weapon, float length)
        {
            var root = new GameObject("ProjectileModel");
            Material fallback = weapon != null ? weapon.shaftMaterial : null;
            if (fallback == null && AmmunitionGeometry.Material == null)
            {
                if (_fallbackMaterial == null)
                {
                    _fallbackMaterial = new Material(Shader.Find("Emberdelve/Lit Speckle"));
                    _fallbackMaterial.name = "ProjectileFallback";
                    _fallbackMaterial.SetColor("_BaseColor", new Color(.32f, .25f, .16f));
                }
                fallback = _fallbackMaterial;
            }
            GameObject model = AmmunitionGeometry.CreateModel(root.transform, AmmunitionGeometry.KindOf(weapon), length, fallback);
            model.transform.localPosition = new Vector3(0f, 0f, -length * .5f);   // nock at the back end, point at the front end
            int ignore = LayerMask.NameToLayer("Ignore Raycast");
            foreach (Transform child in root.GetComponentsInChildren<Transform>())
                if (ignore >= 0) child.gameObject.layer = ignore;
            return root;
        }

        /// <summary>Places the arrow tip at a point of the authority's simulated flight, pointing along its direction of travel.</summary>
        public void MoveAuthoritative(Vector3 position, Vector3 direction)
        {
            SetTipPose(position, direction);
        }

        /// <summary>Ends the flight at <paramref name="position"/>. A spell model bursts there (it then removes itself); an arrow is removed.</summary>
        /// <param name="onBody">The flight ended in a body, a guard or a shield (a burst on a body leaves no fire on the floor).</param>
        /// <param name="burst">False when the flight is dropped without an impact (the authority is going away).</param>
        public void FinishAuthoritative(Vector3 position, bool onBody = false, bool burst = true)
        {
            if (_finished) return;
            _finished = true;
            SetTipPose(position, transform.forward);
            if (burst && _burst != null)
            {
                Destroy(this);
                _burst.Burst(position, onBody);
                return;
            }
            Destroy(gameObject);
        }

        private void Configure(Vector3 start, Vector3 direction, Vector3 end, float speed, float visualLength)
        {
            _visualLength = visualLength;
            SetTipPose(start, direction);
            _target = end;
            _speed = speed;
        }

        private void SetTipPose(Vector3 tip, Vector3 direction)
        {
            if (direction.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(direction);
            transform.position = tip - transform.forward * (_visualLength * 0.5f);
        }

        private void Update()
        {
            if (_authorityDriven) return;
            Vector3 current = TipPosition;
            Vector3 delta = _target - current;

            if (delta.sqrMagnitude <= 0.0001f)
            {
                _stuckFor += Time.deltaTime;
                if (_stuckFor > 1.2f) Destroy(gameObject);
                return;
            }

            float step = Mathf.Min(delta.magnitude, _speed * Time.deltaTime);
            Vector3 next = current + delta.normalized * step;
            SetTipPose(next, delta.normalized);
        }
    }
}
