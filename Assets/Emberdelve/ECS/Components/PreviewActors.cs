using System;
using Emberdelve.Combat;
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Data;
using UnityEngine;

namespace Emberdelve.Player
{
    public readonly struct GuardAttachment
    {
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;
        public readonly Vector3 Scale;

        public GuardAttachment(Vector3 position, Quaternion rotation, Vector3 scale)
        {
            Position = position;
            Rotation = rotation;
            Scale = scale;
        }
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // Only the inspection scenes use these adapters. The raid supplies the replicated pose directly.
    public interface IPreviewActor { }

    public interface IPreviewBody : IPreviewActor
    {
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
        bool TryGuardModel(IWeaponPose weapon, bool shield, out GuardAttachment model, out float length);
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

    public interface IPreviewEnemy : IPreviewActor
    {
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
    }

    public interface IPreviewChest : IPreviewActor
    {
        string ChestId { get; }
        bool Opened { get; }
        bool OpenedWithoutAnimation { get; }
    }

    public interface IPreviewBot { }

    public interface IPreviewSpectator
    {
        bool HasLivingAllies { get; }
        IPreviewBody VisibleTarget { get; }
        int TargetCount { get; }
        bool WatchAfterDeath(IPreviewBody actor);
        void StopWatchingAfterDeath();
    }
#endif
}
