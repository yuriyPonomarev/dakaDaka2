using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;

namespace Emberdelve.Components
{
    // Zero is reserved for an empty reference. Asset IDs are stable across renames.
    public struct ContentId : IComponentData
    {
        [GhostField] public uint Value;
    }

    public struct AnchorBlob
    {
        public uint Id;
        public float3 Position;
        public quaternion Rotation;
    }

    public struct TravelKeyBlob
    {
        public float Time, Value, InTangent, OutTangent, InWeight, OutWeight;
        public int WeightedMode;
    }

    public struct TravelCurveBlob
    {
        public int PreWrap, PostWrap;
        public BlobArray<TravelKeyBlob> Keys;
    }

    public struct RoomNavigationBlob
    {
        public uint Room;
        public NavBlob Grid;
    }

    public struct SoundCueBlob
    {
        public int Cue;
        public BlobArray<uint> Clips;
    }

    public struct MovementBlob
    {
        public float mouseSensitivity;
        public float fieldOfView;
        public int levelMask;
        public int playerMask;
        public int enemyMask;
        public BlobArray<CharacterClassBlob> Classes;
        public BlobArray<AttributeCurveProfileBlob> Curves;
    }

    public struct CombatBlob
    {
        public bool friendlyFire;
        public uint unarmedWeapon;
        public uint hitLocations;
        public CombatFlowTuningBlob flow;
        public int hitMask;
        public int projectileMask;
        public BlobArray<HitLocationTableBlob> Locations;
        public BlobArray<StatusRuleBlob> Statuses;
    }

    public struct LootBlob
    {
        public int inventoryGridWidth;
        public int inventoryGridHeight;
        public int inventoryCapacity;
        public uint itemCatalog;
        public BlobArray<LootTableBlob> Tables;
    }

    public struct RaidBlob
    {
        public BlobString lobbySceneName;
        public BlobString dungeonSceneName;
        public BlobString levelTitle;
        public BlobString objectiveText;
        public bool requireLootToExtract;
        public float extractionHoldDuration;
        public bool enableRaidCountdown;
        public int raidDurationSeconds;
        public float interactionRange;
        public float interactSphereRadius;
        public float interactionAuthorityRange;
        public int maxPartySize;
        public bool populateRaidWithAi;
        public int interactMask;
    }

    public struct ItemCatalogBlob
    {
        public BlobArray<EquipmentRuleBlob> Slots;
        public BlobArray<AffixRouteBlob> Routes;
        public BlobArray<RarityRuleBlob> Rarities;
        public BlobArray<ItemBlob> Items;
        public BlobArray<AffixDefinitionBlob> Affixes;
        public BlobArray<ItemIndexBlob> Catalogs;
        public BlobArray<ItemVisualCatalogBlob> Visuals;
    }

    public struct WeaponCatalogBlob
    {
        public BlobArray<WeaponBlob> Weapons;
        public BlobArray<SwingPatternBlob> Swings;
        public BlobArray<ContactPathBlob> Paths;
    }

    public struct SkillCatalogBlob
    {
        public BlobArray<SkillBlob> Skills;
        public BlobArray<SkillPoolBlob> Pools;
    }

    public struct EnemyCatalogBlob
    {
        public BlobArray<EnemyBlob> Enemies;
    }

    public struct ModuleCatalogBlob
    {
        public BlobArray<FloorBlob> Floors;
        public BlobArray<ModuleBlob> Modules;
        public BlobArray<MiniMapBlob> Rooms;
        public BlobArray<LayoutBlob> Layouts;
        public BlobArray<NavBlob> Navigation;
        public BlobArray<RoomNavigationBlob> RoomNavigation;
        public BlobArray<uint> FloorOrder;
    }

    public struct CueSoundMapBlob
    {
        public BlobArray<SoundCueBlob> Cues;
    }

    public struct MovementConfig : IComponentData { public BlobAssetReference<MovementBlob> Value; }
    public struct CombatConfig : IComponentData { public BlobAssetReference<CombatBlob> Value; }
    public struct LootConfig : IComponentData { public BlobAssetReference<LootBlob> Value; }
    public struct RaidConfig : IComponentData { public BlobAssetReference<RaidBlob> Value; }
    public struct ItemCatalogRef : IComponentData { public BlobAssetReference<ItemCatalogBlob> Value; }
    public struct WeaponCatalogRef : IComponentData { public BlobAssetReference<WeaponCatalogBlob> Value; }
    public struct SkillCatalogRef : IComponentData { public BlobAssetReference<SkillCatalogBlob> Value; }
    public struct EnemyCatalogRef : IComponentData { public BlobAssetReference<EnemyCatalogBlob> Value; }
    public struct ModuleCatalogRef : IComponentData { public BlobAssetReference<ModuleCatalogBlob> Value; }
    public struct CueSoundMapRef : IComponentData { public BlobAssetReference<CueSoundMapBlob> Value; }
}
