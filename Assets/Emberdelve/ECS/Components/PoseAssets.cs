using System;
using UnityEngine;

namespace Emberdelve.Data
{
    public enum WeaponKind { Melee, Ranged }
    public enum RangedGuardShape { None, Crossbow, Bow }

    /// <summary>U5A: which hands a held item needs. Derived from the weapon data (never a per-instance claim): a shield is off-hand only, a two-handed weapon takes the main hand and blocks the off hand, everything else is one main-hand weapon.</summary>
    public enum HandUse { OneHanded, TwoHanded, OffHandOnly }

    /// <summary>
    /// One step of a weapon's combo chain (D1b). The chain is DATA on the weapon: step k swings
    /// <see cref="IWeaponPose.swingPatterns"/>[patternIndex] with this step's damage multiplier and optional timing
    /// tweaks. The authority, not the client, decides which step comes next.
    /// </summary>
    [Serializable]
    public struct ComboStep
    {
        [Tooltip("Index into IWeaponPose.swingPatterns that this step swings.")]
        public int patternIndex;
        [Tooltip("Damage multiplier of this step (reference shape: 1.00 / 1.05 / 1.10).")]
        [Range(0.1f, 3f)] public float damageMultiplier;
        [Tooltip("Scales the pattern's windup for this step (1 = as authored, below 1 = a quicker follow-up).")]
        [Range(0.2f, 2f)] public float windupScale;
        [Tooltip("Scales the pattern's recovery for this step.")]
        [Range(0.2f, 2f)] public float recoveryScale;
        [Tooltip("Scales the pattern's active (hit) window for this step. 0 = as authored (assets saved before this field existed).")]
        [Range(0f, 2f)] public float activeScale;
        [Tooltip("Seconds after THIS step's recovery begins within which the next press continues the chain. 0 = the weapon's Combo Window.")]
        [Range(0f, 3f)] public float comboWindow;

        public ComboStep(int patternIndex, float damageMultiplier, float windupScale = 1f, float recoveryScale = 1f, float activeScale = 1f,
            float comboWindow = 0f)
        {
            this.patternIndex = patternIndex;
            this.damageMultiplier = damageMultiplier;
            this.windupScale = windupScale;
            this.recoveryScale = recoveryScale;
            this.activeScale = activeScale;
            this.comboWindow = comboWindow;
        }
    }

    public static class EnemyAttackClips
    {
        public static float NormalizedTime(this in Emberdelve.AI.EnemyAttackPhase phase,
            IEnemyClipTiming pattern, int variant, float age = 0f) =>
            pattern != null && pattern.HasEnemyClipWindows
                ? phase.NormalizedWindowTime(pattern.enemyClipWindows, pattern.enemyChopLeadSeconds, age)
                : phase.NormalizedTime(age, false, variant);
    }

    public enum SwingKind { HorizontalLeftToRight, HorizontalRightToLeft, Overhead, Thrust }

    public static class EnemyPoseDefaults
    {
        public const float DefaultWakeSeconds = 1.25f;
        public const float ArcherStripHalfAngle = 2.5f;
        public const string SkeletonAxemanId = "skeleton_axeman";
    }

    public interface IWeaponPose : IWeaponCard
    {
        bool CanBlock { get; }
        bool CanBowGuard { get; }
        bool CanCrossbowGuard { get; }
        bool HasComboChain { get; }
        bool IsShield { get; }
        bool isUnarmed { get; }
        bool twoHanded { get; }
        float drawTime { get; }
        float guardMoveMultiplier { get; }
        float heldMoveSpeedPenalty { get; }
        float minChargeToFire { get; }
        float projectileLength { get; }
        float projectileSpeed { get; }
        float reloadTime { get; }
        float hitSphereRadius { get; }
        RangedGuardShape rangedGuardShape { get; }
        Material gripMaterial { get; }
        Material edgeMaterial { get; }
        Material shaftMaterial { get; }
        Material projectileTrailMaterial { get; }
        UnityEngine.Object projectilePrefab { get; }
        ISwingPose[] swingPatterns { get; }
        ComboStep[] comboSteps { get; }
    }

    public interface IEnemyClipTiming
    {
        string enemyStateName { get; }
        float enemyChopLeadSeconds { get; }
        float enemyClipSeconds { get; }
        Vector4 enemyClipWindows { get; }
        bool HasEnemyClipWindows { get; }
    }

    public interface ISwingPose : IEnemyClipTiming
    {
        string patternId { get; }
        SwingKind kind { get; }
        bool offSideStart { get; }
        bool crossBodyCut { get; }
        Material trailMaterial { get; }
        SwingPose RestPose { get; }
        SwingTiming Timing { get; }
        float EffectiveReach(IWeaponPose weapon);
        float BladeLength(IWeaponPose weapon);
        void YawRange(out float minYaw, out float maxYaw);
        SwingPose ActivePose(float u);
        SwingPose Evaluate(float swingTime);
        SwingPose Evaluate(float swingTime, in SwingTiming timing);
    }

    public interface IHeldItem : IItemCard
    {
        Material worldMaterial { get; }
    }

    public interface ICharacterPose : IClassCard
    {
        float crouchEyeHeight { get; }
        float standEyeHeight { get; }
        float guardSpeedMultiplier { get; }
        UnityEngine.Object characterVisual { get; }
        float MovementFactor { get; }
    }

    public interface IEnemyPose
    {
        string enemyId { get; }
        float wakeDurationOverride { get; }
    }
}

namespace Emberdelve.Player
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    using Emberdelve.Data;

    public interface IPreviewRanged
    {
        bool isActiveAndEnabled { get; }
        IWeaponPose Weapon { get; }
        int Magazine { get; }
        bool HasAuthoritativeAmmo { get; }
        bool IsDrawing { get; }
        bool LastDrawShot { get; }
        bool IsReloading { get; }
        float Charge { get; }
        float ReloadProgress { get; }
    }
#endif
}
