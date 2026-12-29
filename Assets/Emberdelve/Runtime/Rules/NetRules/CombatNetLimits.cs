namespace Emberdelve.Net.Rules
{
    // Bow and guard outcomes for the training fixtures.
    public enum CombatRefusalCode : byte
    {
        None = 0,
        /// <summary>The sender's rig has no combat kit (no melee/ranged component).</summary>
        NoKit = 1,
        Dead = 2,
        /// <summary>The wielder is guarding: lower the guard before swinging or drawing.</summary>
        Guarding = 3,
        /// <summary>The weapon in hand is the other kind (a melee press with a bow, a draw with a sword).</summary>
        WrongWeapon = 4,
        /// <summary>The combat authority refused the swing or the launch (cooldown, sequence, aim, ammo, muzzle...). The reason text is logged on the server.</summary>
        Authority = 5,
        /// <summary>A draw is already running.</summary>
        AlreadyDrawing = 6,
        /// <summary>Release without a draw.</summary>
        NotDrawing = 7,
        /// <summary>Released before the weapon's minimum charge: nothing is fired and no ammunition is spent.</summary>
        TooEarly = 8,
        /// <summary>No ammunition in the magazine, or a reload is running.</summary>
        NoAmmo = 9,
        /// <summary>The guard cannot be raised (no block capability, staggered, or the weapon is ranged).</summary>
        CannotGuard = 10,
        /// <summary>The weapon swap was refused (action lock, no second weapon).</summary>
        SwapRefused = 11,
        /// <summary>The process is a client: it never resolves combat.</summary>
        ClientRole = 12,
        /// <summary>The kind is not handled by this build.</summary>
        Unsupported = 13
    }

    public static class CombatNetLimits
    {
        public const float MaxDrawOverholdSeconds = 20f;
    }
}
