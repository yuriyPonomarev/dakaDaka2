#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.InputLayer;
using Emberdelve.Items;
using Emberdelve.Skills;
using UnityEngine;

namespace Emberdelve.Player
{
    // The equipment transaction may restore hands, but never edits the live ammo pools itself.
    public interface IHandRollback
    {
        void Restore();
        bool Matches(ITrainingHands owner);
    }

    public interface ITrainingHands
    {
        WeaponData Unarmed { get; }
        int ActiveSlot { get; }
        bool IsActionLocked { get; }
        string ActionLockMessage { get; }
        WeaponData WeaponInSlot(int slot);
        bool ForceSwitchToSlot(int slot);
        void Replace(int slot, WeaponData weapon, bool publish);
        void ClearSecondary(bool publish);
        void ReseedKit();
        void RefreshHeldCombat();
        IHandRollback CaptureHands();
    }

    public interface ITrainingInventoryOwner : IBagOwner
    {
        bool IsInPlay { get; }
        bool IsDead { get; }
        bool IsLocallyControlled { get; }
        new CharacterClassData Class { get; }
        CharacterStatStack Stats { get; }
        WeaponData OffhandWeapon { get; }
        ITrainingHands Hands { get; }
        void SetOffhandWeapon(WeaponData weapon);
        void RefreshEquipmentStats();
        void InitializeVitals();
        void SetGuardHeld(bool held);
        void SuppressWeaponInputForFrame();
    }

    internal interface ITrainingOutfit
    {
        ItemCatalog Catalog { get; }
        WeaponData WeaponOfSet(int set);
        bool HasOffhand { get; }
        string Wear(ItemData item, EquipmentSlot slot);
        string TakeOff(EquipmentSlot slot);
        void FillVitals();
    }

    internal interface IConsumableBag
    {
        ulong HeldStackId { get; }
        bool TryConsumeHeld(ulong id, ItemData item, out ItemData consumed, out string reason);
        void PublishConsumption();
    }

    public interface ITrainingLoadout : IActiveWeaponProvider
    {
        void DiscardInheritedVisuals();
        string ActiveAmmoPoolId { get; }
        CharacterClassData AppliedClass { get; }
    }

    // Only the inspection scenes have local combatants. In a raid these values come from ECS.
    public interface ITrainingFighter : ICombatEntity, IHitShapeProvider, IActiveWeaponProvider,
        IAimPoseProvider, IPlayerOwned, IActionSpeedSource, ISkillCooldownSource, IRiposteKit, IGuardStateSource
    {
        Component Actor { get; }
        ITrainingLoadout Loadout { get; }
        IDashMotion Movement { get; }
        IPreviewControls Input { get; }
        bool IsInFloorTransit { get; }
        bool IsExtracted { get; }
        bool CanGuard { get; }
        bool IsHoldingUtility { get; }
        bool WeaponInputSuppressed { get; }
        DefenseProfile Defense { get; }
        float AbilityEffectScale { get; }
        Vector3 AimDirection { get; }
        Vector3 Facing { get; }
        Vector3 GetMuzzlePosition();
        CombatSenderId CombatSender { get; }
        void SetGuardHeld(bool held);
        void SetAimingPenalty(float multiplier);
        void SeedKit(KitSeedReason reason);
        void ClearStatuses();
        bool TrySweepGuard(Vector3 start, Vector3 end, float radius, out float distance,
            out bool shieldContact, out bool weaponContact, bool projectile = false);
        bool TryGetGuardBlade(out GuardBladeBox blade);
        bool TryGetGuardGripHitShape(out HitShape grip);
    }

    public interface ITrainingBag : IBagView, ICarriedLoot
    {
        ItemCatalog Catalog { get; }
        ItemData HeldItem { get; }
        ulong HeldStackId { get; }
        int LifetimeCollected { get; }
        void Initialize(ITrainingInventoryOwner owner);
        void SetCatalog(ItemCatalog catalog);
        void ConfigureGrid(int width, int height);
        void GiveStartingItems(ItemData[] items, int[] counts);
        bool CanCommitRevision(out string reason);
        bool RequestWeaponSet(int set, out string reason);
        bool TryAdd(ItemData item, int amount, out string reason, out int accepted);
        bool TryCollect(IBagItem instance, out string reason);
        void Clear();
    }

    public interface ITrainingEquipment : IWornView, Components.IArmorSource
    {
        int ActiveWeaponSet { get; }
        float MoveSpeedPenaltyPoints { get; }
        bool KitIsItems { get; }
        int Score { get; }
        IReadOnlyList<IItemDescription> WornInstances { get; }
        WeaponData WeaponOfSet(int set);
        IBagItem MainHand(int set);
        void Initialize(ITrainingInventoryOwner owner);
        void BeginKit();
        void SeedKit(CharacterClassData data, ITrainingBag source);
        bool BeginWeaponSet(int set, bool swap);
        void CompleteWeaponSet(bool changed, bool swap);
        void Clear();
    }

    public interface ITrainingSkills
    {
        CharacterStatStack Stats { get; }
        IReadOnlyList<SkillData> ActiveSkills { get; }
        IReadOnlyList<SkillData> PassiveSkills { get; }
        int KitEpoch { get; }
        int PreparedSlot { get; }
        bool SuppressPrimary { get; }
        void ApplyClass(CharacterClassData data, GameConfig config);
        SkillSnapshot Snapshot(int index);
        void HandleDeath();
    }

    public interface ITrainingHealth : IDamageable, IPreviewHealth
    {
        event System.Action Died;
        void Configure(int health, float regenRate, float delay);
        void SetMax(int newMax);
        void SetHealth(float value);
        void Heal(float amount);
        bool ApplyReplicatedState(float current, float maximum, bool dead);
    }

    public interface ITrainingMonster
    {
        bool HasAxeClips { get; }
    }
}

namespace Emberdelve.Combat
{
    /// <summary>
    /// R1c2: everything a rig may tell the authority about its kit, at the well-defined points only (class apply, death,
    /// respawn, equipment revision, weapon change). Plain data; how much of it the authority believes depends on the reason
    /// (see <see cref="KitSeedReason"/>), and a seed can never raise a value the authority already holds except through
    /// ClassApply, which is a run start.
    /// </summary>
    public struct KitSeed
    {
        public KitSeedReason Reason;
        public float Mana;
        public int MaxMana;
        public float ManaRegen;
        public float ManaRegenDelay;
        public string ActiveWeaponId;
        public string ActiveAmmoPoolId;
        public KitAmmoSeed[] Pools;
        public SkillData[] ActiveSkills;
    }

    /// <summary>Implemented by the entity that can seed its kit (the player rig). The authority may pull a first seed from it.</summary>
    public interface IKitSeedSource
    {
        KitSeed CaptureKitSeed(KitSeedReason reason);
    }

    /// <summary>
    /// Player/AI intent only. It carries no damage value on purpose: damage is computed by the
    /// authority from weapon data plus validated geometry. A future server receives this same struct
    /// over the network and runs the identical validation.
    /// </summary>
    public readonly struct AttackIntent
    {
        public readonly int InstigatorCombatId;
        public readonly EntityKind InstigatorKind;
        public readonly string WeaponId;
        public readonly WeaponData Weapon;
        public readonly float Charge;
        public readonly Vector3 Origin;
        public readonly Vector3 Direction;
        public readonly float MaxRange;
        public readonly int Sequence;
        public readonly float Timestamp;

        public AttackIntent(int instigatorCombatId, EntityKind instigatorKind, WeaponData weapon, float charge,
            Vector3 origin, Vector3 direction, float maxRange, int sequence, float timestamp)
        {
            InstigatorCombatId = instigatorCombatId;
            InstigatorKind = instigatorKind;
            Weapon = weapon;
            WeaponId = weapon != null ? weapon.weaponId : string.Empty;
            Charge = Mathf.Clamp01(charge);
            Origin = origin;
            Direction = direction.normalized;
            MaxRange = maxRange;
            Sequence = sequence;
            Timestamp = timestamp;
        }
    }

    /// <summary>
    /// Intent for a skill cast. Same shape as <see cref="AttackIntent"/> on purpose: a skill is an
    /// attack with a different source of damage, so it travels the same validated pipeline, claims a
    /// sequence from the same per-entity allocator, and can be replayed to a server unchanged.
    ///
    /// It carries no damage number. Damage comes from the skill asset plus the weapon actually held,
    /// resolved by the authority. Every other field is a REQUEST: the authority resolves the skill from the
    /// activation it opened itself, rejects a claimed weapon or range it cannot confirm, and IGNORES
    /// <see cref="Timestamp"/>, <see cref="TargetStatus"/> and <see cref="EffectScale"/> (cooldown uses the
    /// authority clock; the status comes from the skill asset; the scale is read from the caster's own stats).
    /// The fields stay so the data shape is unchanged and so tests can forge them.
    /// </summary>
    public readonly struct SkillIntent
    {
        public readonly int InstigatorCombatId;
        public readonly EntityKind InstigatorKind;
        public readonly string SkillId;
        public readonly SkillData Skill;
        public readonly WeaponData Weapon;
        public readonly Vector3 Origin;
        public readonly Vector3 Direction;
        public readonly float MaxRange;
        public readonly int Sequence;
        public readonly float Timestamp;

        /// <summary>
        /// Identifies one button press. A three arrow volley or an arrow that pierces two bodies submits
        /// several intents for the same activation, and the authority must be able to tell that apart from
        /// the player pressing the skill key again.
        /// </summary>
        public readonly int ActivationId;

        /// <summary>Status the authority should apply to the target if - and only if - the hit is accepted.</summary>
        public readonly StatusSpec TargetStatus;

        /// <summary>
        /// The caster's ability effect scale for this activation (Docs/Design/ATTRIBUTES.md:
        /// clamp(1 + 0.04 * CHA modifier, 0.6, 1.4)), snapshotted by the caster when the cast was accepted
        /// and carried with every intent that activation produces. It is a magnitude for the authority to
        /// bound and apply, not a damage number: the damage itself is still derived by the authority from
        /// the skill asset and the weapon actually held.
        ///
        /// Callers that have no attribute state (an enemy, a synthetic intent, anything predating this
        /// amendment) leave it at 1 and resolve exactly as they did before.
        /// </summary>
        public readonly float EffectScale;

        public SkillIntent(int instigatorCombatId, EntityKind instigatorKind, SkillData skill, WeaponData weapon,
            Vector3 origin, Vector3 direction, float maxRange, int sequence, float timestamp, StatusSpec targetStatus,
            int activationId = 0, float effectScale = 1f)
        {
            InstigatorCombatId = instigatorCombatId;
            InstigatorKind = instigatorKind;
            Skill = skill;
            SkillId = skill != null ? skill.skillId : string.Empty;
            Weapon = weapon;
            Origin = origin;
            Direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.zero;
            MaxRange = Mathf.Max(0.1f, maxRange);
            Sequence = sequence;
            Timestamp = timestamp;
            TargetStatus = targetStatus;
            ActivationId = activationId;
            EffectScale = effectScale > 0f && !float.IsNaN(effectScale) && !float.IsInfinity(effectScale)
                ? effectScale
                : 1f;
        }
    }

    /// <summary>
    /// Where the attacker claims the swing/shot connected. The authority re-resolves the target from its own registry.</summary>
    public readonly struct HitCandidate
    {
        public readonly int TargetCombatId;
        public readonly Vector3 HitPoint;
        public readonly bool Headshot;

        public HitCandidate(int targetCombatId, Vector3 hitPoint, bool headshot)
        {
            TargetCombatId = targetCombatId;
            HitPoint = hitPoint;
            Headshot = headshot;
        }
    }

    /// <summary>
    /// D1a request to begin a swept melee swing. Plain data, the whole of what a client sends: WHO swings, WITH
    /// WHICH weapon, WHICH of the weapon's patterns (at which combo step), the aim the client believes it has
    /// and the command sequence. There is deliberately no hit point, range, timestamp, damage, head flag or
    /// target: the authority validates the request, then places the weapon segment from its own copy of the
    /// attacker's pose and the pattern asset and decides every hit itself.
    /// </summary>
    public readonly struct MeleeSwingIntent
    {
        public readonly int InstigatorCombatId;
        public readonly string WeaponId;
        public readonly int PatternIndex;
        public readonly int ComboStep;
        public readonly float AimYaw;
        public readonly float AimPitch;
        public readonly int Sequence;

        public MeleeSwingIntent(int instigatorCombatId, string weaponId, int patternIndex, int comboStep,
            float aimYawDegrees, float aimPitchDegrees, int sequence)
        {
            InstigatorCombatId = instigatorCombatId;
            WeaponId = weaponId ?? string.Empty;
            PatternIndex = patternIndex;
            ComboStep = comboStep;
            AimYaw = aimYawDegrees;
            AimPitch = aimPitchDegrees;
            Sequence = sequence;
        }
    }

    public enum SwingPhase { Windup, Active, Recovery, Finished }

    public enum SwingEndReason { None, Completed, WallStop, InstigatorDied, InstigatorGone, WeaponChanged, GuardStop }

    /// <summary>One damage event of a swing, as the authority recorded it.</summary>
    public readonly struct MeleeSwingHit
    {
        public readonly int TargetCombatId;
        public readonly HitLocation Location;
        public readonly float Amount;
        public readonly bool Blocked;
        /// <summary>Sample at which the damage was resolved (the end of the target's contact window, or the wall/end sample).</summary>
        public readonly int Sample;

        /// <summary>Sample at which the weapon segment first touched the target.</summary>
        public readonly int FirstSample;
        public readonly Vector3 Point;

        /// <summary>D1b: where on the damage segment the contact was (0 = hilt end, 1 = tip), computed by the authority from the sweep.</summary>
        public readonly float ContactT;

        /// <summary>D1b: the impact-zone multiplier the weapon's bands gave that contact.</summary>
        public readonly float ZoneMultiplier;

        /// <summary>D1b: the target's guard was engaged and broken by this hit.</summary>
        public readonly bool GuardBroken;

        public MeleeSwingHit(int targetCombatId, HitLocation location, float amount, bool blocked, int sample, int firstSample, Vector3 point,
            float contactT = 0f, float zoneMultiplier = 1f, bool guardBroken = false)
        {
            ContactT = contactT;
            ZoneMultiplier = zoneMultiplier;
            GuardBroken = guardBroken;
            TargetCombatId = targetCombatId;
            Location = location;
            Amount = amount;
            Blocked = blocked;
            Sample = sample;
            FirstSample = firstSample;
            Point = point;
        }
    }

    /// <summary>Read-only snapshot of one swing for the client (visual, recoil) and for tools and gates.</summary>
    public readonly struct MeleeSwingStatus
    {
        public readonly int SwingId;
        public readonly int InstigatorCombatId;
        public readonly SwingPhase Phase;
        public readonly SwingEndReason EndReason;
        public readonly float Elapsed;
        /// <summary>Seconds into this swing when unblocked damage was first confirmed. Zero until then. Presentation only.</summary>
        public readonly float HitStopAt;
        public readonly int SamplesProcessed;
        public readonly int SampleCount;
        public readonly int WallContactSample;
        public readonly IReadOnlyList<MeleeSwingHit> Hits;

        /// <summary>D1b: which step of the weapon's combo chain this swing is, and the damage multiplier the chain gave it.</summary>
        public readonly int ComboStep;
        public readonly float StepMultiplier;

        /// <summary>D1b: the resolved timing of this swing (chain step scales and the finisher's extra recovery applied).</summary>
        public readonly Emberdelve.Data.SwingTiming Timing;
        /// <summary>D4b1: complete accepted repeat floor and the sanitized action rate captured at begin.</summary>
        public readonly float RepeatInterval;
        public readonly float ActionSpeedFactor;

        /// <summary>
        /// D1c2: total degrees (yaw plus pitch, summed over every step of the swing) by which the authority's turn ceiling
        /// held its swept aim pose back from the reported pose and DISCARDED. 0 for any honest turn.
        /// </summary>
        public readonly float TurnClampedDegrees;

        /// <summary>
        /// B2: where the blade met level geometry when the swing was wall-stopped (world space, the authority's own
        /// geometry), the surface normal there (zero when the contact has none, e.g. a buried hand), and whether the
        /// point is valid. Presentation only: spark and camera kick read it, nothing in damage does.
        /// </summary>
        public readonly Vector3 WallPoint;
        public readonly Vector3 WallNormal;
        public readonly bool HasWallPoint;

        /// <summary>U3C: true when the sweep keeps the aim the swing began with (CombatFlowTuning.commitSwingAim); false = it follows the live aim at the turn ceiling.</summary>
        public readonly bool AimCommitted;

        /// <summary>U3C3: 0 for an ordinary swing, otherwise the 1-based number of the riposte strike this swing is (the damage multiplier is then the weapon's riposte multiplier).</summary>
        public readonly int RiposteStrike;
        public readonly SwingFrame PresentationFrame;

        public MeleeSwingStatus(int swingId, int instigatorCombatId, SwingPhase phase, SwingEndReason endReason,
            float elapsed, int samplesProcessed, int sampleCount, int wallContactSample, IReadOnlyList<MeleeSwingHit> hits,
            int comboStep = 0, float stepMultiplier = 1f, Emberdelve.Data.SwingTiming timing = default,
            float turnClampedDegrees = 0f, Vector3 wallPoint = default, Vector3 wallNormal = default, bool hasWallPoint = false,
            float repeatInterval = 0f, float actionSpeedFactor = 1f, bool aimCommitted = false, int riposteStrike = 0, SwingFrame presentationFrame = default, float hitStopAt = 0f)
        {
            HitStopAt = hitStopAt;
            PresentationFrame = presentationFrame;
            RiposteStrike = riposteStrike;
            AimCommitted = aimCommitted;
            WallPoint = wallPoint;
            WallNormal = wallNormal;
            HasWallPoint = hasWallPoint;
            TurnClampedDegrees = turnClampedDegrees;
            ComboStep = comboStep;
            StepMultiplier = stepMultiplier;
            Timing = timing;
            RepeatInterval = repeatInterval;
            ActionSpeedFactor = actionSpeedFactor;
            SwingId = swingId;
            InstigatorCombatId = instigatorCombatId;
            Phase = phase;
            EndReason = endReason;
            Elapsed = elapsed;
            SamplesProcessed = samplesProcessed;
            SampleCount = sampleCount;
            WallContactSample = wallContactSample;
            Hits = hits;
        }

        public bool Finished => Phase == SwingPhase.Finished;
        public bool WallStopped => EndReason == SwingEndReason.WallStop;
        public PreviewSwing Pose => new PreviewSwing(SwingId, PresentationFrame, Timing, Elapsed, HitStopAt,
            WallContactSample, SampleCount, WallStopped, HasWallPoint, GuardStopped, WallPoint, WallNormal);

        public bool GuardStopped => EndReason == SwingEndReason.GuardStop;
        public bool Recoiled => WallStopped || GuardStopped;
    }

    /// <summary>
    /// B2: read-only view of an instigator's melee combo chain for the HUD pips. Implemented by the authority next to
    /// <see cref="ICombatAuthority.TryGetExpectedComboStep"/>; it changes nothing.
    /// </summary>
    public interface IComboStateSource
    {
        /// <summary>
        /// False when the instigator is unknown or its held weapon has no combo chain (ranged, shield, single pattern).
        /// Otherwise <paramref name="total"/> is the chain length, <paramref name="step"/> the number of chain steps
        /// already started in the live chain (0 = no live chain; the finisher in progress counts as <paramref name="total"/>),
        /// and <paramref name="windowRemaining"/> the seconds left before the live chain would reset on the authority
        /// clock (0 when none; while a swing is still running it also includes the time until its recovery begins).
        /// </summary>
        bool TryGetComboState(int instigatorCombatId, out int step, out int total, out float windowRemaining);
    }

    public interface ICombatAuthority
    {
        /// <summary>
        /// D1a: asks the authority to begin a swept melee swing. The authority validates the request (alive,
        /// weapon equal to the one the instigator actually holds, the pattern belongs to that weapon at that
        /// combo step, command sequence, cooldown on its own clock, no swing already running, aim consistent with
        /// the pose it holds) and, when accepted, steps the swing on its own tick, sweeping the pattern's
        /// weapon segment through the targets' hit volumes. Returns the swing id on success.
        /// </summary>
        bool TryBeginMeleeSwing(in MeleeSwingIntent intent, out int swingId, out string reason);

        /// <summary>State of a running or recently finished swing. False when the id is unknown or has aged out.</summary>
        bool TryGetMeleeSwingStatus(int swingId, out MeleeSwingStatus status);

        /// <summary>
        /// D1b: the combo step the authority would accept next for this instigator. 0 when it has no running chain, the
        /// combo window ran out, the weapon changed, it died, or the chain is complete. This is the authority's own state,
        /// so a client asks it instead of counting steps itself.
        /// </summary>
        bool TryGetExpectedComboStep(int instigatorCombatId, out int step);

        /// <summary>Returns true when the authority accepted the intent and applied damage.</summary>
        bool SubmitAttack(AttackIntent intent, HitCandidate hit);

        /// <summary>Asks the authority to launch one ranged projectile; no target or block result is client supplied.</summary>
        bool LaunchProjectile(AttackIntent intent);

        /// <summary>
        /// Opens a skill activation. This is the ONLY way a skill cast starts, and the authority decides
        /// everything about it from its own state: the caster must own the skill in its kit, be alive, hold the
        /// weapon the skill needs, be off cooldown on the authority clock, and be able to pay the mana and the
        /// ammo, which the authority itself spends from the caster's own components. A cast that is refused
        /// spends nothing. On success the authority allocates the activation id the cast's hits must carry
        /// (<see cref="SkillIntent.ActivationId"/>); an id the authority did not hand to that caster for that
        /// skill, or one past its hit budget or window, is refused by <see cref="SubmitSkill"/>. The caller
        /// passes a skill id and nothing else: weapon, scale, status specs and costs come from the authority.
        /// </summary>
        bool TryBeginSkillCast(int casterCombatId, string skillId, out int activationId, out string reason);

        /// <summary>
        /// The caster reports that the effect finished. The authority closes the activation (no later hit can
        /// ride on it) and applies the skill's own self status, taken from the skill asset and scaled by the
        /// caster's own effect scale, after the hits so a cry does not empower itself. R1c3: the authority also
        /// completes a cast nobody completed, once its window is over, on its own clock (the same code path, the buff
        /// lands exactly once), so skipping this call neither keeps the activation open nor costs the caster its buff;
        /// calling it early only closes the activation early.
        /// </summary>
        bool CompleteSkillCast(int casterCombatId, int activationId);

        /// <summary>
        /// Returns true when the authority accepted the skill hit and applied its damage (and the skill's own
        /// target status). The hit must belong to an open activation of this caster (see
        /// <see cref="TryBeginSkillCast"/>); the claimed weapon, range, hit point, headshot flag, timestamp,
        /// effect scale and status are requests that are bounded or ignored. Skills share the anti-replay
        /// sequence with everything else this entity does.
        /// </summary>
        bool SubmitSkill(SkillIntent intent, HitCandidate hit);

        /// <summary>Launches one projectile for an open ranged-skill activation; targets are discovered during flight.</summary>
        bool LaunchSkillProjectile(SkillIntent intent, int projectileIndex);

        // ---- R1c1: sender-bound commands -------------------------------------------------------------------------
        // The same commands, carrying the identity of whoever sent them. The authority refuses, before reading or
        // changing any state, a command whose instigator/caster combat id the sender does not own (see
        // CombatSenders.Authorize). Player code uses these with PlayerRig.CombatSender; the overloads above stay the
        // local trusted path for enemies, fixtures and tools.

        bool SubmitAttack(CombatSenderId sender, AttackIntent intent, HitCandidate hit, out string reason);
        bool TryBeginMeleeSwing(CombatSenderId sender, in MeleeSwingIntent intent, out int swingId, out string reason);
        bool LaunchProjectile(CombatSenderId sender, AttackIntent intent, out string reason);
        bool TryBeginSkillCast(CombatSenderId sender, int casterCombatId, string skillId, out int activationId, out string reason);
        bool CompleteSkillCast(CombatSenderId sender, int casterCombatId, int activationId);
        bool SubmitSkill(CombatSenderId sender, SkillIntent intent, HitCandidate hit, out string reason);
        bool LaunchSkillProjectile(CombatSenderId sender, SkillIntent intent, int projectileIndex, out string reason);

        // ---- R1c2: authority-owned kit state ---------------------------------------------------------------------
        // The authority keeps each entity's kit epoch, mana, ammunition, reload and open cast in its own record,
        // ticks regeneration and reload on its own clock and validates/spends every command against that record.
        // The rig seeds it at defined points and reads it back to display; it never writes numbers into it.

        /// <summary>The one seeding API: class apply, death, respawn, equipment revision, weapon change. See <see cref="KitSeedReason"/>.</summary>
        bool SeedKit(CombatSenderId sender, int combatId, in KitSeed seed, out string reason);

        /// <summary>Read-only view of the entity's kit record. False when the entity has none.</summary>
        bool TryGetKit(int combatId, out KitView view);

        /// <summary>Seconds until the authority accepts this skill again from this entity. False when the entity has no kit record.</summary>
        bool TryGetSkillCooldown(int combatId, string skillId, out float remaining);

        /// <summary>Starts a reload of the weapon in hand; the authority runs the timer and moves the rounds.</summary>
        bool TryStartReload(CombatSenderId sender, int combatId, out string reason);

        /// <summary>Explicitly discard one loaded round. Rejected projectile launches leave ammunition untouched.</summary>
        bool TryForfeitRound(CombatSenderId sender, int combatId);

        // ---- R1c3: movement abilities are validated, not executed ------------------------------------------------
        // The client runs the dash through its own controller. When it ends it reports where it stopped; the authority checks
        // that against the skill data (distance), its own clock (timing) and the level (no passing through geometry), and
        // puts the entity back at the furthest honest point when the report is not true. True = accepted untouched.

        bool ReportDashResult(CombatSenderId sender, int casterCombatId, int activationId, Vector3 endPosition, out string reason);
    }

    /// <summary>
    /// What the authority reads about a skill caster. Implemented by the entity (the player rig), never
    /// supplied by a caller: the active kit decides which skills can be cast, the mana pool is the one the
    /// authority spends from, the effect scale is the caster's own CHA-derived value and the epoch changes
    /// whenever the kit is re-applied or cleared (class apply, death, respawn) so stale cooldown stamps die
    /// with it. Local seam only: a server would read the same answers from replicated state.
    /// </summary>
    public interface ISkillCasterState
    {
        IReadOnlyList<SkillData> ActiveSkills { get; }
        IPreviewMana Mana { get; }
        float AbilityEffectScale { get; }
        int KitEpoch { get; }
    }

    // Optional capabilities of the scene fixtures, separate from the raid command stream.
    internal interface IPreviewCombatTiming
    {
        float Now { get; }
        CombatFlowTuning Flow { get; }
        float GuardReadySeconds { get; }
        float RiposteWindowRemaining(int combatId);
        LayerMask SwingBlockerMask { get; }
    }

    internal interface IPreviewAttackState
    {
        float AttackLockRemaining(int combatId, WeaponData weapon);
        bool SimulateBallistics { get; }
        string LastAttackRejectReason { get; }
    }

    internal interface IPreviewAmmunition
    {
        bool TryGetLoadedRounds(string uid, string weaponId, out int count);
        bool HostGrantReserve(int combatId, int amount);
    }

    internal interface ITrainingRoster
    {
        IReadOnlyList<ICombatEntity> All { get; }
        int SenderCount { get; }
        void SetFriendlyFire(bool value);
        void Reset();
        bool Bind(int player, int id, out string reason);
        CombatSenderId SenderOf(int id);
        int AllocateId();
        void Register(int id, ICombatEntity actor);
        void Unregister(int id, ICombatEntity actor);
        int NextSequence(int id);
        bool TryScene(out ICombatAuthority authority);
        bool TryGet(int id, out ICombatEntity actor);
        bool TryGetNearestHostilePlayer(ICombatEntity seeker, Vector3 position, float distance,
            int preferred, float switchFactor, out ICombatEntity actor);
    }
}
#endif
