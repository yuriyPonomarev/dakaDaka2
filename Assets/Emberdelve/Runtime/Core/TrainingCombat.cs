#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.InputLayer;
using Emberdelve.Items;
using Emberdelve.Skills;
using UnityEngine;

namespace Emberdelve.Player
{
    // The equipment transaction may restore hands, but never edits the live ammo pools itself.
    public interface IHandRollback
    {
        void Restore();
        bool Matches(ITrainingHands owner);
    }

    public interface ITrainingHands
    {
        WeaponData Unarmed { get; }
        int ActiveSlot { get; }
        bool IsActionLocked { get; }
        string ActionLockMessage { get; }
        WeaponData WeaponInSlot(int slot);
        bool ForceSwitchToSlot(int slot);
        void Replace(int slot, WeaponData weapon, bool publish);
        void ClearSecondary(bool publish);
        void ReseedKit();
        void RefreshHeldCombat();
        IHandRollback CaptureHands();
    }

    public interface ITrainingInventoryOwner : IBagOwner
    {
        bool IsInPlay { get; }
        bool IsDead { get; }
        bool IsLocallyControlled { get; }
        new CharacterClassData Class { get; }
        CharacterStatStack Stats { get; }
        WeaponData OffhandWeapon { get; }
        ITrainingHands Hands { get; }
        void SetOffhandWeapon(WeaponData weapon);
        void RefreshEquipmentStats();
        void InitializeVitals();
        void SetGuardHeld(bool held);
        void SuppressWeaponInputForFrame();
    }

    internal interface ITrainingOutfit
    {
        ItemCatalog Catalog { get; }
        WeaponData WeaponOfSet(int set);
        bool HasOffhand { get; }
        string Wear(ItemData item, EquipmentSlot slot);
        string TakeOff(EquipmentSlot slot);
        void FillVitals();
    }

    internal interface IConsumableBag
    {
        ulong HeldStackId { get; }
        bool TryConsumeHeld(ulong id, ItemData item, out ItemData consumed, out string reason);
        void PublishConsumption();
    }

    public interface ITrainingLoadout : IActiveWeaponProvider
    {
        string ActiveAmmoPoolId { get; }
        CharacterClassData AppliedClass { get; }
    }

    // Only the inspection scenes have local combatants. In a raid these values come from ECS.
    public interface ITrainingFighter : ICombatEntity, IHitShapeProvider, IActiveWeaponProvider,
        IAimPoseProvider, IPlayerOwned, IActionSpeedSource, ISkillCooldownSource, IRiposteKit, IGuardStateSource
    {
        Component Actor { get; }
        ITrainingLoadout Loadout { get; }
        IDashMotion Movement { get; }
        IPreviewControls Input { get; }
        bool IsInFloorTransit { get; }
        bool IsExtracted { get; }
        bool CanGuard { get; }
        bool IsHoldingUtility { get; }
        bool WeaponInputSuppressed { get; }
        DefenseProfile Defense { get; }
        float AbilityEffectScale { get; }
        Vector3 AimDirection { get; }
        Vector3 Facing { get; }
        Vector3 GetMuzzlePosition();
        CombatSenderId CombatSender { get; }
        void SetGuardHeld(bool held);
        void SetAimingPenalty(float multiplier);
        void SeedKit(KitSeedReason reason);
        void ClearStatuses();
        bool TrySweepGuard(Vector3 start, Vector3 end, float radius, out float distance,
            out bool shieldContact, out bool weaponContact, bool projectile = false);
        bool TryGetGuardBlade(out GuardBladeBox blade);
        bool TryGetGuardGripHitShape(out HitShape grip);
    }

    public interface ITrainingMonster
    {
        bool HasAxeClips { get; }
    }
}
#endif
