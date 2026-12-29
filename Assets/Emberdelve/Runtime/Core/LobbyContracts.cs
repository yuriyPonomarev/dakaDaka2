using System.Collections.Generic;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Rules;
using UnityEngine;

namespace Emberdelve.Core
{
    /// <summary>A detached preparation snapshot and revision-checked commands for the displayed profile.</summary>
    public interface IPreparation
    {
        PreparationState Snapshot { get; }
        long Revision { get; }
        string ActiveRaid { get; }
        IReadOnlyList<ItemData> Stock { get; }
        IReadOnlyList<WeaponData> AmmoWeapons { get; }
        bool TryResolve(string id, out ItemData definition);
        bool TryDescribe(ItemSnapshot snapshot, out IItemDescription description);
        int Price(ItemData item);
        int Lot(ItemData item);
        int AmmoCapacity(string weaponId);
        int SaleValue(ItemData item, ItemSnapshot snapshot);
        bool EquipBaseWeapons(long revision, out string reason);
        bool Buy(string itemId, long revision, out string reason);
        bool Sell(PreparationArea area, int index, long revision, out string reason);
        bool Move(PreparationArea sourceArea, int index, PreparationArea targetArea,
            EquipmentSlot slot, Vector2Int? cell, long revision, out string reason);
        bool StoreBag(long revision, out string reason);
        bool LoadAmmo(PreparationArea area, int index, long revision, out string reason);
        bool UnloadAmmo(PreparationArea area, int index, long revision, out string reason);
        bool TransferAmmo(string weaponId, int quantity, bool toStash, long revision, out string reason);
        bool UnpackAmmo(PreparationArea area, int index, string weaponId, long revision, out string reason);
    }

    public interface ILobbyFlow
    {
        RoyalePartyMode? Mode { get; }
        RunResult LastResult { get; }
        bool HasResult { get; }
        void SelectMode(RoyalePartyMode mode);
        void SelectClass(CharacterClassData character);
        void ReadSkills(CharacterClassData character, out SkillData[] active, out SkillData[] passive);
        void SaveSkills(CharacterClassData character, SkillData[] active, SkillData[] passive);
        void ResetSkills(CharacterClassData character);
        bool TryPrepare(GameConfig config, CharacterClassData character, out IPreparation profile, out string reason);
        bool TryDepart(CharacterClassData character, out string reason);
    }

    public static class LobbyAccess
    {
        public static ILobbyFlow Flow { get; internal set; }
        public static ILobbySession Online { get; internal set; }
    }
}
