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
        IReadOnlyList<IItemCard> Stock { get; }
        IReadOnlyList<IWeaponCard> AmmoWeapons { get; }
        bool TryResolve(string id, out IItemCard definition);
        bool TryDescribe(ItemSnapshot snapshot, out IItemDescription description);
        int Price(IItemCard item);
        int Lot(IItemCard item);
        int AmmoCapacity(string weaponId);
        int SaleValue(IItemCard item, ItemSnapshot snapshot);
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
        void Toast(string message);
        void SelectMode(RoyalePartyMode mode);
        void SelectClass(IClassCard character);
        void ReadSkills(IClassCard character, out ISkillCard[] active, out ISkillCard[] passive);
        void SaveSkills(IClassCard character, ISkillCard[] active, ISkillCard[] passive);
        void ResetSkills(IClassCard character);
        bool TryPrepare(IItemCards catalog, IClassCard character, out IPreparation profile, out string reason);
        bool TryDepart(IClassCard character, out string reason);
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    /// <summary>Read-only character data for the non-ECS preview fixtures.</summary>
    public interface ICharacterSheetSource
    {
        Emberdelve.Data.IClassCard Class { get; }
        Components.IArmorSource Worn { get; }
        Components.CharacterDetails ReadDetails();
        void ReadSkills(out System.Collections.Generic.IReadOnlyList<Emberdelve.Data.ISkillCard> active,
            out System.Collections.Generic.IReadOnlyList<Emberdelve.Data.ISkillCard> passive);
    }
#endif
}
