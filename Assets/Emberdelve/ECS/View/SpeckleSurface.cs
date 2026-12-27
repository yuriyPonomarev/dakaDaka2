using System.Collections.Generic;
using UnityEngine;

namespace Emberdelve.Player
{
    /// <summary>
    /// The facet speckle's own surface coordinate for a mesh whose texture UV is stretched (FacetSpeckle.hlsl EmberSpeckleCoord). The
    /// Lit Speckle shader keys its grain to the texture UV and fades it out where that UV is stretched past 2:1 (gone at 4:1), as on
    /// floors seen edge-on; the procedural bow wraps its texture round limbs a few centimetres across (3:1 at the riser, 8:1 at the
    /// tips), so it had no speckle (owner, 8 Dec 2026). Such a mesh carries its rest position in UV3, flagged by w = 2, and the
    /// shader keys the grain to it instead; the texture keeps its UV.
    /// </summary>
    public static class SpeckleSurface
    {
        /// <summary>UV3 w that marks a rest position (a mesh without UV3 reads 0 or 1).</summary>
        public const float RestFlag = 2f;

        /// <summary>Writes the rest position of every vertex (mesh space, before any bend) into UV3.</summary>
        public static void SetRest(Mesh mesh, IList<Vector3> rest)
        {
            if (mesh == null || rest == null) return;
            var coords = new List<Vector4>(rest.Count);
            for (int i = 0; i < rest.Count; i++) coords.Add(new Vector4(rest[i].x, rest[i].y, rest[i].z, RestFlag));
            mesh.SetUVs(3, coords);
        }
    }
}
