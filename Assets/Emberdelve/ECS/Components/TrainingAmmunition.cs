namespace Emberdelve.Combat
{
    /// <summary>One weapon's ammunition as the loadout reports it.</summary>
    public struct KitAmmoSeed
    {
        public string WeaponId;
        public string PoolId;
        public string ReserveId;
        public int MagazineSize;
        public float ReloadTime;
        public int Magazine;
        public int Reserve;
        public int MaxReserve;
    }

    /// <summary>Read-only picture of one entity's authority-owned kit record, for HUD, rig views and tests.</summary>
    public struct KitView
    {
        public int Epoch;
        public float Mana;
        public int MaxMana;
        public float ManaRegen;
        public float ManaRegenDelay;
        public float ManaSinceSpend;
        public bool ManaRegenAllowed;
        public bool Frozen;
        public string ActiveWeaponId;
        public string AmmoPoolId;
        public bool HasActiveAmmo;
        public int Magazine;
        public int Reserve;
        public int MaxReserve;
        public int MagazineSize;
        public float ReloadTime;
        public bool Reloading;
        public float ReloadRemaining;
        /// <summary>Accepted immutable reload duration; ReloadTime remains the authored pool metadata.</summary>
        public float ReloadDuration;
        public int ActiveCastId;
    }

    /// <summary>Implemented by the entity that displays its authority record (the player rig). The authority pushes; the entity never writes back.</summary>
    public interface IKitView
    {
        void ApplyKitView(in KitView view);
    }
}
