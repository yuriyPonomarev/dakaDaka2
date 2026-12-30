#if UNITY_EDITOR
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Level;
using Unity.Mathematics;

namespace Emberdelve.EditorTools
{
    internal sealed partial class LegacyTableImporter :
        ITableTransfer<MovementBlob>,
        ITableTransfer<CombatBlob>,
        ITableTransfer<LootBlob>,
        ITableTransfer<RaidBlob>,
        ITableTransfer<ItemCatalogBlob>,
        ITableTransfer<WeaponCatalogBlob>,
        ITableTransfer<SkillCatalogBlob>,
        ITableTransfer<EnemyCatalogBlob>,
        ITableTransfer<ModuleCatalogBlob>,
        ITableTransfer<CueSoundMapBlob>
    {
        public void Transfer(ref MovementBlob d)
        {
            var s = One<GameConfig>();
            Value(ref d.mouseSensitivity, s.mouseSensitivity);
            Value(ref d.fieldOfView, s.fieldOfView);
            Mask(ref d.levelMask, s.levelMask);
            Mask(ref d.playerMask, s.playerMask);
            Mask(ref d.enemyMask, s.enemyMask);
            Rows(ref d.Classes, All<Emberdelve.Data.CharacterClassData>(), Copy);
            Rows(ref d.Curves, All<Emberdelve.Data.AttributeCurveProfile>(), Copy);
        }

        public void Transfer(ref CombatBlob d)
        {
            var s = One<GameConfig>();
            Value(ref d.friendlyFire, s.friendlyFire);
            Reference(ref d.unarmedWeapon, s.unarmedWeapon);
            Reference(ref d.hitLocations, s.hitLocations);
            Copy(ref d.flow, s.flow);
            Mask(ref d.hitMask, s.hitMask);
            Mask(ref d.projectileMask, s.projectileMask);
            Rows(ref d.Statuses, EnumValues<Emberdelve.Data.StatusKind>(), Status);
            Rows(ref d.Locations, All<Emberdelve.Data.HitLocationTable>(), Copy);
        }

        public void Transfer(ref LootBlob d)
        {
            var s = One<GameConfig>();
            Value(ref d.inventoryGridWidth, s.inventoryGridWidth);
            Value(ref d.inventoryGridHeight, s.inventoryGridHeight);
            Value(ref d.inventoryCapacity, s.inventoryCapacity);
            Reference(ref d.itemCatalog, s.itemCatalog);
            Rows(ref d.Tables, All<Emberdelve.Data.LootTable>(), Copy);
        }

        public void Transfer(ref RaidBlob d)
        {
            var s = One<GameConfig>();
            StringValue(ref d.lobbySceneName, s.lobbySceneName);
            StringValue(ref d.dungeonSceneName, s.dungeonSceneName);
            StringValue(ref d.levelTitle, s.levelTitle);
            StringValue(ref d.objectiveText, s.objectiveText);
            Value(ref d.requireLootToExtract, s.requireLootToExtract);
            Value(ref d.extractionHoldDuration, s.extractionHoldDuration);
            Value(ref d.enableRaidCountdown, s.enableRaidCountdown);
            Value(ref d.raidDurationSeconds, s.raidDurationSeconds);
            Value(ref d.interactionRange, s.interactionRange);
            Value(ref d.interactSphereRadius, s.interactSphereRadius);
            Value(ref d.interactionAuthorityRange, s.interactionAuthorityRange);
            Value(ref d.maxPartySize, s.maxPartySize);
            Value(ref d.populateRaidWithAi, s.populateRaidWithAi);
            Mask(ref d.interactMask, s.interactMask);
        }

        public void Transfer(ref ItemCatalogBlob d)
        {
            Rows(ref d.Slots, EnumValues<Emberdelve.Data.EquipmentSlot>(), Slot);
            Rows(ref d.Routes, EnumValues<Emberdelve.Data.AffixStatKey>(), Route);
            Rows(ref d.Rarities, Emberdelve.Data.AffixRarities.ByRank, Rarity);
            Rows(ref d.Items, All<Emberdelve.Data.ItemData>(), Copy);
            Rows(ref d.Affixes, All<Emberdelve.Data.AffixDefinition>(), Copy);
            Rows(ref d.Catalogs, All<Emberdelve.Items.ItemCatalog>(), Copy);
            Rows(ref d.Visuals, All<Emberdelve.Items.ItemVisualCatalog>(), Copy);
        }

        public void Transfer(ref WeaponCatalogBlob d)
        {
            Rows(ref d.Weapons, All<Emberdelve.Data.WeaponData>(), Copy);
            Rows(ref d.Swings, All<Emberdelve.Data.SwingPatternData>(), Copy);
            Rows(ref d.Paths, Paths(), Copy);
        }

        public void Transfer(ref SkillCatalogBlob d)
        {
            Rows(ref d.Skills, All<Emberdelve.Data.SkillData>(), Copy);
            Rows(ref d.Pools, All<Emberdelve.Data.SkillPool>(), Copy);
        }

        public void Transfer(ref EnemyCatalogBlob d)
        {
            Rows(ref d.Enemies, All<Emberdelve.Data.EnemyData>(), Copy);
        }

        public void Transfer(ref ModuleCatalogBlob d)
        {
            Rows(ref d.Floors, All<Emberdelve.Level.DungeonModuleCatalog>(), Copy);
            Rows(ref d.Modules, Modules(), Copy);
            Rows(ref d.Rooms, Rooms(), Copy);
            Rows(ref d.Layouts, All<Emberdelve.Level.DungeonLayoutData>(), Copy);
            Rows(ref d.Navigation, All<Emberdelve.Core.NavGridData>(), Copy);
            Rows(ref d.FloorOrder, Floors(), Reference);
            Rows(ref d.RoomNavigation, Modules(), RoomGrid);
        }

        public void Transfer(ref CueSoundMapBlob d)
        {
            Rows(ref d.Cues, Cues(), Sound);
        }
    }
}
#endif
