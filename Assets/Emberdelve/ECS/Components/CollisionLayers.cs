using System;
using Unity.Physics;

namespace Emberdelve.Components
{
    public static class LegacyLayers
    {
        public const string Level = "Emv_Level";
        public const string Player = "Emv_Player";
        public const string Interact = "Emv_Interact";
    }

    [Flags]
    public enum CollisionLayers : uint
    {
        None = 0,
        World = 1u << 0,
        Body = 1u << 1,
        Hitbox = 1u << 2,
        Interact = 1u << 3,
        Projectile = 1u << 4
    }

    // DOTS tests both sides of each pair. Interact and Hitbox are queries/triggers only,
    // never solid obstacles. A projectile checks level geometry and both combat proxies.
    public static class CollisionMatrix
    {
        public static CollisionFilter For(CollisionLayers layer) => new CollisionFilter
        {
            BelongsTo = (uint)layer,
            CollidesWith = (uint)(layer switch
            {
                CollisionLayers.World => CollisionLayers.Body | CollisionLayers.Projectile,
                CollisionLayers.Body => CollisionLayers.World | CollisionLayers.Body |
                                        CollisionLayers.Interact | CollisionLayers.Projectile,
                CollisionLayers.Hitbox => CollisionLayers.Projectile,
                CollisionLayers.Interact => CollisionLayers.Body,
                CollisionLayers.Projectile => CollisionLayers.World | CollisionLayers.Body | CollisionLayers.Hitbox,
                _ => CollisionLayers.None
            })
        };
    }
}
