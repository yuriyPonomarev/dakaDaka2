using UnityEngine;

namespace Emberdelve.Core
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    /// <summary>Optional control surface for the effects panel in authored preview scenes.</summary>
    public interface IEffectsMenuHost
    {
        bool OverlapsChest(Vector3 point);
        bool PlayerReady { get; }
        bool ToggleEffectsPressed { get; }
        bool MenuRunning { get; }
        bool MenuDismissed { get; }
        bool CanOpenEffects { get; }
        bool InventoryOpen { get; }
        void ShowEffects(object owner, bool show);
    }

    /// <summary>Totals visible to an interaction without resolving a profile catalog.</summary>
    public interface ICarriedLoot
    {
        int RecoveredValue { get; }
        int TotalUnits { get; }
    }
#endif

    /// <summary>
    /// R7: an entity that belongs to one player. The id is the player's identity in the run (not the combat id, which
    /// identifies a body): every player-scoped event carries it and every per-player rule is keyed on it.
    /// </summary>
    public interface IPlayerOwned
    {
        int PlayerId { get; }
        int PartyId { get; }
    }

    public interface IWeaponBreakable
    {
        bool ApplyWeaponDamage(float damage, Vector3 direction = default);
    }

    /// <summary>
    /// R2: the entity that acts on an <see cref="IInteractable"/>. Every interaction names its actor, so distance, line
    /// of sight, alive state, the bag that receives loot and the extraction rule are all evaluated for THAT player and
    /// never for a global "the player".
    /// </summary>
    public interface IInteractionActor : IPlayerOwned
    {
        bool IsAlive { get; }

        /// <summary>World position reach and line of sight are measured from (chest height on a player).</summary>
        Vector3 InteractionOrigin { get; }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>The host keeps its own value record when processing a pickup.</summary>
        ICarriedLoot Inventory { get; }
#endif
    }

    /// <summary>Anything a player can act on with the interact key. R2: every call carries the acting entity.</summary>
    public interface IInteractable
    {
        string PromptText { get; }
        bool RequiresHold { get; }
        float HoldDuration { get; }
        bool CanInteract(IInteractionActor actor, out string blockedReason);
        void OnHoldComplete(IInteractionActor actor);
        void OnInteractInstant(IInteractionActor actor);
    }
}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
namespace Emberdelve.Player
{
    public interface IPreviewSealDoor
    {
        bool IsOpen { get; }
        void BindThreshold(GameObject threshold);
    }

}
#endif
