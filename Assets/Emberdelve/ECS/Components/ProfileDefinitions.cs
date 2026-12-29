using System.Collections.Generic;
using Emberdelve.Data;

namespace Emberdelve.Items
{
    // Preparation sees definitions only. The session owns copies of all mutable item snapshots.
    public interface IProfileCatalog : IAmmoCatalog, IItemCards
    {
        IReadOnlyList<IItemCard> Items { get; }
        bool TryResolveItem(string id, out IItemCard item, out string reason);
        IWeaponCard FindRangedWeapon(string id);
    }

    public interface IProfileClass : IAmmoCarrier, IClassCard
    {
        ISkillCard[] activeSkills { get; }
        ISkillCard[] passiveSkills { get; }
        IProfileClass WithSkills(ISkillCard[] active, ISkillCard[] passive);
        IWeaponCard offhandShield { get; }
        IReadOnlyList<IItemCard> startingItems { get; }
        int StartingCount(int index);
        int startingReserveAmmo { get; }
        int secondaryStartingReserveAmmo { get; }
    }
}
