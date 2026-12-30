#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Flow;
using Emberdelve.Items;
using Emberdelve.Rules;
using UnityEngine;

namespace Emberdelve.Player
{
    public interface IHudActor : IBagOwner
    {
        bool IsDead { get; }
        bool IsInPlay { get; }
        bool IsLocallyControlled { get; }
        bool IsPortalSpectating { get; }
        float CurrentHealth { get; }
        float MaxHealth { get; }
        float CurrentMana { get; }
        float MaxMana { get; }
        float ImpactGuardRemaining { get; }
        Combat.CombatReactionState CombatReaction { get; }
        IPreviewSpectator Spectator { get; }
        IWeaponCard Weapon { get; }
        IWeaponCard Ranged { get; }
        bool RangedEnabled { get; }
        IItemCard Held { get; }
        int WeaponSet { get; }
        bool HasSkills { get; }
        SkillSnapshot SkillAt(int index);
    }

    public interface IHudSession : IBagSession
    {
        new IHudActor Player { get; }
        bool InventoryOpen { get; }
        bool RaidCountdownEnabled { get; }
        float RaidSecondsRemaining { get; }
        bool RaidExpired { get; }
        bool Royale { get; }
        PlayerRaidClock Clock { get; }
        bool TryPortals(int floor, out int open, out double nextWave);
        bool TryZone(int floor, out SwarmSample sample, out Vector3 feet);
    }
}
#endif
