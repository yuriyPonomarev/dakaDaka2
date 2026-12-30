#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using UnityEngine;
using Emberdelve.Core;
using Emberdelve.Data;

namespace Emberdelve.Combat
{
    /// <summary>
    /// The single hostility rule (R7). A player's team is its PARTY (<see cref="TeamForParty"/>); monsters share
    /// <see cref="MonsterTeam"/>.
    ///   different team            -> hostile (monster vs player, and party vs party: PvP is on)
    ///   same team, monsters       -> not hostile
    ///   same team, same party     -> friendly, unless <see cref="FriendlyFire"/> is on
    /// An entity that left the dungeon (<see cref="IRunParticipant.IsInPlay"/> false) is nobody's enemy.
    /// </summary>
    public static class CombatTeams
    {
        /// <summary>Team of party 0, and the default of a player rig nobody has assigned to a party (a solo run).</summary>
        public const int PlayerTeam = Rules.TrainingTeams.Solo;
        public const int MonsterTeam = Rules.TrainingTeams.Monsters;

        /// <summary>The largest party the dungeon admits (DND_PARITY: parties of up to 3). The run director enforces it; GameConfig can lower it.</summary>
        public const int DefaultMaxPartySize = Rules.TrainingTeams.PartyLimit;

        /// <summary>
        /// Friendly fire between members of one party (the shipped config turns it ON, owner decision 30 Nov). Per-run state: the run
        /// director sets it from <c>GameConfig.friendlyFire</c> when a run starts and <see cref="CombatRegistry.ResetForRun"/> clears it.
        /// </summary>
        public static bool FriendlyFire { get; set; }

        /// <summary>Party 0 is team 0 (compatible with the old constant); party p >= 1 is team p + 1, which skips the monster team.</summary>
        public static int TeamForParty(int partyId) => Rules.TrainingTeams.Party(partyId);

        public static bool IsMonsterTeam(int teamId) => teamId == MonsterTeam;

        public static bool AreHostile(ICombatEntity instigator, ICombatEntity target) => AreHostile(instigator, target, FriendlyFire);

        public static bool AreHostile(ICombatEntity instigator, ICombatEntity target, bool friendlyFire)
        {
            if (instigator == null || target == null) return false;
            if (instigator.CombatId == target.CombatId) return false;
            if (target is IRunParticipant targetParticipant && !targetParticipant.IsInPlay) return false;
            if (instigator is IRunParticipant instigatorParticipant && !instigatorParticipant.IsInPlay) return false;
            if (instigator.TeamId != target.TeamId) return true;
            if (IsMonsterTeam(instigator.TeamId)) return false;
            return friendlyFire;
        }
    }

    /// <summary>
    /// Local stand-in for the entity table an authoritative server would own: combat id -> entity.
    /// Ids are allocated here so nothing trusts a scene reference handed over by a client.
    /// </summary>
    public static class CombatRegistry
    {
        internal static ICombatAuthority SceneAuthority;
        public static bool TryScene(out ICombatAuthority authority)
        {
            authority = SceneAuthority;
            return authority != null && (!(authority is UnityEngine.Object owner) || owner);
        }

#if UNITY_EDITOR
        public static void SetPreview(ICombatAuthority authority) => SceneAuthority = authority;
        public static void ReleasePreview(ICombatAuthority authority)
        {
            if (ReferenceEquals(authority, SceneAuthority)) SceneAuthority = null;
        }
#endif

        private static readonly Dictionary<int, ICombatEntity> _entities = new Dictionary<int, ICombatEntity>();
        private static readonly List<ICombatEntity> _ordered = new List<ICombatEntity>();
        private static readonly List<int> _retired = new List<int>();
        private static int _cleanedFrame = -1;
        private static readonly Dictionary<int, int> _lastSequence = new Dictionary<int, int>();
        private static int _nextId = 1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic() => ResetForRun();

        /// <summary>
        /// R7: drops everything this process-wide table learned during a run: entities, per-entity command sequences, the
        /// id counter and the per-run hostility switch (friendly fire). The run director calls it when its scene is
        /// destroyed (and on domain/play-mode start), so a second run or scene can never inherit a stale entity, a stale
        /// replay sequence or a friendly-fire setting. This stays a static table until the U3 server needs one per
        /// match; the reset points are what keep it from leaking across runs today.
        /// </summary>
        public static void ResetForRun()
        {
            _entities.Clear();
            _ordered.Clear();
            _retired.Clear();
            _cleanedFrame = -1;
            _lastSequence.Clear();
            CombatSenders.Reset();
            _nextId = 1;
            CombatTeams.FriendlyFire = false;
        }

        public static int AllocateId() => _nextId++;

        /// <summary>
        /// Next command sequence for a combat ENTITY. The sequence belongs to the entity, never to the
        /// component that happened to fire: one entity can attack with a sword and with a crossbow, and two
        /// private counters would make the second weapon's first attack look like a replay of the first.
        /// A future server validates the same per-entity sequence, so components must not invent their own.
        /// </summary>
        public static int NextSequence(int combatId)
        {
            _lastSequence.TryGetValue(combatId, out int last);
            int next = last + 1;
            _lastSequence[combatId] = next;
            return next;
        }

        public static void Register(int id, ICombatEntity entity)
        {
            if (Missing(entity)) return;
            if (_entities.TryGetValue(id, out var previous) && !ReferenceEquals(previous, entity))
                Unregister(id, previous);
            _entities[id] = entity;
            if (!_ordered.Contains(entity)) _ordered.Add(entity);
        }

        public static void Unregister(int id, ICombatEntity entity)
        {
            if (!_entities.TryGetValue(id, out var current) || !ReferenceEquals(current, entity)) return;
            _entities.Remove(id);
            CombatSenders.Unbind(id);
            _ordered.Remove(current);
        }

        // Interface equality does not detect destroyed Unity objects. Inactive
        // rigs may never receive OnDestroy. Sweep the registry once per frame,
        // keeping live entries in their original deterministic order.
        internal static bool Missing(ICombatEntity entity) =>
            entity == null || (entity is UnityEngine.Object owner && !owner);

        private static void RetireDestroyed()
        {
            if (Application.isPlaying && _cleanedFrame == Time.frameCount) return;
            _cleanedFrame = Time.frameCount;
            foreach (var pair in _entities)
                if (Missing(pair.Value)) _retired.Add(pair.Key);
            foreach (int id in _retired) Unregister(id, _entities[id]);
            _retired.Clear();
        }

        public static bool TryGet(int id, out ICombatEntity entity)
        {
            if (!_entities.TryGetValue(id, out entity)) return false;
            if (!Missing(entity)) return true;
            Unregister(id, entity);
            entity = null;
            return false;
        }

        public static IReadOnlyList<ICombatEntity> All
        {
            get { RetireDestroyed(); return _ordered; }
        }

        /// <summary>
        /// R7: the nearest living PLAYER (any controller) that <paramref name="seeker"/> is hostile to, within
        /// <paramref name="maxDistance"/> of <paramref name="position"/>. Players that extracted, died or are friendly to the seeker
        /// are skipped, and <paramref name="preferred"/> (the seeker's current aggro target) keeps the choice unless a rival is
        /// closer by more than <paramref name="switchFactor"/> (0.8 = the rival must be 20 percent closer). Pass null for no preference.
        /// </summary>
        public static bool TryGetNearestHostilePlayer(ICombatEntity seeker, Vector3 position, float maxDistance,
            int preferredCombatId, float switchFactor, out ICombatEntity nearest)
        {
            RetireDestroyed();
            nearest = null;
            float best = maxDistance * maxDistance;
            float preferredSqr = float.MaxValue;
            ICombatEntity preferred = null;

            for (int i = 0; i < _ordered.Count; i++)
            {
                ICombatEntity candidate = _ordered[i];
                if (candidate == null || candidate.IsDead) continue;
                if (!EntityKinds.IsPlayer(candidate.Kind)) continue;
                if (!CombatTeams.AreHostile(seeker, candidate)) continue;
                float sqr = (candidate.CombatCenter - position).sqrMagnitude;
                if (sqr > maxDistance * maxDistance) continue;
                if (candidate.CombatId == preferredCombatId)
                {
                    preferred = candidate;
                    preferredSqr = sqr;
                }
                if (sqr <= best)
                {
                    best = sqr;
                    nearest = candidate;
                }
            }

            if (preferred != null && nearest != null && !ReferenceEquals(preferred, nearest)
                && best >= preferredSqr * switchFactor * switchFactor)
            {
                nearest = preferred;
            }

            return nearest != null;
        }
    }

    // Scene fixtures share the same sender validation as their command handlers.
    internal sealed class TrainingRoster : ITrainingRoster
    {
        public IReadOnlyList<ICombatEntity> All => CombatRegistry.All;
        public int SenderCount => CombatSenders.BoundCount;
        public void SetFriendlyFire(bool value) => CombatTeams.FriendlyFire = value;
        public void Reset() => CombatRegistry.ResetForRun();
        public bool Bind(int player, int id, out string reason) =>
            CombatSenders.Bind(CombatSenderId.ForPlayer(player), id, out reason);
        public CombatSenderId SenderOf(int id) =>
            CombatSenders.TryGetOwner(id, out var owner) ? owner : CombatSenderId.TrustedHost;
        public int AllocateId() => CombatRegistry.AllocateId();
        public void Register(int id, ICombatEntity actor) => CombatRegistry.Register(id, actor);
        public void Unregister(int id, ICombatEntity actor) => CombatRegistry.Unregister(id, actor);
        public int NextSequence(int id) => CombatRegistry.NextSequence(id);
        public bool TryScene(out ICombatAuthority authority) => CombatRegistry.TryScene(out authority);
        public bool TryGet(int id, out ICombatEntity actor) => CombatRegistry.TryGet(id, out actor);
        public bool TryGetNearestHostilePlayer(ICombatEntity seeker, Vector3 position, float distance,
            int preferred, float switchFactor, out ICombatEntity actor) =>
            CombatRegistry.TryGetNearestHostilePlayer(seeker, position, distance, preferred, switchFactor, out actor);
    }
}
#endif
