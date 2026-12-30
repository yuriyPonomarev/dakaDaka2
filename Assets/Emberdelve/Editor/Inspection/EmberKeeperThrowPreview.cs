using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberdelve.Art
{
    /// <summary>
    /// Standalone review of the Ember Keeper's attacks: it plays its throws in turn (the overhand one on
    /// a low arc, the underhand one on a high arc) and, at the frame the clip lets go of the ball in the
    /// hand, launches the real projectile at the target (or at the floor ahead). Not gameplay: the raid's
    /// enemy logic will decide target, attack, damage and contact.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EmberKeeperThrowPreview : MonoBehaviour
    {
        [Serializable]
        public struct Throw
        {
            [Tooltip("Animator trigger and state name of the attack.")]
            public string trigger;
            [Range(5f, 75f)] public float launchAngle;
            [Min(1f)] public float seconds;
        }

        public Animator animator;
        [Tooltip("The Fireball bone: the clip keeps the ball here while it is in the hand and collapses the bone at the release.")]
        public Transform heldBall;
        public EmberKeeperFireball projectile;
        public Transform target;
        [Min(0f)] public float aimHeight = 1.2f;
        [Tooltip("Without a target the ball is thrown at the floor this far ahead.")]
        [Min(1f)] public float flatRange = 8f;
        [Min(0f)] public float pauseSeconds = 1.2f;
        public Throw[] throws =
        {
            new Throw { trigger = "Attack", launchAngle = 24f, seconds = 3.1f },
            new Throw { trigger = "AttackUnderhand", launchAngle = 50f, seconds = 3.4f },
        };

        public EmberKeeperFireball Last { get; private set; }
        public string LastTrigger { get; private set; }
        public float ReleaseSeconds { get; private set; } = -1f;
        public Vector3 ReleasePoint { get; private set; }
        public Vector3 ReleaseVelocity { get; private set; }

        private float clock;
        private int next;
        private Throw current;
        private bool attacking;
        private bool held;
        private bool released;
        private Vector3 heldPoint;

        private void OnEnable()
        {
            clock = 0f;
            next = 0;
            attacking = held = released = false;
        }

        private void LateUpdate() => Step(Time.deltaTime);

        /// <summary>One step after the Animator has posed the rig; public so an Edit Mode review can step it by hand.</summary>
        public void Step(float dt)
        {
            if (!animator || !heldBall || !projectile || throws == null || throws.Length == 0) return;
            clock += dt;
            if (!attacking)
            {
                if (clock < pauseSeconds) return;
                current = throws[next % throws.Length];
                next++;
                attacking = true;
                held = released = false;
                clock = 0f;
                Vector3 facing = target ? Vector3.ProjectOnPlane(target.position - transform.position, Vector3.up) : Vector3.zero;
                if (facing.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(facing);
                animator.SetTrigger(current.trigger);
                return;
            }

            if (!released)
            {
                bool inHand = EmberKeeperFire.BoneStrength(heldBall) > 0.5f;
                if (inHand)
                {
                    held = true;
                    heldPoint = heldBall.position;
                }
                else if (held)
                {
                    released = true;
                    Launch();
                }
            }
            if (clock >= current.seconds)
            {
                attacking = false;
                clock = 0f;
            }
        }

        private void Launch()
        {
            Vector3 aim = target ? target.position + Vector3.up * aimHeight : transform.position + transform.forward * flatRange;
            Vector3 flat = Vector3.ProjectOnPlane(aim - heldPoint, Vector3.up);
            float distance = Mathf.Max(0.5f, flat.magnitude);
            float rise = aim.y - heldPoint.y;
            float angle = current.launchAngle * Mathf.Deg2Rad;
            float fall = distance * Mathf.Tan(angle) - rise;
            if (fall <= 0.05f)
            {
                // The target is above this arc: steepen until the arc reaches it.
                angle = Mathf.Atan2(rise + 0.5f, distance);
                fall = distance * Mathf.Tan(angle) - rise;
            }
            float g = Mathf.Abs(Physics.gravity.y);
            float cos = Mathf.Cos(angle);
            float speed = Mathf.Sqrt(g * distance * distance / (2f * cos * cos * fall));

            LastTrigger = current.trigger;
            ReleaseSeconds = clock;
            ReleasePoint = heldPoint;
            ReleaseVelocity = flat.normalized * (speed * cos) + Vector3.up * (speed * Mathf.Sin(angle));
            Last = Instantiate(projectile, heldPoint, Quaternion.identity);
            if (Last.gameObject.scene != gameObject.scene)
                SceneManager.MoveGameObjectToScene(Last.gameObject, gameObject.scene);
            Last.Launch(ReleaseVelocity, transform);
        }
    }
}
