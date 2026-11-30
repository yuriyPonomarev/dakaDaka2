using UnityEngine;

namespace DakaDaka.CryptDemo
{
    /// <summary>
    /// Turns the giant hanging skull of the mini-map's stepped altar to look at the player: full yaw, a limited tilt,
    /// at a slow heavy turn rate. Sits on a pivot at the skull's crown, where its chains meet, so the chains stay
    /// attached however it turns. Presentation only (no gameplay effect); runs in Play, not in the Editor.
    /// </summary>
    public sealed class CryptSkullGaze : MonoBehaviour
    {
        [Tooltip("Degrees per second.")] public float turnSpeed = 32f;
        [Tooltip("Largest tilt down toward a player below, degrees.")] public float maxDown = 40f;
        [Tooltip("Largest tilt up toward a player above, degrees.")] public float maxUp = 12f;
        [Tooltip("The skull only notices the player within this distance, metres.")] public float range = 40f;

        private Camera _eye;

        void LateUpdate()
        {
            if (!Application.isPlaying) return;
            if (_eye == null || !_eye.isActiveAndEnabled)
            {
                _eye = Camera.main;
                if (_eye == null) _eye = FindAnyObjectByType<Camera>();
                if (_eye == null) return;
            }
            // look from the eyes, not from the crown pivot: the face sits below and in front of it
            Vector3 eyes = transform.position + transform.rotation * new Vector3(0f, -2.9f, 1.8f);
            Vector3 d = _eye.transform.position - eyes;
            if (d.sqrMagnitude < 0.01f || d.sqrMagnitude > range * range) return;
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float down = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
            Quaternion want = Quaternion.Euler(Mathf.Clamp(down, -maxUp, maxDown), yaw, 0f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * Time.deltaTime);
        }
    }
}
