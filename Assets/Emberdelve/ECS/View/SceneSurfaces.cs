using UnityEngine;

namespace Emberdelve.View
{
    // Sample the rendered level for acoustic occlusion and authoring previews.
    // These rays never decide a hit, movement or an interaction.
    public static class SceneSurfaces
    {
        public static bool BlocksSound(Vector3 source, Vector3 listener, int mask)
        {
            Vector3 offset = listener - source;
            float distance = offset.magnitude;
            if (distance <= .16f || mask == 0) return false;
            // Do not let an impact on the near side of a wall occlude itself.
            Vector3 direction = offset / distance;
            return Physics.Raycast(source + direction * .08f, direction, distance - .16f, mask,
                QueryTriggerInteraction.Ignore);
        }

        public static bool HasRoof(Vector3 position, int mask) =>
            Physics.Raycast(position, Vector3.up, 14f, mask, QueryTriggerInteraction.Ignore);

        public static bool FindFooting(Vector3 position, int mask, out Vector3 point, out Component support)
        {
            if (Physics.Raycast(position + Vector3.up * .25f, Vector3.down, out var hit,
                    .55f, mask, QueryTriggerInteraction.Ignore) && hit.normal.y >= .55f)
            {
                point = hit.point;
                support = hit.collider;
                return true;
            }
            point = default;
            support = null;
            return false;
        }
    }
}
