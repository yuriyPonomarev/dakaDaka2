#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;

namespace Emberdelve.Player
{
    // Only the authored inspection scenes have PhysX colliders for visibility and ground.
    internal static class PreviewQueries
    {
        internal static bool LandingClear(Vector3 point) =>
            !Physics.CheckCapsule(point + Vector3.up * .38f, point + Vector3.up * 1.44f,
                .36f, Physics.AllLayers, QueryTriggerInteraction.Ignore);

        internal static bool Visible(Vector3 from, Vector3 to, LayerMask mask, float tolerance)
        {
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            return distance <= tolerance ||
                !Physics.Raycast(from, delta / distance, distance - tolerance, mask, QueryTriggerInteraction.Ignore);
        }

        internal static bool GroundAmmo(Vector3 terminal, int levelMask, out Vector3 position)
        {
            position = default;
            if (float.IsInfinity(terminal.sqrMagnitude) || float.IsNaN(terminal.sqrMagnitude)) return false;
            if (!Physics.Raycast(terminal + Vector3.up * .15f, Vector3.down, out var hit, 100f,
                    levelMask, QueryTriggerInteraction.Ignore) || hit.normal.y < .45f) return false;
            position = hit.point + Vector3.up * .055f;
            return true;
        }
    }
}
#endif
