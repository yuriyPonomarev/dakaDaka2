using Unity.Entities;
using Unity.Mathematics;

namespace Emberdelve.Components
{
    public struct MiniMapBlob
    {
        public uint ContentId;
        public uint Module;
        public BlobString moduleId;
        public int role;
        public int usableSockets;
        public float wallHeight;
        public BlobArray<LampBlob> lamps;
        public BlobArray<PoolBlob> pools;
        public BlobArray<ShaftBlob> shafts;
        public BlobArray<PostBlob> posts;
        public BlobArray<float3> chests;
        public bool hasStart;
        public float3 start;
        public bool hasExit;
        public float3 exit;
        public float exitYaw;
    }

    public struct LayoutBlob
    {
        public uint ContentId;
        public BlobString levelName;
        public int gridWidth;
        public int gridHeight;
        public int cellSize;
        public float wallHeight;
        public float wallThickness;
        public float3 origin;
        public float floorThickness;
        public float ceilingThickness;
        public BlobArray<RoomSpecBlob> rooms;
        public BlobArray<CorridorSpecBlob> corridors;
        public int2 playerStartCell;
        public int2 extractionCell;
        public BlobArray<int2> playerSpawns;
        public BlobArray<LootSpawnSpecBlob> lootSpawns;
        public BlobArray<EnemySpawnSpecBlob> enemySpawns;
        public BlobArray<TorchSpecBlob> torches;
        public BlobArray<ChestSpawnSpecBlob> chestSpawns;
    }

    public struct FloorBlob
    {
        public uint ContentId;
        public BlobArray<uint> modules;
    }

    public struct ModuleBlob
    {
        public uint ContentId;
        public BlobString moduleId;
        public int kind;
        public int availableSockets;
        public int widthCells;
        public int heightCells;
        public AnchorBlob northSocket;
        public AnchorBlob eastSocket;
        public AnchorBlob southSocket;
        public AnchorBlob westSocket;
        public AnchorBlob playerSpawnAnchor;
    }

    public struct ItemIndexBlob
    {
        public uint ContentId;
        public BlobArray<uint> items;
        public BlobArray<uint> affixes;
    }

    public struct ItemVisualCatalogBlob
    {
        public uint ContentId;
        public BlobArray<ItemVisualBlob> entries;
    }

    public struct AffixDefinitionBlob
    {
        public uint ContentId;
        public BlobString id;
        public BlobString displayName;
        public int statKey;
        public float minValue;
        public float maxValue;
        public float step;
        public float weight;
        public int allowedCategories;
    }

    public struct AttributeCurveProfileBlob
    {
        public uint ContentId;
        public BlobArray<CurvePointBlob> movement;
        public BlobArray<CurvePointBlob> action;
        public BlobArray<CurvePointBlob> interaction;
        public BlobArray<CurvePointBlob> skillCooldown;
        public BlobArray<CurvePointBlob> skillPower;
    }

    public struct CharacterClassBlob
    {
        public uint ContentId;
        public BlobString classId;
        public BlobString displayName;
        public BlobString description;
        public float4 accentColor;
        public uint characterVisual;
        public int strength;
        public int dexterity;
        public int constitution;
        public int intelligence;
        public int wisdom;
        public int charisma;
        public int maxHealth;
        public float healthRegenPerSecond;
        public float regenDelay;
        public int maxMana;
        public float manaRegenPerSecond;
        public float manaRegenDelay;
        public uint attributeCurveProfile;
        public float moveSpeed;
        public float sprintSpeed;
        public float crouchSpeed;
        public float jumpHeight;
        public float standHeight;
        public float crouchHeight;
        public float standEyeHeight;
        public float crouchEyeHeight;
        public uint primaryWeapon;
        public uint offhandShield;
        public uint secondaryWeapon;
        public BlobArray<uint> activeSkills;
        public BlobArray<uint> passiveSkills;
        public BlobArray<uint> startingItems;
        public BlobArray<int> startingItemCounts;
        public int startingReserveAmmo;
        public int maxReserveAmmo;
        public int secondaryStartingReserveAmmo;
        public int secondaryMaxReserveAmmo;
        public float blockReduction;
        public float blockArc;
        public float guardSpeedMultiplier;
    }

    public struct CombatFlowTuningBlob
    {
        public bool Present;
        public float guardBreakReductionScale;
        public float guardStaggerSeconds;
        public float guardStaggerMoveMultiplier;
        public float guardReadySeconds;
        public float blockReactionWeakSeconds;
        public float blockReactionMidSeconds;
        public float blockReactionHeavySeconds;
        public float blockReactionMidRatio;
        public float blockReactionHeavyRatio;
        public float blockReactionMoveMultiplier;
        public float deflectedSeconds;
        public float deflectedTwoHandedSeconds;
        public float deflectedMoveMultiplier;
        public float swingTurnCeilingDegPerSec;
        public int horizontalHeight;
        public int overheadHeight;
        public int thrustHeight;
        public int bladeHeightTolerance;
        public int shieldHeightTolerance;
        public float guardHighPitchDegrees;
        public float guardLowPitchDegrees;
        public float guardEnduranceMax;
        public float guardEnduranceRegenPerSecond;
        public float guardEnduranceRegenDelay;
        public float guardBlockCostBase;
        public float guardBlockCostPerImpact;
        public bool commitSwingAim;
    }

    public struct EnemyBlob
    {
        public uint ContentId;
        public BlobString enemyId;
        public BlobString displayName;
        public bool isElite;
        public int maxHealth;
        public uint attackWeapon;
        public float attackRange;
        public float attackWindup;
        public float attackCooldown;
        public float attackTelegraphHeight;
        public float attackTelegraphCone;
        public float4 telegraphColor;
        public float rangedMinDistance;
        public float rangedMaxDistance;
        public float rangedFleeDistance;
        public float castLaunchAngle;
        public float castRecoverySeconds;
        public float castReleaseFraction;
        public float castUnderhandAngle;
        public float castUnderhandReleaseFraction;
        public float castUnderhandChance;
        public bool ringsAlarm;
        public float alarmInterval;
        public float alarmSafeDistance;
        public float wakeDurationOverride;
        public float meleeRetreatDistance;
        public float meleeRetreatSpeed;
        public float patrolSpeed;
        public float chaseSpeed;
        public float patrolRadius;
        public float turnRate;
        public float sightRange;
        public float sightCone;
        public float hearingRange;
        public float memoryDuration;
        public float investigateTime;
        public float blockReduction;
        public float blockArcDegrees;
        public float blockRange;
        public float staggerImpactResist;
        public float staggerSeconds;
        public float staggerImmunitySeconds;
        public float staggerEndurance;
        public float staggerEnduranceRecoverSeconds;
        public uint dropTable;
        public BlobArray<uint> lootTable;
        public int lootRolls;
        public float lootDropChance;
        public uint bodyMaterial;
        public float4 eliteTint;
    }

    public struct HitLocationTableBlob
    {
        public uint ContentId;
        public float head;
        public float body;
        public float arms;
        public float hands;
        public float legs;
        public float feet;
    }

    public struct ItemBlob
    {
        public uint ContentId;
        public BlobString itemId;
        public BlobString displayName;
        public BlobString description;
        public int2 gridFootprint;
        public int maxStack;
        public int equipSlot;
        public uint grantedWeapon;
        public BlobArray<StatModifierBlob> statModifiers;
        public BlobArray<AttributeBonusEntryBlob> attributeBonuses;
        public int kind;
        public int value;
        public int healAmount;
        public int ammoGrant;
        public BlobString ammoWeaponId;
        public float moveSpeedPenalty;
        public int consumableUseKind;
        public float useChannelSeconds;
        public float healOverTimeSeconds;
        public float4 iconColor;
        public uint worldMaterial;
        public float3 worldSize;
    }

    public struct LootTableBlob
    {
        public uint ContentId;
        public BlobString tableId;
        public BlobArray<LootEntryBlob> entries;
        public BlobArray<uint> affixCatalog;
        public BlobArray<RarityWeightBlob> rarityLadder;
        public int maxRolls;
        public bool guaranteeFirstEntry;
        public int nothingWeight;
    }

    public struct SkillBlob
    {
        public uint ContentId;
        public BlobString skillId;
        public BlobString displayName;
        public BlobString description;
        public float4 iconColor;
        public int slot;
        public int effect;
        public int manaCost;
        public float cooldownSeconds;
        public bool requiresRangedWeapon;
        public bool requiresMeleeWeapon;
        public bool consumesAmmoPerProjectile;
        public float radius;
        public int maxTargets;
        public float dashDistance;
        public float dashDuration;
        public int projectileCount;
        public float spreadDegrees;
        public int projectileMaxTargets;
        public float projectileSpeedMultiplier;
        public float projectileGravityMultiplier;
        public float damageMultiplier;
        public float flatDamage;
        public int targetStatus;
        public float targetStatusDuration;
        public float targetStatusMagnitude;
        public bool affectsSelf;
        public int selfStatus;
        public float selfStatusDuration;
        public float selfStatusMagnitude;
        public BlobArray<StatModifierBlob> modifiers;
    }

    public struct SkillPoolBlob
    {
        public uint ContentId;
        public BlobArray<uint> universalActives;
        public BlobArray<uint> universalPassives;
    }

    public struct SwingPatternBlob
    {
        public uint ContentId;
        public BlobString patternId;
        public int kind;
        public float windupTime;
        public float activeTime;
        public float recoveryTime;
        public float wallRecoilTime;
        public float damageMultiplier;
        public float impactPowerScale;
        public float windupMoveMultiplier;
        public float activeMoveMultiplier;
        public float recoveryMoveMultiplier;
        public int maxTargets;
        public BlobArray<float> strikeStarts;
        public float2 enemyStartDistance;
        public TravelCurveBlob enemyTravel;
        public float enemyTravelStop;
        public bool enemyPassThrough;
        public int enemyFollowUp;
        public float4 enemyClipWindows;
        public float enemyChopLeadSeconds;
        public BlobString enemyStateName;
        public float enemyClipSeconds;
        public float reachScale;
        public float reachInset;
        public float sweepRadius;
        public float contactWindow;
        public uint trailMaterial;
        public bool offSideStart;
        public bool crossBodyCut;
        public float3 restBase;
        public float restYaw;
        public float restPitch;
        public float restRoll;
        public BlobArray<SwingKeyBlob> keys;
    }

    public struct WeaponBlob
    {
        public uint ContentId;
        public BlobString weaponId;
        public BlobString displayName;
        public int kind;
        public float baseDamage;
        public int damageType;
        public bool finesse;
        public float windupTime;
        public float activeWindow;
        public float recoveryTime;
        public float cooldown;
        public float reach;
        public float arcAngle;
        public float hitSphereRadius;
        public BlobArray<uint> swingPatterns;
        public BlobArray<ComboStepBlob> comboSteps;
        public float comboWindow;
        public float comboFinisherRecovery;
        public BlobArray<ImpactZoneBlob> impactZones;
        public float hitSlowMultiplier;
        public float hitSlowDuration;
        public int hitDotKind;
        public float hitDotDamage;
        public float hitDotDuration;
        public float heldMoveSpeedPenalty;
        public float impactPower;
        public float impactResist;
        public float guardMoveMultiplier;
        public int rangedGuardShape;
        public bool impactGuard;
        public float impactGuardDuration;
        public float impactGuardResistance;
        public float impactGuardRearmDelay;
        public bool canRiposte;
        public float riposteWindow;
        public float riposteDamageMultiplier;
        public float2 parryBladeRegion;
        public BlobArray<int> riposteSwingPatterns;
        public float riposteStrikeGap;
        public bool twoHanded;
        public bool isUnarmed;
        public BlobString ammoDisplayName;
        public float rangedRange;
        public float projectileSpeed;
        public float projectileRadius;
        public float projectileLength;
        public uint projectileTrailMaterial;
        public uint recoveredAmmo;
        public float armorPenetration;
        public float drawTime;
        public float drawMoveMultiplier;
        public float reloadMoveMultiplier;
        public float releaseRecoverySeconds;
        public float minChargeToFire;
        public float minChargeDamageScale;
        public int magazineSize;
        public float reloadTime;
        public bool reloadWhileHeld;
        public float falloffStartRange;
        public float falloffEndRange;
        public float falloffMinScale;
        public float projectileGravity;
        public float projectileMaxFlightTime;
        public BlobArray<ProjectileFalloffKeyBlob> projectileFalloff;
        public uint projectilePrefab;
        public float projectileSpeedMin;
        public float projectileSplashRadius;
        public float projectileSplashDamage;
        public int defenseRole;
        public int capabilities;
        public float blockReductionOverride;
        public float blockArcOverride;
        public uint shaftMaterial;
        public uint edgeMaterial;
        public uint gripMaterial;
    }

    public struct NavBlob
    {
        public uint ContentId;
        public int width;
        public int height;
        public float cellSize;
        public float3 origin;
        public float navPlaneHeight;
        public BlobString mask;
        public BlobArray<float> surfaceHeights;
        public BlobArray<byte> surfaceLinks;
    }

    public struct ContactPathBlob
    {
        public bool Present;
        public BlobString weapon;
        public BlobString pattern;
        public float radius;
        public BlobArray<float3> bases;
        public BlobArray<float3> tips;
        public BlobArray<float3> leftBases;
        public BlobArray<float3> leftTips;
        public bool fixedAim;
        public bool axeBody;
    }

    public struct LampBlob
    {
        public float3 position;
        public float3 tint;
        public float falloff;
        public float flicker;
        public float3 boxMin;
        public float3 boxMax;
    }

    public struct PoolBlob
    {
        public float3 centre;
        public float3 radii;
        public float strength;
        public float flicker;
    }

    public struct ShaftBlob
    {
        public float3 centre;
        public float3 radii;
        public float2 slope;
        public float strength;
    }

    public struct PostBlob
    {
        public float3 position;
        public float yaw;
        public BlobString name;
        public bool boss;
    }

    public struct RoomSpecBlob
    {
        public bool Present;
        public BlobString roomName;
        public int2 minCell;
        public int2 maxCell;
    }

    public struct CorridorSpecBlob
    {
        public bool Present;
        public BlobString corridorName;
        public int2 fromCell;
        public int2 toCell;
        public int width;
    }

    public struct LootSpawnSpecBlob
    {
        public bool Present;
        public int2 cell;
        public uint item;
        public int amount;
    }

    public struct EnemySpawnSpecBlob
    {
        public bool Present;
        public int2 cell;
        public uint enemy;
    }

    public struct TorchSpecBlob
    {
        public bool Present;
        public int2 cell;
        public float height;
        public float range;
        public float intensity;
    }

    public struct ChestSpawnSpecBlob
    {
        public bool Present;
        public int2 cell;
        public int variant;
        public int seed;
        public uint lootTable;
        public uint bodyMaterial;
        public uint lidMaterial;
        public float yaw;
        public float2 offset;
        public float elevation;
    }

    public struct ItemVisualBlob
    {
        public bool Present;
        public BlobString itemId;
        public uint worldPrefab;
        public uint icon;
        public BlobArray<WearPartBlob> worn;
        public WearSkinBlob skin;
        public WearClothBlob cloth;
    }

    public struct CurvePointBlob
    {
        public float x;
        public float value;
    }

    public struct StatModifierBlob
    {
        public int stat;
        public int mode;
        public float value;
    }

    public struct AttributeBonusEntryBlob
    {
        public int attribute;
        public int amount;
    }

    public struct LootEntryBlob
    {
        public bool Present;
        public uint item;
        public int minAmount;
        public int maxAmount;
        public int weight;
        public int maxCopies;
        public int affixRarity;
    }

    public struct RarityWeightBlob
    {
        public bool Present;
        public int rarity;
        public int weight;
    }

    public struct SwingKeyBlob
    {
        public float t;
        public float3 basePos;
        public float bladeYaw;
        public float bladePitch;
    }

    public struct ComboStepBlob
    {
        public int patternIndex;
        public float damageMultiplier;
        public float windupScale;
        public float recoveryScale;
        public float activeScale;
        public float comboWindow;
    }

    public struct ImpactZoneBlob
    {
        public float from;
        public float multiplier;
    }

    public struct ProjectileFalloffKeyBlob
    {
        public float time;
        public float scale;
    }

    public struct WearPartBlob
    {
        public bool Present;
        public int bone;
        public uint mesh;
        public BlobArray<uint> materials;
        public float3 localPosition;
        public float3 localEuler;
        public float3 localScale;
    }

    public struct WearSkinBlob
    {
        public bool Present;
        public BlobString rendererName;
        public uint mesh;
        public BlobArray<BlobString> boneNames;
        public BlobArray<uint> materials;
        public float3 localPosition;
        public float3 localEuler;
        public float3 localScale;
    }

    public struct WearClothBlob
    {
        public bool Present;
        public BlobString anchorBone;
        public uint mesh;
        public BlobArray<uint> materials;
        public int columns;
        public int rows;
        public BlobArray<float3> rest;
        public float3 back;
        public BlobArray<float> rowClearance;
        public BlobArray<ClothCapsuleBlob> colliders;
    }

    public struct ClothCapsuleBlob
    {
        public BlobString boneA;
        public BlobString boneB;
        public float3 localA;
        public float3 localB;
        public float radius;
    }
}
