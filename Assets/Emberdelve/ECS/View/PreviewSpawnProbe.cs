#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Core;
using UnityEngine;

namespace Emberdelve.Flow
{
    internal static class PreviewSpawnProbe
    {
        internal static bool TryPlacement(Vector3 position, Vector3 facing, int levelMask,
            INavigationGrid grid, Vector3 size, out Vector3 ground, out string reason)
        {
            ground = default;
            Vector3 forward = Vector3.ProjectOnPlane(facing, Vector3.up).normalized;
            Physics.SyncTransforms();
            reason = "No clear floor ahead. Move into an open area.";
            for (float distance = 2.8f; distance >= 1.6f; distance -= .35f)
            {
                Vector3 ahead = position + forward * distance;
                if (Physics.SphereCast(position + Vector3.up * .8f, .16f, forward, out _, distance,
                        levelMask, QueryTriggerInteraction.Ignore)) continue;
                if (!Physics.Raycast(ahead + Vector3.up * .8f, Vector3.down, out var floorHit, 1.8f,
                        levelMask, QueryTriggerInteraction.Ignore) || floorHit.normal.y < .75f) continue;
                var cell = grid.CellFromWorld(floorHit.point);
                if (!grid.IsWalkable(cell.x, cell.y)) continue;
                if (Physics.CheckBox(floorHit.point + Vector3.up * (size.y * .5f + .07f), size * .5f,
                        Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore)) continue;
                ground = floorHit.point;
                return true;
            }
            return false;
        }
    }
}
#endif
