#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.InputLayer;
using UnityEngine;

namespace Emberdelve.Player
{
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
