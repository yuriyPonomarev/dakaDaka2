#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using Emberdelve.Combat;
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Data;
using UnityEngine;

namespace Emberdelve.Player
{
    // Only the inspection scenes use these adapters. The raid supplies the replicated pose directly.
    public interface IPreviewBody
    {
        Component Actor { get; }
        CharacterClassData Class { get; }
        bool IsLocallyControlled { get; }
        bool IsInPlay { get; }
        bool IsInFloorTransit { get; }
        bool IsExtracted { get; }
        bool IsPortalSpectating { get; }
        int PlayerId { get; }
        int PartyId { get; }
        int RoyaleFloor { get; }
        float CurrentHealth { get; }
        bool TryGetBowGuard(out BowGuardShape shape);
        bool TryGetCrossbowGuard(out CrossbowGuardShape shape);
        bool TryGetGuardBlade(out GuardBladeBox blade);
        bool IsDead { get; }
        bool IsGuarding { get; }
        bool GuardHasShield { get; }
        bool IsHoldingUtility { get; }
        WeaponData ActiveWeapon { get; }
        WeaponData HeldMeleeWeapon { get; }
        WeaponData OffhandWeapon { get; }
        IArmorSource Armor { get; }
        ItemData HeldItem { get; }
        ulong HeldStackId { get; }
        CombatReactionState CombatReaction { get; }
        Vector3 AimOrigin { get; }
        Vector3 AimDirection { get; }
        Transform AimTransform { get; }
        Transform CameraArms { get; }
        Transform CameraWeapon { get; }
        IPreviewMotion Movement { get; }
        LayerMask ClientLevelMask { get; }
        bool SprintHeld { get; }
        bool PrimaryHeld { get; }
        bool PrimaryPressed { get; }
        bool GameplayInputEnabled { get; }
        bool ShotPrepared { get; }
        bool SuppressPrimary { get; }
        IPreviewHealth Vitals { get; }
        bool TryGetGuardShield(out GuardShieldShape shield);
        void BindGuard(IPreviewGuardModel model);
    }

    public interface IPreviewGuardModel
    {
        bool TryGuardModel(WeaponData weapon, bool shield, out Transform model, out float length);
    }

    public interface IPreviewMotion
    {
        bool IsCrouched { get; }
        LayerMask GroundMask { get; }
        float ResolveGroundSpeed(bool sprintHeld, bool crouched);
    }

    public interface IPreviewHealth
    {
        event Action<DamageInfo> Damaged;
    }

    public interface IPreviewRanged
    {
        bool isActiveAndEnabled { get; }
        WeaponData Weapon { get; }
        int Magazine { get; }
        bool HasAuthoritativeAmmo { get; }
        bool IsDrawing { get; }
        bool LastDrawShot { get; }
        bool IsReloading { get; }
        float Charge { get; }
        float ReloadProgress { get; }
    }

    public interface IPreviewEnemy
    {
        Component Actor { get; }
        IPreviewHealth Vitals { get; }
        bool IsDead { get; }
        bool IsDormant { get; }
        bool IsWaking { get; }
        bool IsRingingAlarm { get; }
        bool IsArcher { get; }
        bool IsCaster { get; }
        bool UsesCinderClub { get; }
        bool HasTimeline { get; }
        float WakeElapsed { get; }
        float WindupSeconds { get; }
        float AttackSwingSeconds { get; }
        float CastReleaseFraction { get; }
        string CastStateName { get; }
        uint DamageSequence { get; }
        EnemyData Data { get; }
        AI.EnemyAttackPhase AttackPresentation { get; }
        int AttackVariantIndex { get; }
        SwingPatternData AttackPatternAt(int index);
        void BindAxeClips(bool present);
        void RefreshDormantHitPose(Animator posedAnimator);
    }

    public interface IPreviewChest
    {
        Component Actor { get; }
        string ChestId { get; }
        bool Opened { get; }
        bool OpenedWithoutAnimation { get; }
        void BindModel(Transform model);
    }

    public interface IPreviewSealDoor
    {
        bool IsOpen { get; }
        void BindThreshold(GameObject threshold);
    }

    public interface IPreviewSealHost
    {
        Action<Transform> CreateSeal();
    }

    public interface IPreviewBot { }

    internal static class PreviewScene
    {
        internal static Action<IPreviewBody> RefreshTransit, BindAvatar, AttachGuard;
        internal static Func<GameObject, float, float, IHitShapeProvider> CreateVolumes;
        internal static Func<Transform, float, float, Color, IAttackWarning<Material>> CreateAttackWarning;
        internal static Action<GameObject> BindFootsteps;
        internal static Func<Vector3, bool> OnRetiredFloor;
        internal static Func<IPreviewBody, IPreviewBody, bool> Hostile;
        internal static Func<SwingPatternData, WeaponData, float, int, IBladeSamples> BladeSamples;
        internal static Func<bool> DrawAttackLine;
        internal static Func<System.Collections.Generic.IReadOnlyList<ICombatEntity>> Bodies;
        internal static Func<Component[]> Chests;
        internal static Func<IPreviewBody> Local;
        internal static Func<int, IPreviewBody> FindBody;
        internal static Func<IPreviewBody[]> Players;
        internal static Func<Vector3, Component, bool> ContainsPlayer;
        internal static Func<Component[]> Floors;
        internal static Func<bool> CycleTarget;
        internal static Func<int> BlockerMask;
        internal static Func<bool> InventoryFocused;
        internal static Action<object, bool> SetFocus;
        internal static Func<GameObject, MonoBehaviour> ControlsFor;
        internal static Func<GameObject, MonoBehaviour> FighterFor;
        internal static Func<GameObject, IPreviewMana> EnsureMana;
    }
}
#endif
