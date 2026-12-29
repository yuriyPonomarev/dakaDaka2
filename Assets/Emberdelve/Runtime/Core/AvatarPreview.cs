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
        ICharacterPose Class { get; }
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
        IWeaponPose ActiveWeapon { get; }
        IWeaponPose HeldMeleeWeapon { get; }
        IWeaponPose OffhandWeapon { get; }
        IArmorSource Armor { get; }
        IHeldItem HeldItem { get; }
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
        bool TryGuardModel(IWeaponPose weapon, bool shield, out Transform model, out float length);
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
        IEnemyPose Data { get; }
        AI.EnemyAttackPhase AttackPresentation { get; }
        int AttackVariantIndex { get; }
        ISwingPose AttackPatternAt(int index);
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

    internal interface IPreviewGear
    {
        Transform Muzzle { get; }
        IHeldItem ShownUtility { get; }
        bool ArmsPending { get; }
        Component Visual { get; }
        Component Arms { get; }
        void ResetClass(string classId);
        void PlaySwingVisual(IWeaponPose weapon, ISwingPose pattern);
        void PlaySwingVisual(IWeaponPose weapon, ISwingPose pattern, in SwingTiming timing);
        void PlaySwingRecoil();
        void NoteHitStop();
        void DiscardInheritedVisuals(Transform weaponAnchor);
        void SetDrawVisual(float progress);
        void SetGuardHeldVisual(bool held, bool hasShield);
        void RebuildWeaponVisual(IWeaponPose weapon, Transform weaponAnchor, Transform aimFrame, bool remote);
        void SyncArms(IWeaponPose weapon, IPreviewBody owner, Transform weaponAnchor, Camera targetCamera, string classId);
    }

    internal static class PreviewScene
    {
        internal static Func<IPreviewGear> CreateGear;
        internal static Action<IPreviewBody> RefreshTransit, BindAvatar, AttachGuard;
        internal static Func<GameObject, float, float, IHitShapeProvider> CreateVolumes;
        internal static Func<Transform, float, float, Color, IAttackWarning<Material>> CreateAttackWarning;
        internal static Action<GameObject> BindFootsteps;
        internal static Func<Vector3, bool> OnRetiredFloor;
        internal static Func<IPreviewBody, IPreviewBody, bool> Hostile;
        internal static Func<ISwingPose, IWeaponPose, float, int, IBladeSamples> BladeSamples;
        internal static Func<bool> DrawAttackLine;
        internal static Func<System.Collections.Generic.IReadOnlyList<object>> Bodies;
        internal static Func<Component[]> Chests;
        internal static Func<IPreviewBody> Local;
        internal static Func<int, IPreviewBody> FindBody;
        internal static Func<IPreviewBody[]> Players;
        internal static Func<Vector3, Component, bool> ContainsPlayer;
        internal static Func<Component[]> Floors;
        internal static Func<bool> CycleTarget;
        internal static Func<bool> InventoryFocused;
        internal static Action<object, bool> SetFocus;
        internal static Func<GameObject, MonoBehaviour> ControlsFor;
        internal static Func<GameObject, MonoBehaviour> FighterFor;
        internal static Func<GameObject, IPreviewMana> EnsureMana;
    }
}
#endif
