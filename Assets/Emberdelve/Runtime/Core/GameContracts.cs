using UnityEngine;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Level;
using Emberdelve.Rules;
using Emberdelve.BladeDefense;

namespace Emberdelve.UI
{
    public interface ICharacterManaView
    {
        bool HasCharacterMana { get; }
        float CharacterMana { get; }
        float CharacterMaxMana { get; }
    }
}

namespace Emberdelve.Core
{

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    /// <summary>The interaction host owns the bag. Interactables inspect totals and the authored catalog only.</summary>
    public interface ICarriedLoot
    {
        int RecoveredValue { get; }
        int TotalUnits { get; }
        Emberdelve.Items.ItemCatalog Catalog { get; }
    }

    /// <summary>Optional control surface for the effects panel in authored preview scenes.</summary>
    public interface IEffectsMenuHost
    {
        Emberdelve.Level.DungeonLayoutData Layout { get; }
        bool PlayerReady { get; }
        bool MenuRunning { get; }
        bool MenuDismissed { get; }
        bool CanOpenEffects { get; }
        bool InventoryOpen { get; }
        void ShowEffects(object owner, bool show);
    }
#endif

    public interface IDamageable
    {
        bool IsDead { get; }
        float CurrentHealth { get; }
        float MaxHealth { get; }
        void ApplyDamage(DamageInfo damage);
    }

    public interface ICombatant
    {
        EntityKind Kind { get; }
        int CombatId { get; }
        Vector3 CombatCenter { get; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Only the scene-based combat fixtures raycast a head. Raid hits use the baked shapes.
        Collider HeadCollider { get; }
#endif

        /// <summary>
        /// Who this entity fights for (R7). A player's team id is derived from its party (<see cref="Emberdelve.Combat.CombatTeams.TeamForParty"/>),
        /// so two parties are hostile to each other (PvP) and party mates are friendly; monsters use
        /// <see cref="Emberdelve.Combat.CombatTeams.MonsterTeam"/> and are hostile to every player.
        /// </summary>
        int TeamId { get; }
    }

    /// <summary>
    /// R7: an entity that belongs to one player. The id is the player's identity in the run (not the combat id, which
    /// identifies a body): every player-scoped event carries it and every per-player rule is keyed on it.
    /// </summary>
    public interface IPlayerOwned
    {
        int PlayerId { get; }
        int PartyId { get; }
    }

    /// <summary>
    /// R7: whether an entity is still part of the fight. A player who extracted left the dungeon: no monster targets them
    /// and no weapon or skill can hit them. Dead players are covered by <see cref="IDamageable.IsDead"/>.
    /// </summary>
    public interface IRunParticipant
    {
        bool IsInPlay { get; }
    }

    /// <summary>
    /// R7: the entity that owns the presentation of a combat result. The authority resolves a hit and hands the result to
    /// the entities involved; a player rig turns it into events carrying ITS player id, so the authority never raises a
    /// HUD event or looks at who is "the" local player.
    /// </summary>
    public interface IPlayerCombatFeedback
    {
        /// <summary>This player was hit (damage already applied).</summary>
        void OnDamageTaken(in DamageInfo damage);

        /// <summary>This player's attack hit something.</summary>
        void OnHitDealt(in HitFeedback feedback);
    }

    /// <summary>
    /// Attackers expose their outgoing damage multipliers here instead of multiplying damage themselves.
    /// The combat authority reads it when it resolves a hit, which is the same information a server
    /// would read from its own replicated stats.
    /// </summary>
    public interface IDamageOutgoingProvider
    {
        float GetOutgoingDamageMultiplier(Emberdelve.Data.WeaponData weapon);
    }

    /// <summary>
    /// Attackers whose gear adds a FLAT amount to the weapon's own authored base damage expose it here, on a
    /// channel deliberately separate from <see cref="IDamageOutgoingProvider">IDamageOutgoingProvider</see>:
    /// a flat bonus is not a multiplier, so it is not smuggled into one and a multiplier is not reinterpreted
    /// as a flat. The combat authority reads it from the instigator it already validated, at the same
    /// accepted-hit boundary as the multiplier, so a client, an <see cref="Emberdelve.Combat.AttackIntent"/>
    /// or a <see cref="Emberdelve.Combat.SkillIntent"/> can never supply a bonus. An entity that does not
    /// implement this (an enemy, anything with no rolled gear) contributes 0 and resolves exactly as before.
    ///
    /// Same local seam as the multiplier provider: it is how the local authority reads its own actor's state,
    /// which is what a real server would read from replicated data. It is not proof of server authority (U3).
    /// </summary>
    public interface IDamageFlatWeaponBonusProvider
    {
        /// <summary>
        /// Flat damage added to the weapon's authored base BEFORE range falloff, charge, the outgoing
        /// multiplier, the ability scale and headshot. Keyed on the weapon actually used, so a melee affix
        /// contributes nothing to a ranged shot and a projectile affix nothing to a swing. The reader
        /// sanitizes the claim: NaN, ±Infinity and a negative total all count as 0.
        /// </summary>
        float GetFlatWeaponDamageBonus(Emberdelve.Data.WeaponData weapon);
    }

    public interface IWeaponBreakable
    {
        bool ApplyWeaponDamage(float damage, Vector3 direction = default);
    }

    /// <summary>One object that is both damageable and a combat participant (player rig, enemy agent).</summary>
    public interface ICombatEntity : IDamageable, ICombatant, Emberdelve.Interaction.ISceneCombatant
    {
    }

    /// <summary>
    /// The weapon the AUTHORITY believes an entity is holding right now. The combat authority resolves the
    /// weapon from here and rejects an <see cref="Emberdelve.Combat.AttackIntent"/> that names a different one,
    /// so damage, reach and cooldown never come from a client-chosen asset. A player reports its loadout's
    /// active hand; an enemy reports its authored attack weapon. An instigator that does not implement this
    /// cannot submit weapon attacks at all (reject by default, not trust by default). Local seam only: a server
    /// would read the same answer from replicated equipment.
    /// </summary>
    public interface IActiveWeaponProvider
    {
        Emberdelve.Data.WeaponData ActiveWeapon { get; }
    }

    /// <summary>Optional action-rate read on a registered entity. The offline authority reads it locally; U3B must own its server equivalent. Never supplied by an intent.</summary>
    public interface IActionSpeedSource
    {
        float ActionSpeedFactor { get; }
    }

    /// <summary>
    /// Optional companion of <see cref="IActiveWeaponProvider"/>: a counter that goes up on EVERY change of the held
    /// weapon (also a change that is undone before anyone looked: an A-B-A swap inside one frame). The combat authority
    /// remembers it with a combo chain and a running swing and drops both when it differs, because comparing the
    /// current weapon with the chain's weapon cannot see A-B-A. An entity that does not implement it reports 0 (weapon
    /// identity comparison only, as before).
    /// </summary>
    public interface IWeaponChangeSource
    {
        int WeaponChangeCount { get; }
    }

    /// <summary>
    /// The authoritative aim pose of an entity that can swing a swept melee weapon (D1a): the eye position and
    /// the yaw/pitch (degrees, pitch positive DOWN, i.e. Quaternion.Euler(pitch, yaw, 0)) of its view. The
    /// combat authority reads this on its own tick to place the weapon segment, so a swing is positioned from
    /// the attacker's pose and the pattern data, never from anything the client sends with the intent. Local
    /// seam only: a server would read the same answer from the replicated pose.
    /// </summary>
    public interface IAimPoseProvider
    {
        bool TryGetAimPose(out Vector3 eye, out float yawDegrees, out float pitchDegrees);
    }

    /// <summary>Defenders expose their active guard through this so damage is reduced by the authority, not by the attacker.</summary>
    public interface IDefenseProvider
    {
        bool TryGetGuardReduction(in DamageInfo incoming, out float reduction);
    }

    /// <summary>
    /// A defender whose guard can be BROKEN (D1b). The resolver hands it the hit (which carries the attacker's impact
    /// power) and the authority's tuning, and the defender answers with the reduction it applies and whether its impact
    /// resist was reached. The directional rule (frontal arc, never from behind) stays the defender's own. A defender
    /// that only implements IDefenseProvider keeps the old behaviour (no break).
    /// </summary>
    /// <summary>A target a heavy hit can stagger (a monster). The combat authority asks after an accepted, unblocked hit; the target decides from its own data.</summary>
    public interface IStaggerable
    {
        /// <summary>True when the hit staggered the target (impact power at or above its stagger resist, not immune).</summary>
        bool TryStagger(float impactPower);
    }

    public interface IGuardBreakDefender
    {
        bool TryResolveGuard(in DamageInfo incoming, Emberdelve.Data.CombatFlowTuning tuning, out GuardResult result);
    }

    /// <summary>
    /// D1c5: an entity that reports whether its guard is up right now (the existing <c>PlayerRig.IsGuarding</c> read).
    /// The combat authority refuses a melee swing begin while the instigator reports true, so a forged client cannot
    /// block and attack at once. The guard flag itself is still client-held until U3B; this only removes the offline
    /// window. Optional: an entity that does not implement it is never refused.
    /// </summary>
    public interface IGuardStateSource
    {
        bool IsGuarding { get; }
    }

    /// <summary>
    /// Defenders that wear physical armor expose their CURRENT effective armor rating here, so the mitigation
    /// is the authority's own read of the defender on the hit it already accepted - the same shape as
    /// <see cref="IDefenseProvider"/>. An <see cref="Emberdelve.Combat.AttackIntent"/>/
    /// <see cref="Emberdelve.Combat.SkillIntent"/> carries no armor claim and cannot be made to carry one, and
    /// an attacker's own rating is never consulted for damage it receives.
    ///
    /// The contract is OPTIONAL: an entity that does not implement it (an enemy, a rig with no armor on it)
    /// has a rating of 0 and resolves bit-for-bit as it did before this slice. The rating is a flat number of
    /// armor points - direction-independent, independent of guard/parry/shield behaviour, and never a
    /// Blocked flag. See Docs/Design/ARMOR_RULES.md for the prototype mitigation rule the resolver applies.
    /// Same local seam as the guard and outgoing-damage providers: how the local authority reads its own
    /// actor's state, which is what a real server would read from replicated gear. Not proof of server
    /// authority (U3).
    /// </summary>
    public interface IArmorRatingProvider
    {
        /// <summary>
        /// The defender's effective armor rating right now: the fixed authored <see cref="Emberdelve.Data.SkillStat.Armor"/>
        /// flat modifiers plus the rolled armor affix points of the very instances being worn, summed once.
        /// The resolver sanitizes the claim: NaN, ±Infinity and a negative rating all count as 0.
        /// </summary>
        float GetArmorRating();
    }

    /// <summary>
    /// R2: the entity that acts on an <see cref="IInteractable"/>. Every interaction names its actor, so distance, line
    /// of sight, alive state, the bag that receives loot and the extraction rule are all evaluated for THAT player and
    /// never for a global "the player".
    /// </summary>
    public interface IInteractionActor : IPlayerOwned
    {
        bool IsAlive { get; }

        /// <summary>World position reach and line of sight are measured from (chest height on a player).</summary>
        Vector3 InteractionOrigin { get; }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>The actor's own bag (the item catalog comes from it). A host never trusts it for the carried value: it keeps its own session record.</summary>
        ICarriedLoot Inventory { get; }
#endif
    }

    /// <summary>Optional effective duration multiplier read from the authority-registered caster, never from cast intent.</summary>
    public interface ISkillCooldownSource
    {
        float SkillCooldownFactor { get; }
    }

    /// <summary>Optional actor-owned chest-opening rate. A server must own the equivalent stat read.</summary>
    public interface IInteractionSpeedSource
    {
        float InteractionSpeedFactor { get; }
    }

    /// <summary>Optional per-actor hold duration. The interactor freezes it for one uninterrupted attempt.</summary>
    public interface IActorHoldDuration
    {
        float ResolveHoldDuration(IInteractionActor actor);
    }

    /// <summary>Optional begin/cancel notifications for holds whose authority must observe the uninterrupted attempt.</summary>
    public interface IInteractableHoldLifecycle
    {
        bool OnHoldStarted(IInteractionActor actor);
        void OnHoldProgress(IInteractionActor actor);
        void OnHoldCanceled(IInteractionActor actor);
    }

    /// <summary>Whether this hold must be restarted if the actor moves away.</summary>
    public interface IStationaryHold
    {
        bool CancelOnMovement { get; }
    }

    /// <summary>Anything a player can act on with the interact key. R2: every call carries the acting entity.</summary>
    public interface IInteractable
    {
        string PromptText { get; }
        bool RequiresHold { get; }
        float HoldDuration { get; }
        bool CanInteract(IInteractionActor actor, out string blockedReason);
        void OnHoldComplete(IInteractionActor actor);
        void OnInteractInstant(IInteractionActor actor);
    }
}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
namespace Emberdelve.Items
{
    /// <summary>What a loot holder must provide so pickups can hand items to the player.</summary>
    public interface ILootHost
    {
        /// <summary>R2: takes the units for THIS actor's bag (the host keeps its own per-player record; it never falls back to a default player).</summary>
        bool CollectLoot(IInteractionActor actor, ItemData item, int amount);
        void SpawnLoot(ItemData item, int amount, Vector3 worldPosition);
    }

    /// <summary>
    /// R4: a host that owns enemy drops. The enemy reports where and what died (data + stable key); the host rolls the
    /// drop table with the raid's seed and issuer and spawns the result, gear as concrete instances. The enemy never
    /// rolls anything itself.
    /// </summary>
    public interface IEnemyDropHost : ILootHost
    {
        void DropEnemyLoot(EnemyData enemy, string dropKey, Vector3 position, Transform body = null);
    }

    /// <summary>
    /// The counted half of the loot contract, for a host that can say how much of an offer it actually
    /// committed. A source container (a chest, a pickup on the ground) has to decrement what it holds by the
    /// units that really landed, and <see cref="ILootHost.CollectLoot"/> cannot express a partial result:
    /// its bool is true only when everything landed, so a false leaves the container guessing.
    ///
    /// A host that only implements <see cref="ILootHost"/> keeps working unchanged; the containers fall back
    /// to measuring the bag that host reports, which is what <see cref="LootCollection"/> does explicitly
    /// rather than reading a false as zero.
    /// </summary>
    public interface ICountedLootHost : ILootHost
    {
        /// <summary>
        /// Commits as much of <paramref name="amount"/> as the host can carry and returns the exact number of
        /// units it took: 0 when it took none, <paramref name="amount"/> when it took all of them, and
        /// something in between when it took part. It never returns a negative number or more than was asked.
        /// </summary>
        int CollectLootCounted(IInteractionActor actor, ItemData item, int amount);
    }

    /// <summary>
    /// The optional instance half of the loot contract (U2B9): a host that can take an item that already
    /// exists - one concrete rolled gear item with its UID, its rarity and its accepted affix records - and
    /// take it as <em>that</em> item.
    ///
    /// It is deliberately separate from <see cref="ILootHost"/> and <see cref="ICountedLootHost"/> rather than
    /// an extra method on them: a host written before instances existed keeps compiling and keeps behaving
    /// exactly as it did, and a container can tell the two apart instead of guessing. A host that does not
    /// implement this interface is a refusal for a rolled drop, never a fallback - handing an already-rolled
    /// item to <see cref="ILootHost.CollectLoot"/> would take only its definition, mint a fresh Common
    /// identity and throw the rolled rarity and affixes away.
    /// </summary>
    public interface IInstanceLootHost : ILootHost
    {
        /// <summary>
        /// Takes this exact instance, or refuses and changes nothing. The instance the host accepts is the same
        /// object it was handed: no mint, no copy, no reroll, no quantity change. The reason says why a refusal
        /// happened (no room, a duplicate identity, a run state that may not receive loot, a host that does not
        /// carry instances at all).
        /// </summary>
        bool TryCollectLootInstance(IInteractionActor actor, IBagItem instance, out string reason);
    }

    public interface IRaidSessionHost
    {
        ITrainingLoot Session { get; }
        GameConfig Config { get; }
        RunState State { get; }
        bool FailNextGroundDropPublicationForProof { get; set; }
        void ParentDrop(GameObject pickup, Vector3 position);
    }

    public interface ITrainingLoot
    {
        ulong RaidSeed { get; }
        void Bind(IRaidSessionHost host);
        void Attach(Player.ITrainingBag bag);
        void DropEnemyLoot(EnemyData enemy, string dropKey, Vector3 position);
        void SpawnLoot(ItemData item, int amount, Vector3 position);
    }

    public interface IPreviewPickup : IInteractable
    {
        Transform transform { get; }
        bool isActiveAndEnabled { get; }
        bool IsSpent { get; }
        bool HasInstance { get; }
        bool TryCollectFromNetwork(IInteractionActor actor);
        GameObject gameObject { get; }
        ItemData Item { get; }
        Vector3 HomePosition { get; }
        void Configure(ItemData item, int amount, MonoBehaviour host);
        void PlaceAt(Vector3 position);
    }
}

namespace Emberdelve.Level
{
    public interface IPreviewMap
    {
        Transform transform { get; }
        GameObject gameObject { get; }
        DungeonLayoutData RuntimeLayout { get; }
        DungeonLayoutData StagingTemplate { get; }
        INavigationGrid NavigationGrid { get; }
        AI.INavigationProvider Routes { get; }
        bool AcceptsSessionPlan { get; }
        bool RuntimeMapValidationComplete { get; }
        RoyalePartyMode? AppliedRoyaleMode { get; }
        bool EnsureInitialContentReady(out string reason);
        bool ClearCell(Vector2Int cell);
        System.Collections.Generic.IEnumerable<Vector2Int> InitialBotAlternatives(int index,
            System.Collections.Generic.IReadOnlyList<Vector2Int> seats);
        DungeonModulePlan CopyAppliedPlan();
        void RetireRuntimeContent();
        void DiscardStagedFloor();
    }

    public interface IPreviewChests
    {
        int Count { get; }
        DungeonLayoutData BuiltLayout { get; }
        void Retire();
    }

    internal interface IPreviewPopulation
    {
        bool InitializeEnemies();
    }

    public interface IPreviewArrival : IInteractionActor
    {
        GameObject gameObject { get; }
        Transform transform { get; }
        bool IsDead { get; }
        bool IsExtracted { get; }
        bool IsInPlay { get; }
        bool IsInFloorTransit { get; }
        bool HasMovement { get; }
        bool TryBeginFloorTransit(out string reason, bool spectateParty = false);
        void ApplyDamage(DamageInfo damage);
    }

    public interface ITrainingPortal : IInteractable
    {
        Transform transform { get; }
        bool Available(int party, int floor);
        bool Enter(IInteractionActor actor);
    }

    public interface ITrainingExit : IInteractable
    {
        int Floor { get; }
        Transform transform { get; }
        bool isActiveAndEnabled { get; }
    }

    public interface ITrainingEncounter
    {
        SwarmSchedule Swarm { get; }
        ITrainingExit Exit { get; }
        System.Collections.Generic.IEnumerable<ITrainingPortal> ActiveSlots();
    }

    public interface ITrainingSeat
    {
        bool IsBot { get; }
        bool IsRunning { get; }
        int Floor { get; }
        ITrainingBotBody Body { get; }
    }

    public interface ITrainingMatch
    {
        RunState State { get; }
        System.Collections.Generic.IReadOnlyList<ITrainingSeat> Roster { get; }
        ITrainingSeat SeatOf(IInteractionActor actor);
        ITrainingEncounter EncounterFor(int floor);
        bool TryGetRoyaleFloorClock(int floor, out float elapsed, out float remaining);
        bool IsRoyaleFloorOpen(int floor);
        bool CanQueueDescent(IInteractionActor actor, int sourceFloor, out string reason);
        bool ExtractionAllowed(IInteractionActor actor, out string reason);
        bool BeginExtraction(IInteractionActor actor, out string reason);
    }

    public interface ITrainingMember : ITrainingBotBody, Player.ITrainingInventoryOwner, Player.IHudActor, ICombatEntity
    {
        new int PlayerId { get; }
        new int CombatId { get; }
        new bool IsDead { get; }
        new bool IsInPlay { get; }
        new bool IsExtracted { get; }
        new void ApplyDamage(DamageInfo damage);
        Items.OfflineAmmunition CapturePreparedAmmo(Items.LoadoutSnapshot kit);
        new Player.ITrainingBag Inventory { get; }
        new Player.ITrainingEquipment Equipment { get; }
        new CharacterClassData Class { get; }
        Player.ITrainingHealth Health { get; }
        uint FloorMovementGeneration { get; }
        void AssignParty(int party, bool local);
        void ApplyClass(CharacterClassData data, GameConfig config);
        void SetRoyaleFloor(int floor);
        bool TryEndFloorTransit(Vector3 position, Quaternion rotation, out string reason, int destinationFloor = 0);
        void WireRig();
        void MarkExtracted();
    }

    public interface ITrainingBotBody : IPreviewArrival
    {
        int PartyId { get; }
        int CombatId { get; }
        Vector3 AimOrigin { get; }
        float CurrentHealth { get; }
        float ActionSpeedFactor { get; }
        WeaponData ActiveWeapon { get; }
        Player.IPreviewHealth Vitals { get; }
        ITrainingMotion Motion { get; }
        ITrainingLook Look { get; }
        void SetInputEnabled(bool enabled);
        bool SwitchToBackup();
        bool HasSpaceFor(ItemData item, bool unique);
    }

    public interface ITrainingLook
    {
        Transform AimTransform { get; }
        float Pitch { get; }
        void ApplyAimPose(float yaw, float pitch);
    }

    public interface ITrainingMotion
    {
        void CancelDash();
        Vector3 DesiredMoveIntent { get; }
        bool ExternalDriven { get; set; }
        void Step(in Net.Rules.MoveInputFrame frame, float dt);
    }

    public interface ITrainingMelee
    {
        bool enabled { get; set; }
        void Initialize(WeaponData weapon);
        bool RemoteDriven { get; set; }
        bool IsSwinging { get; }
        int ComboStep { get; }
        void SetRemoteGuard(bool held);
        void SetRemoteAttack(bool held);
    }

    public interface ITrainingRanged
    {
        bool enabled { get; set; }
        WeaponData Weapon { get; }
        bool IsReloading { get; }
        int MaxReserve { get; }
        void Initialize(WeaponData weapon, int startingReserve = 0, int maxReserve = 0, int startingMagazine = -1);
        bool HasAmmo(int count);
        bool TryConsumeAmmo(int count);
        void ApplyKitView(in Combat.KitView view);
        bool RemoteDriven { get; set; }
        bool IsDrawing { get; }
        int Magazine { get; }
        int Reserve { get; }
        float Charge { get; }
        void CancelDraw();
        Net.Rules.CombatRefusalCode ServerRequestReload();
        bool ServerBeginDraw(out Net.Rules.CombatRefusalCode refusal);
        bool ServerReleaseDraw(out Net.Rules.CombatRefusalCode refusal, out float charge, out string reason);
    }

    internal interface IPreviewLayout
    {
        bool enabled { get; set; }
        GameConfig Config { get; }
        DungeonLayoutData Layout { get; }
        bool SetRuntimeLayout(DungeonLayoutData layout);
        bool RequireRuntimeLayoutBeforeStart();
        bool CompleteRuntimeLayoutInstallation();
        bool RuntimeLayoutInstallationComplete { get; }
        bool SetRuntimeDungeonSceneName(string sceneName);
        RoyalePartyMode? RoyaleMode { get; }
        bool ConfigureRoyale(RoyalePartyMode mode);
    }
}
#endif
