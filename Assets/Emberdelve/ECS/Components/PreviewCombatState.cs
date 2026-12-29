using UnityEngine;

namespace Emberdelve.Combat
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public interface IPreviewMana
    {
        bool HasAmount(int amount);
        bool TrySpend(int amount);
        void Restore(float amount);
        void SetRegenerationActive(bool active);
    }

    public interface IDashMotion
    {
        bool IsDashing { get; }
        bool CanDash { get; }
        Vector3 DesiredMoveIntent { get; }
        bool TryStartDash(Vector3 direction, float distance, float duration, int activationId = 0);
        void CancelDash();
    }

    /// <summary>Timing shared by the inspection movement, blocking and attack controllers.</summary>
    public interface ICombatFlowState
    {
        /// <summary>Move-speed multiplier from the entity's swing phase (windup / active / recovery) and guard stagger. 1 when it is doing neither.</summary>
        float GetMoveFactor(int combatId);

        /// <summary>True while the entity's guard is broken (it cannot raise the guard) on the authority clock.</summary>
        bool IsGuardStaggered(int combatId);

        /// <summary>True while a melee swing of this entity is running (windup, active or recovery) on the authority.</summary>
        bool IsSwingInProgress(int combatId);

        /// <summary>Seconds of guard stagger left (0 when none).</summary>
        float GuardStaggerRemaining(int combatId);
    }

    /// <summary>
    /// U3C3: what the authority needs to know about an entity's guard to judge a riposte. Implemented by the player rig. An entity that
    /// does not implement it (an enemy) never records a parry and can never riposte.
    /// </summary>
    public interface IRiposteKit
    {
        /// <summary>True when a shield contributes to the guard. A shield never parries.</summary>
        bool GuardHasShield { get; }
    }

    /// <summary>
    /// R1c3: what the authority needs to validate and, when a client lied about it, undo a movement ability: where the
    /// entity is, where its collision capsule sits, and a way to put it back. Implemented by the player rig; an enemy
    /// has none (its movement already is server-side).
    /// </summary>
    public interface IMovementRollback
    {
        Vector3 MovementPosition { get; }
        Vector3 MovementCenterOffset { get; }
        float MovementRadius { get; }
        void RollbackTo(Vector3 position);
    }

    /// <summary>
    /// The ammunition the AUTHORITY can check and spend for an entity (the player's ranged magazine). An
    /// instigator that is not an ammo source (an enemy) has no ammunition model and is never ammo gated.
    /// </summary>
    public interface IAmmoSource
    {
        bool HasAmmo(int count);
        bool TryConsumeAmmo(int count);
    }
#endif
}
