using UnityEngine;
using Emberdelve.BladeDefense;

namespace Emberdelve.Core
{
    public readonly struct RunResult
    {
        public readonly RunState Outcome;
        public readonly string ClassName;
        public readonly float LootValue;
        public readonly int ItemsCollected;
        public readonly int EnemiesSlain;
        public readonly float DurationSeconds;

        /// <summary>R7: the player this result belongs to (0 for a result built without one).</summary>
        public readonly int PlayerId;

        /// <summary>D3a: gear score of what the player wore when the run ended (display only; 0 when nothing was worn).</summary>
        public readonly int GearScore;

        public RunResult(RunState outcome, string className, float lootValue, int itemsCollected, int enemiesSlain, float duration, int playerId = 0, int gearScore = 0)
        {
            PlayerId = playerId;
            GearScore = gearScore;
            Outcome = outcome; ClassName = className; LootValue = lootValue;
            ItemsCollected = itemsCollected; EnemiesSlain = enemiesSlain; DurationSeconds = duration;
        }
    }

    public enum RunState { Lobby, Briefing, Running, Paused, Dead, Extracted }

    /// <summary>
    /// What an entity is. R7: <see cref="LocalPlayer"/> now means "a player that THIS process controls" (input, camera
    /// and HUD binding) and <see cref="RemotePlayer"/> "a player somebody else controls". Gameplay rules (hostility,
    /// enemy targeting, kills, feedback routing) never branch on that difference: they use <see cref="EntityKinds.IsPlayer"/>
    /// and the player/party ids.
    /// </summary>
    public enum EntityKind { LocalPlayer, RemotePlayer, Enemy, Neutral }

    public static class EntityKinds
    {
        /// <summary>True for any player, whoever controls it.</summary>
        public static bool IsPlayer(EntityKind kind) => kind == EntityKind.LocalPlayer || kind == EntityKind.RemotePlayer;
    }

    public enum DamageType { Physical, Pierce, Fire, Holy }

    /// <summary>
    /// Where on a target's body a hit landed (D1a). Decided by the AUTHORITY from the target's own hit volumes,
    /// never claimed by the attacker. <see cref="Unspecified"/> is a hit that has no location (the legacy
    /// arc-less melee/ranged paths and anything area based): its multiplier is 1. The numeric order is the
    /// tie-break priority (lower wins) when two volumes are touched equally deep.
    /// </summary>
    public enum HitLocation { Unspecified = 0, Head = 1, Body = 2, Arms = 3, Hands = 4, Legs = 5, Feet = 6 }

    /// <summary>
    /// A resolved damage application. Produced only by an <see cref="Emberdelve.Combat.ICombatAuthority"/>,
    /// never by the party that requested the attack. This is the shape a future authoritative
    /// server would broadcast to clients.
    /// </summary>
    public readonly struct DamageInfo
    {
        public readonly float Amount;
        public readonly Vector3 Point;
        public readonly Vector3 Direction;
        public readonly Vector3 SourcePosition;
        public readonly int SourceCombatId;
        public readonly EntityKind SourceKind;
        public readonly DamageType Type;
        public readonly bool Blocked;
        public readonly bool Headshot;
        public readonly float BlockReduction;

        /// <summary>D1a/D1c3: the hit volume the swept melee or an authority-stepped projectile touched (Unspecified for every other damage source and for targets without hit volumes).</summary>
        public readonly HitLocation Location;

        /// <summary>D1b: the attacker weapon's impact power for this hit (weapon x pattern), set by the authority from data. 0 = the source has none (skills with a flat number) and can never break a guard.</summary>
        public readonly float ImpactPower;

        /// <summary>D1b: the defender's guard was engaged but the hit's impact power reached its impact resist: reduced mitigation and a guard stagger. Always accompanied by <see cref="Blocked"/>.</summary>
        public readonly bool GuardBroken;
        /// <summary>True only for a hit produced by an authority-stepped ranged projectile.</summary>
        public readonly bool RangedProjectile;
        /// <summary>True when the authority sweep physically intersected the defender's guarding blade.</summary>
        public readonly bool GuardBladeContact;
        public readonly bool GuardShieldContact;
        public readonly bool GuardWeaponContact;
        /// <summary>The melee authority evaluated blade interception; a miss must not become a directional sword block.</summary>
        public readonly bool MeleeGuardChecked;

        /// <summary>U3C: the height band the swing's committed trajectory arrives in (Unspecified for arrows, skills and legacy hits). Set by the authority from the pattern data, read by the defender's guard.</summary>
        public readonly BladeHeight AttackHeight;

        public DamageInfo(float amount, Vector3 point, Vector3 direction, Vector3 sourcePosition,
            int sourceCombatId, EntityKind sourceKind, DamageType type, bool blocked, bool headshot, float blockReduction,
            HitLocation location = HitLocation.Unspecified, float impactPower = 0f, bool guardBroken = false,
            bool rangedProjectile = false, bool guardBladeContact = false, BladeHeight attackHeight = BladeHeight.Unspecified,
            bool meleeGuardChecked = false, bool guardShieldContact = false, bool guardWeaponContact = false)
        {
            MeleeGuardChecked = meleeGuardChecked;
            GuardShieldContact = guardShieldContact;
            GuardWeaponContact = guardWeaponContact;
            AttackHeight = attackHeight;
            ImpactPower = impactPower;
            GuardBroken = guardBroken;
            RangedProjectile = rangedProjectile;
            GuardBladeContact = guardBladeContact;
            Location = location;
            Amount = amount;
            Point = point;
            Direction = direction;
            SourcePosition = sourcePosition;
            SourceCombatId = sourceCombatId;
            SourceKind = sourceKind;
            Type = type;
            Blocked = blocked;
            Headshot = headshot;
            BlockReduction = blockReduction;
        }

        /// <summary>What a resolver returns when the request could not produce any damage at all.</summary>
        public static DamageInfo Invalid => new DamageInfo(0f, Vector3.zero, Vector3.zero, Vector3.zero,
            -1, EntityKind.Neutral, DamageType.Physical, false, false, 0f);

        /// <summary>A hit is valid with a positive amount, or with exactly zero when a guard that HELD took all of it (FIX2: a held block costs 0 HP).</summary>
        public bool IsValid => SourceCombatId >= 0 && (Amount > 0f || (Blocked && !GuardBroken && Amount == 0f));

        public DamageInfo WithReduction(float reduction, out bool blocked, bool guardBroken = false)
        {
            blocked = reduction > 0f;
            // FIX2: a guard that holds (not broken) with a full reduction takes the whole hit: 0 HP, not the 1.0 floor every other hit keeps.
            bool held = blocked && !guardBroken && Mathf.Clamp01(reduction) >= 1f;
            return new DamageInfo(held ? 0f : Mathf.Max(1f, Amount * (1f - Mathf.Clamp01(reduction))), Point, Direction,
                SourcePosition, SourceCombatId, SourceKind, Type, blocked, Headshot, Mathf.Clamp01(reduction), Location,
                ImpactPower, guardBroken && blocked, RangedProjectile, GuardBladeContact, AttackHeight, MeleeGuardChecked, GuardShieldContact, GuardWeaponContact);
        }

        /// <summary>The same hit carrying the attacker's impact power (the resolver sets it before the defender's guard is asked).</summary>
        public DamageInfo WithImpactPower(float impactPower) =>
            new DamageInfo(Amount, Point, Direction, SourcePosition, SourceCombatId, SourceKind, Type, Blocked, Headshot,
                BlockReduction, Location, impactPower, GuardBroken, RangedProjectile, GuardBladeContact, AttackHeight, MeleeGuardChecked, GuardShieldContact, GuardWeaponContact);

        public DamageInfo WithProjectileGuardContact(bool bladeContact, bool shieldContact = false, bool weaponContact = false) =>
            new DamageInfo(Amount, Point, Direction, SourcePosition, SourceCombatId, SourceKind, Type, Blocked,
                Headshot, BlockReduction, Location, ImpactPower, GuardBroken, true, bladeContact, AttackHeight, false, shieldContact, weaponContact);

        public DamageInfo WithMeleeGuardContact(bool bladeContact, bool shieldContact = false, bool weaponContact = false) =>
            new DamageInfo(Amount, Point, Direction, SourcePosition, SourceCombatId, SourceKind, Type, Blocked,
                Headshot, BlockReduction, Location, ImpactPower, GuardBroken, false, bladeContact, AttackHeight, true, shieldContact, weaponContact);

        /// <summary>U3C: the same hit carrying the height band of the swing that produced it (the resolver sets it before the defender's guard is asked).</summary>
        public DamageInfo WithAttackHeight(BladeHeight attackHeight) =>
            new DamageInfo(Amount, Point, Direction, SourcePosition, SourceCombatId, SourceKind, Type, Blocked,
                Headshot, BlockReduction, Location, ImpactPower, GuardBroken, RangedProjectile, GuardBladeContact, attackHeight, MeleeGuardChecked, GuardShieldContact, GuardWeaponContact);
    }

    public readonly struct HitFeedback
    {
        public readonly Vector3 Point;
        public readonly float Damage;
        public readonly bool Blocked;
        public readonly bool Headshot;
        public readonly bool TargetKilled;
        public readonly EntityKind TargetKind;

        /// <summary>B2: the authority's hit location of this hit (Unspecified when the source has none); drives the hit-marker variant.</summary>
        public readonly HitLocation Location;

        public HitFeedback(Vector3 point, float damage, bool blocked, bool headshot, bool targetKilled, EntityKind targetKind,
            HitLocation location = HitLocation.Unspecified)
        {
            Point = point; Damage = damage; Blocked = blocked; Headshot = headshot;
            TargetKilled = targetKilled; TargetKind = targetKind; Location = location;
        }
    }

    /// <summary>
    /// One skill slot as the HUD needs to see it. A value type built by the skill system, so the HUD
    /// never has to reach into a rig, a cooldown timer or a mana pool.
    /// </summary>
    public readonly struct SkillSnapshot
    {
        public readonly int Slot;
        public readonly bool HasSkill;
        public readonly string SkillId;
        public readonly string DisplayName;
        public readonly string Description;
        public readonly string Summary;
        public readonly int ManaCost;
        public readonly float CooldownSeconds;
        public readonly float CooldownRemaining;
        public readonly bool Ready;
        public readonly bool Castable;
        public readonly string KeyLabel;
        public readonly UnityEngine.Color AccentColor;

        public SkillSnapshot(int slot, bool hasSkill, string skillId, string displayName, string description,
            string summary, int manaCost, float cooldownSeconds, float cooldownRemaining, bool ready,
            bool castable, string keyLabel, UnityEngine.Color accentColor)
        {
            Slot = slot;
            HasSkill = hasSkill;
            SkillId = skillId ?? string.Empty;
            DisplayName = displayName ?? string.Empty;
            Description = description ?? string.Empty;
            Summary = summary ?? string.Empty;
            ManaCost = manaCost;
            CooldownSeconds = cooldownSeconds;
            CooldownRemaining = cooldownRemaining;
            Ready = ready;
            Castable = castable;
            KeyLabel = keyLabel ?? string.Empty;
            AccentColor = accentColor;
        }

        public static SkillSnapshot Empty(int slot) =>
            new SkillSnapshot(slot, false, string.Empty, string.Empty, string.Empty, string.Empty, 0, 0f, 0f, false, false, string.Empty, UnityEngine.Color.gray);

        /// <summary>0 when off cooldown, 1 just after a cast.</summary>
        public float CooldownFraction => CooldownSeconds > 0f ? Mathf.Clamp01(CooldownRemaining / CooldownSeconds) : 0f;
    }

    /// <summary>What a defender's guard did to one hit (D1b).</summary>
    public readonly struct GuardResult
    {
        public readonly float Reduction;
        public readonly bool Broken;

        public GuardResult(float reduction, bool broken)
        {
            Reduction = reduction;
            Broken = broken;
        }
    }
}
