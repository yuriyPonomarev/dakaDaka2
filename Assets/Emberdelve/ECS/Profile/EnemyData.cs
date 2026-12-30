using UnityEngine;
using Emberdelve.Core;

namespace Emberdelve.Data
{
    /// <summary>Enemy stats and AI tuning. Consumed by EnemyBrain (pure logic) and EnemyAgent (scene object).</summary>
    [CreateAssetMenu(menuName = "Emberdelve/06 Enemy", fileName = "EnemyData")]
    public class EnemyData : ScriptableObject, IEnemyPose
    {
        string IEnemyPose.enemyId => enemyId;
        float IEnemyPose.wakeDurationOverride => wakeDurationOverride;

        public const float DefaultWakeSeconds = EnemyPoseDefaults.DefaultWakeSeconds;
        public const float ArcherStripHalfAngle = EnemyPoseDefaults.ArcherStripHalfAngle;

        public const string OathbrokenKnightId = "oathbroken_knight";
        public bool IsOathbrokenKnight => enemyId == OathbrokenKnightId;

        public const string CinderWardenId = "cinder_warden";
        public const string CinderWardenVisual = "CinderWarden";
        public const float CinderWardenCenterHeight = 1.65f;

        [Header("Identity")]
        public string enemyId = "enemy";
        public string displayName = "Hollow Servitor";
        public bool isElite = false;
        public bool IsCinderWarden => enemyId == CinderWardenId;
        public const string ArcherVisual = "Archer";
        public const string BellKeeperVisual = "BellKeeper";
        public const string EmberKeeperId = "ember_keeper";
        public const string EmberKeeperVisual = "EmberKeeper";
        public const string TempleWidowId = "temple_widow";
        public const string TempleWidowVisual = "TempleWidow";
        public const string SkeletonAxemanId = EnemyPoseDefaults.SkeletonAxemanId;
        public const string SkeletonAxemanVisual = "SkeletonAxeman";
        public const string OathbrokenKnightVisualVariant = "OathbrokenKnight";
        /// <summary>A non-combatant alarm monster (the Bell Keeper): it never attacks, flees from players and rings a bell that rouses every monster in its module.</summary>
        public bool IsAlarmRinger => ringsAlarm;
        /// <summary>A ranged undead: its attack weapon is a projectile weapon (a bow), so it keeps its distance and shoots instead of swinging.</summary>
        public bool IsArcher => attackWeapon != null && attackWeapon.IsRanged;
        public float BodyScale => IsCinderWarden ? 1.50f : isElite ? 1.25f : 1f;

        /// <summary>
        /// The authored visual variant a monster of <paramref name="enemy"/> wears at spawn record <paramref name="spawnIndex"/>: each monster's
        /// own model (the Cinder Warden, the Archer for a bowman, the keepers, the widow, the axeman, the knight), and the skeleton axeman's body
        /// for a monster without a model of its own (the Hollow Servitor, the elite Ashen Warden): the old mannequin skeletons (Warrior, Minion,
        /// Rogue) are out of the game (owner, 8 Dec 2026); their prefabs stay only as dummies of the automated combat checks.
        /// One source for the scene builder, the modular assembler, the floor content spawner and the developer spawn panel.
        /// </summary>
        public static string VisualVariantFor(EnemyData enemy, int spawnIndex)
        {
            if (enemy != null && enemy.IsOathbrokenKnight) return OathbrokenKnightVisualVariant;
            if (enemy != null && enemy.IsCinderWarden) return CinderWardenVisual;
            if (enemy != null && enemy.IsAlarmRinger) return BellKeeperVisual;
            if (enemy != null && enemy.enemyId == EmberKeeperId) return EmberKeeperVisual;
            if (enemy != null && enemy.enemyId == TempleWidowId) return TempleWidowVisual;
            if (enemy != null && enemy.enemyId == SkeletonAxemanId) return SkeletonAxemanVisual;
            if (enemy != null && enemy.IsArcher) return ArcherVisual;
            return SkeletonAxemanVisual;
        }

        [Header("Vitals")]
        public int maxHealth = 70;

        [Header("Combat")]
        [Tooltip("All damage numbers come from a WeaponData asset so players, enemies and future projectiles share one damage pipeline.")]
        public WeaponData attackWeapon;
        public float attackRange = 2.1f;
        public float attackWindup = 0.65f;
        public float attackCooldown = 1.9f;
        public float attackTelegraphHeight = 0.55f;
        [Tooltip("Total angle of the warned wedge. D1c4: this is also the yaw range of the attack weapon's swing pattern (the data build authors the pattern from it), so the telegraph is the ground projection of the swept swing that really lands. The pattern's timing (windup, active, recovery), reach and sweep radius are data on the pattern and the weapon, not here.")]
        [Range(40f, 200f)] public float attackTelegraphCone = 120f;
        public Color telegraphColor = new Color(1f, 0.32f, 0.18f, 1f);

        [Header("Ranged (archers only)")]
        [Tooltip("Preferred distance band (m). Closer than min the archer backs off or strafes; farther than max it advances.")]
        public float rangedMinDistance = 6f;
        public float rangedMaxDistance = 14f;
        [Tooltip("Closer than this (m) the archer flees instead of drawing, unless it is cornered (then it shoots anyway).")]
        public float rangedFleeDistance = 3.5f;

        [Header("Caster (a ranged undead that throws a spell; the Ember Keeper)")]
        [Tooltip("> 0: the throw leaves at this angle above the horizontal and its launch speed is solved for the target (a lob); the weapon's speed range bounds it. 0 = the archer's flattest arc at the weapon's speed.")]
        [Range(0f, 70f)] public float castLaunchAngle = 0f;
        [Tooltip("> 0: the caster's own timeline: the attack clip plays at its own pace, the windup up to Cast Release Fraction, a short release, then this many seconds of recovery. 0 = the bow timeline (draw, hold at full draw, release, lower).")]
        [Min(0f)] public float castRecoverySeconds = 0f;
        [Tooltip("Normalized time of the release in the caster's attack clip.")]
        [Range(0.05f, 0.95f)] public float castReleaseFraction = 0.58f;
        [Tooltip("> 0: the caster also throws underhand (its \"AttackUnderhand\" state) on this steeper launch angle, chosen per throw with Cast Underhand Chance.")]
        [Range(0f, 75f)] public float castUnderhandAngle = 0f;
        [Range(0.05f, 0.95f)] public float castUnderhandReleaseFraction = 0.62f;
        [Range(0f, 1f)] public float castUnderhandChance = 0.5f;
        /// <summary>A ranged undead with its own throw (not a bow): see the caster fields.</summary>
        public bool IsCaster => IsArcher && castRecoverySeconds > 0f;

        [Header("Alarm (Bell Keeper only; our design, no reference counterpart)")]
        [Tooltip("Never attacks; on seeing or hearing a player it flees and rings, rousing every monster in its dungeon module.")]
        public bool ringsAlarm = false;
        [Tooltip("Seconds between alarm calls while it rings (each call wakes and sends the module's monsters at the player).")]
        [Min(0.25f)] public float alarmInterval = 1.5f;
        [Tooltip("It keeps fleeing until the nearest player is this far away (m), then rings standing.")]
        [Min(2f)] public float alarmSafeDistance = 14f;

        [Header("Movement")]
        [Min(0f)] public float wakeDurationOverride;
        [Min(0f)] public float meleeRetreatDistance;
        [Min(0f)] public float meleeRetreatSpeed;
        public float patrolSpeed = 1.05f;
        public float chaseSpeed = 2.7f;
        public float patrolRadius = 7f;
        public float turnRate = 420f;

        [Header("Perception")]
        public float sightRange = 15f;
        [Range(40f, 360f)] public float sightCone = 130f;
        public float hearingRange = 9f;
        public float memoryDuration = 7f;
        public float investigateTime = 3.5f;

        [Header("Guard (our design: the reference monster guard rules are native code)")]
        [Tooltip("Share of a hit a raised shield stops (1 = all). 0 = this monster never blocks.")]
        [Range(0f, 1f)] public float blockReduction = 0f;
        [Tooltip("Width of the frontal arc the shield covers, degrees.")]
        [Range(30f, 200f)] public float blockArcDegrees = 100f;
        [Tooltip("The shield is raised only while a hostile target is this close (metres) and the monster is not attacking.")]
        [Min(0f)] public float blockRange = 4f;

        [Header("Stagger (our design)")]
        [Tooltip("A hit in flesh with at least this impact power staggers the monster: it stops, its attack is cut off. 0 = never.")]
        [Min(0f)] public float staggerImpactResist = 0f;
        [Tooltip("How long a stagger holds the monster.")]
        [Range(0.1f, 3f)] public float staggerSeconds = 0.6f;
        [Tooltip("After a stagger the monster cannot be staggered again for this long (no stun-lock).")]
        [Range(0f, 10f)] public float staggerImmunitySeconds = 2.5f;
        [Tooltip("Impact endurance: lighter hits in flesh drain their impact power from this pool, and an empty pool staggers too. Reference monsters carry MaxImpactEndurance 5 next to ImpactResistance 3; ours keeps that 5/3 ratio on our impact scale. 0 = only a single heavy blow staggers.")]
        [Min(0f)] public float staggerEndurance = 0f;
        [Tooltip("Seconds without a hit after which the endurance pool is full again (our choice: the reference recovery rule is not decoded).")]
        [Range(0.1f, 10f)] public float staggerEnduranceRecoverSeconds = 2f;

        [Header("Loot")]
        [Tooltip("R4: what this enemy drops when it dies. A normal loot table rolled with the raid's seed and issuer, " +
                 "so gear drops are concrete item instances. This is the only drop source the runtime reads.")]
        public LootTable dropTable;
        [Tooltip("Legacy flat item list and chance (pre-R4). No longer rolled at runtime; kept so authored assets and " +
                 "tools that read it keep working. The builder derives dropTable from it.")]
        public ItemData[] lootTable;
        [Range(0, 4)] public int lootRolls = 2;
        [Range(0f, 1f)] public float lootDropChance = 0.85f;

        [Header("Blockout visuals")]
        public Material bodyMaterial;
        public Color eliteTint = new Color(1f, 0.45f, 0.35f);
    }
}
