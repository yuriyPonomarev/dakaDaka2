using UnityEngine;

namespace Emberdelve.Art
{
    /// <summary>Standalone visual preview. A combat controller can supply its chosen target.</summary>
    [DisallowMultipleComponent]
    public sealed class CinderSacristanCastPreview : MonoBehaviour
    {
        public Transform target;
        public Animator animator;
        public Transform castPalm;
        public Transform fireball;
        [Min(0.1f)] public float flightSeconds = 25f / 30f;
        [Min(0f)] public float recoverySeconds = 1.2f;

        private const float Release = 31f / 30f;
        private const float ClipDuration = 64f / 30f;
        private static readonly int CastState = Animator.StringToHash("Base Layer.Cast");
        private static readonly Vector3 Gravity = Vector3.down * 9.81f;
        private Vector3 origin;
        private Vector3 velocity;
        private Vector3 shotScale;
        private Transform activeTarget;
        private float startTime;
        private float nextCast;
        private float duration;
        private bool casting;
        private bool released;

        private void Awake()
        {
            if (!animator || !castPalm || !fireball)
            {
                enabled = false;
                return;
            }

            shotScale = fireball.localScale;
            animator.applyRootMotion = false;
            animator.speed = 0f;
            fireball.gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            casting = false;
            if (fireball) fireball.gameObject.SetActive(false);
            if (animator) animator.speed = 0f;
        }

        private void Update()
        {
            if (casting || Time.time < nextCast) return;

            activeTarget = target;
            if (!activeTarget && Camera.main) activeTarget = Camera.main.transform;
            if (!activeTarget) return;

            Vector3 facing = Vector3.ProjectOnPlane(activeTarget.position - transform.position, Vector3.up);
            if (facing.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(facing);

            startTime = Time.time;
            casting = true;
            released = false;
            animator.speed = 1f;
            animator.Play(CastState, 0, 0f);
        }

        private void LateUpdate()
        {
            if (!casting) return;
            float elapsed = Time.time - startTime;
            if (!released && !activeTarget)
            {
                Finish();
                return;
            }

            if (!released)
            {
                float growth = Mathf.Clamp01((elapsed - 7f / 30f) / 0.4f);
                fireball.gameObject.SetActive(growth > 0f);
                fireball.position = castPalm.position;
                fireball.rotation = Quaternion.identity;
                fireball.localScale = shotScale * growth;

                if (elapsed < Release) return;
                origin = castPalm.position;
                duration = Mathf.Max(0.1f, flightSeconds);
                velocity = (activeTarget.position - origin - 0.5f * Gravity * duration * duration) / duration;
                released = true;
            }

            float t = Mathf.Clamp(elapsed - Release, 0f, duration);
            fireball.position = origin + velocity * t + 0.5f * Gravity * t * t;
            Vector3 trail = -(velocity + Gravity * t);
            if (trail.sqrMagnitude > 0.001f)
                fireball.rotation = Quaternion.FromToRotation(Vector3.up, trail);
            if (elapsed >= Release + duration) fireball.gameObject.SetActive(false);
            if (elapsed >= Mathf.Max(ClipDuration, Release + duration)) Finish();
        }

        private void Finish()
        {
            casting = false;
            animator.speed = 0f;
            fireball.gameObject.SetActive(false);
            nextCast = Time.time + recoverySeconds;
        }
    }
}
