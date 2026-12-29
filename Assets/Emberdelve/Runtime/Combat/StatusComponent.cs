#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using UnityEngine;
using Emberdelve.Core;
using Emberdelve.Data;

namespace Emberdelve.Combat
{
    /// <summary>
    /// Anything that can carry a temporary status. The combat authority is the only thing that calls
    /// <see cref="ApplyStatus"/>, so a skill never writes state onto its own target the way a hack
    /// would: it asks the authority, and the authority decides whether that target may have it.
    /// </summary>
    public interface IStatusTarget
    {
        void ApplyStatus(StatusSpec spec, int sourceCombatId);
        void ClearStatuses();
        bool HasStatus(StatusKind kind);
    }

    /// <summary>
    /// Temporary multipliers for one entity. Permanent passive modifiers live in CharacterStatStack;
    /// this is only for state that expires.
    /// </summary>
    public sealed class StatusComponent : MonoBehaviour, IStatusTarget, IMovementStatus
    {
        private struct Entry
        {
            public StatusKind Kind;
            public float Remaining;
            public float Magnitude;
            // Damage over time: damage per second, who caused it, time since the last tick and the damage not yet dealt.
            public float PerSecond;
            public int Source;
            public float TickTimer;
            public float Owed;
        }

        private readonly List<Entry> _entries = new List<Entry>(4);
        private bool _ticking;
        private int _nextTickIndex = -1;

        /// <summary>Changes when an apply, clear, or expiry changes a captured multiplier.</summary>
        public int Version { get; private set; }

        public static StatusComponent Ensure(GameObject target)
        {
            if (target == null) return null;
            StatusComponent existing = target.GetComponent<StatusComponent>();
            return existing != null ? existing : target.AddComponent<StatusComponent>();
        }

        public int ActiveCount => _entries.Count;
        public bool HasStatus(StatusKind kind) => Find(kind) >= 0;

        /// <summary>Multiplier applied to whatever locomotion this entity does.</summary>
        public float SpeedMultiplier
        {
            get
            {
                float multiplier = 1f;
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (_entries[i].Kind == StatusKind.Slow) multiplier = Mathf.Min(multiplier, _entries[i].Magnitude);
                }
                return Mathf.Clamp(multiplier, 0f, 4f);
            }
        }

        /// <summary>Multiplier applied to damage this entity deals. Strongest buff wins.</summary>
        public float OutgoingDamageMultiplier
        {
            get
            {
                float multiplier = 1f;
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (_entries[i].Kind == StatusKind.Empowered) multiplier = Mathf.Max(multiplier, _entries[i].Magnitude);
                }
                return Mathf.Clamp(multiplier, 0f, 8f);
            }
        }

        /// <summary>
        /// Seconds the status is still carried: the longest remaining entry of that kind. For Slow this is NOT the time the
        /// current (strongest) magnitude lasts - a weaker, longer slow can outlast it (B1) - see <see cref="SpeedMultiplier"/>.
        /// </summary>
        public float RemainingOf(StatusKind kind)
        {
            float remaining = 0f;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Kind == kind && _entries[i].Remaining > remaining) remaining = _entries[i].Remaining;
            }
            return remaining;
        }

        /// <summary>Upper bound of simultaneous slow entries (distinct, non-dominated slows); the shortest one goes first.</summary>
        private const int MaxSlowEntries = 8;

        public void ApplyStatus(StatusSpec spec, int sourceCombatId)
        {
            if (spec.IsNone) return;

            if (StatusKinds.IsDamageOverTime(spec.Kind))
            {
                // A new application replaces a running one of the kind when it carries at least as much damage as is left (it is
                // refreshed, never stacked), so repeated hits keep a bleed going without multiplying it.
                int dot = Find(spec.Kind);
                var fresh = new Entry { Kind = spec.Kind, Remaining = spec.Duration, Magnitude = spec.Magnitude,
                    PerSecond = spec.Magnitude / spec.Duration, Source = sourceCombatId };
                if (dot < 0) _entries.Add(fresh);
                else if (spec.Magnitude >= _entries[dot].PerSecond * _entries[dot].Remaining + _entries[dot].Owed)
                {
                    fresh.TickTimer = _entries[dot].TickTimer;
                    _entries[dot] = fresh;
                }
            }
            else if (spec.Kind == StatusKind.Slow)
            {
                // B1: a slow keeps its OWN magnitude and duration. The effective slow is the strongest one active at any
                // moment (SpeedMultiplier), every entry expires individually, so a weaker slow outlasting a stronger one still
                // applies afterwards and a stronger slow is never stretched to a longer slow's time. "Refresh, not stack":
                // an entry that is no stronger AND no longer than another is redundant and dropped, so the same slow applied
                // again just refreshes (max duration) and a strictly weaker, shorter one disappears behind the stronger.
                _entries.Add(new Entry { Kind = StatusKind.Slow, Remaining = spec.Duration, Magnitude = spec.Magnitude });
                PruneDominatedSlows();
            }
            else
            {
                int index = Find(spec.Kind);
                if (index >= 0)
                {
                    // Refreshing the same status extends it and takes the stronger magnitude, so two
                    // casts of the same skill cannot stack into an unbounded multiplier.
                    Entry entry = _entries[index];
                    entry.Remaining = Mathf.Max(entry.Remaining, spec.Duration);
                    entry.Magnitude = Mathf.Max(entry.Magnitude, spec.Magnitude);
                    _entries[index] = entry;
                }
                else
                {
                    _entries.Add(new Entry
                    {
                        Kind = spec.Kind,
                        Remaining = spec.Duration,
                        Magnitude = spec.Magnitude
                    });
                }
            }

            Version++;
            GameEvents.RaiseStatusChanged(SelfCombatId(), spec.Kind, spec.Duration);
        }

        /// <summary>Drops every slow entry that another slow beats or equals in both strength and remaining time (the newest of two equal ones goes).</summary>
        private void PruneDominatedSlows()
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (_entries[i].Kind != StatusKind.Slow) continue;
                for (int j = 0; j < _entries.Count; j++)
                {
                    if (j == i || _entries[j].Kind != StatusKind.Slow) continue;
                    bool beats = _entries[j].Magnitude <= _entries[i].Magnitude && _entries[j].Remaining >= _entries[i].Remaining;
                    bool equal = _entries[j].Magnitude == _entries[i].Magnitude && _entries[j].Remaining == _entries[i].Remaining;
                    // equal entries: keep the lower index (older one), drop the higher
                    if (beats && (!equal || j < i))
                    {
                        RemoveEntryAt(i);
                        break;
                    }
                }
            }

            int slows = 0;
            for (int i = 0; i < _entries.Count; i++) if (_entries[i].Kind == StatusKind.Slow) slows++;
            while (slows > MaxSlowEntries)
            {
                int shortest = -1;
                for (int i = 0; i < _entries.Count; i++)
                {
                    if (_entries[i].Kind != StatusKind.Slow) continue;
                    if (shortest < 0 || _entries[i].Remaining < _entries[shortest].Remaining) shortest = i;
                }
                RemoveEntryAt(shortest);
                slows--;
            }
        }

        private void RemoveEntryAt(int index)
        {
            _entries.RemoveAt(index);
            // Removal can shift the entries the current tick has yet to visit.
            if (index <= _nextTickIndex) _nextTickIndex--;
        }

        public void ClearStatuses()
        {
            if (_entries.Count == 0) return;
            _entries.Clear();
            _nextTickIndex = -1;
            Version++;
            GameEvents.RaiseStatusChanged(SelfCombatId(), StatusKind.None, 0f);
        }

        private int SelfCombatId()
        {
            ICombatEntity self = GetComponent<ICombatEntity>();
            return self != null ? self.CombatId : -1;
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>Advances every entry by <paramref name="deltaTime"/> and expires the finished ones individually (internal so a gate can step time exactly).</summary>
        internal void Tick(float deltaTime)
        {
            if (_ticking) return;

            _ticking = true;
            _nextTickIndex = _entries.Count - 1;
            try
            {
                while (_nextTickIndex >= 0) AdvanceEntry(_nextTickIndex--, deltaTime);
            }
            finally
            {
                _nextTickIndex = -1;
                _ticking = false;
            }
        }

        private void AdvanceEntry(int index, float deltaTime)
        {
            Entry entry = _entries[index];
            float damage = 0f;
            if (StatusKinds.IsDamageOverTime(entry.Kind))
            {
                float step = Mathf.Min(Mathf.Max(0f, deltaTime), Mathf.Max(0f, entry.Remaining));
                entry.Owed += entry.PerSecond * step;
                entry.TickTimer += step;
                // Flush any positive remainder with the final tick, avoiding a separate sub-epsilon hit.
                bool ending = entry.Remaining - step <= DotEndEpsilon;
                if (ending)
                {
                    entry.Owed += entry.PerSecond * Mathf.Max(0f, entry.Remaining - step);
                    entry.Remaining = step;
                }
                if (entry.TickTimer >= DotTickSeconds - DotEndEpsilon || ending)
                {
                    damage = entry.Owed;
                    entry.Owed = 0f;
                    entry.TickTimer = 0f;
                }
            }

            entry.Remaining -= deltaTime;
            if (damage >= 0.01f)
            {
                // Commit this step before damage callbacks can refresh or clear the status.
                _entries[index] = entry;
                DealDamageOverTime(entry.Kind, damage, entry.Source);
                index = Find(entry.Kind); // Damage can clear the statuses or shift their indices.
                if (index < 0) return;
                entry = _entries[index];
            }

            if (entry.Remaining <= 0f)
            {
                RemoveEntryAt(index);
                Version++;
                // A longer, weaker slow may keep the same kind active after this entry expires.
                GameEvents.RaiseStatusChanged(SelfCombatId(), entry.Kind, RemainingOf(entry.Kind));
            }
            else
            {
                _entries[index] = entry;
            }
        }

        /// <summary>Damage over time is dealt in ticks of this length (the reference period is not decoded; ours).</summary>
        public const float DotTickSeconds = 1f;
        private const float DotEndEpsilon = 1e-3f;

        /// <summary>Damage dealt by this component's damage-over-time ticks (observability for tests and gates).</summary>
        public float DamageOverTimeDealt { get; private set; }

        /// <summary>Damage-over-time ticks this component has dealt (observability: a tick is not a hit).</summary>
        public int DamageOverTimeTicks { get; private set; }

        /// <summary>
        /// One tick of a bleed or burn on the owner: a bleed is physical and the owner's armor mitigates it, a burn is fire and it does
        /// not. No hit location applies. Only the authority ever puts a status here, so this runs on the authority.
        /// </summary>
        private void DealDamageOverTime(StatusKind kind, float amount, int sourceCombatId)
        {
            if (!(amount > 0f)) return;
            IDamageable owner = GetComponent<IDamageable>();
            if (owner == null || owner.IsDead) return;
            ICombatEntity self = owner as ICombatEntity;
            Vector3 at = self != null ? self.CombatCenter : transform.position;
            Vector3 from = CombatRegistry.TryGet(sourceCombatId, out ICombatEntity source) && source != null ? source.CombatCenter : at;
            EntityKind sourceKind = source != null ? source.Kind : EntityKind.Neutral;
            DamageType type = kind == StatusKind.Burn ? DamageType.Fire : DamageType.Physical;
            // Armor reduces a bleed tick by its curve but, unlike a hit, never lifts it to the 1-damage floor: a 0.67 tick
            // against heavy armor stays 0.67, so armor can only ever lower damage over time.
            if (DamageResolver.IsArmorMitigated(type) && owner is IArmorRatingProvider armored)
                amount = (float)(amount * DamageResolver.PhysicalDamageMultiplier(DamageResolver.SanitizeArmorRating(armored.GetArmorRating()), 0f));
            if (!(amount > 0f)) return;
            var info = new DamageInfo(amount, at, Vector3.down, from, sourceCombatId, sourceKind, type, false, false, 0f);
            DamageOverTimeDealt += info.Amount;
            DamageOverTimeTicks++;
            owner.ApplyDamage(info);
        }

        private int Find(StatusKind kind)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Kind == kind) return i;
            }
            return -1;
        }
    }
}
#endif
