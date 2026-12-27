using Unity.Entities;

namespace Emberdelve.Components
{
    public struct BakedSettings : IComponentData
    {
        public MovementConfig movement;
        public CombatConfig combat;
        public RaidConfig raid;
        public CueSoundMapRef sounds;
    }

    public struct BakedWeapon : IComponentData
    {
        public WeaponCatalogRef weapons;
    }

    public struct BakedItemCatalog : IComponentData
    {
        public ItemCatalogRef items;
    }

    public struct BakedSkill : IComponentData
    {
        public SkillCatalogRef skills;
    }

    public struct BakedEnemy : IComponentData
    {
        public EnemyCatalogRef enemies;
    }

    public struct BakedModule : IComponentData
    {
        public ModuleCatalogRef modules;
    }

    public struct BakedLootTable : IComponentData
    {
        public LootConfig loot;
    }
}
