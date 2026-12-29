using System.Collections.Generic;
using UnityEngine;
using Emberdelve.Core;

namespace Emberdelve.Combat
{
    /// <summary>
    /// One body part of a target in world space: a capsule (segment A-B plus radius; a sphere when A == B)
    /// tagged with the location it counts as. This plain value is all the authority's sweep needs, so a server
    /// or a fixture can supply shapes without any GameObject.
    /// </summary>
    public readonly struct HitShape
    {
        public readonly HitLocation Location;
        public readonly Vector3 A;
        public readonly Vector3 B;
        public readonly float Radius;

        public HitShape(HitLocation location, Vector3 a, Vector3 b, float radius)
        {
            Location = location;
            A = a;
            B = b;
            Radius = radius;
        }
    }

    /// <summary>
    /// A combat entity that exposes its hit volumes. The swept melee can only strike entities that implement
    /// this: the volumes ARE the hit boxes (the old physics colliders are untouched and keep serving movement,
    /// ranged raycasts and interaction).
    /// </summary>
    public interface IHitShapeProvider
    {
        /// <summary>Appends the entity's CURRENT world-space hit shapes.</summary>
        void CollectHitShapes(List<HitShape> shapes);
    }
}
