using System;
using System.Collections.Generic;
using Emberdelve.Data;

namespace Emberdelve.Items
{
    /// <summary>
    /// Searching a loot container (owner decision 30 Nov): its items are found one at a time, in the container's own entry order,
    /// each after a short search that grows with its rarity. The server owns the clock: an item that is not found yet cannot be
    /// taken. Verification runs set <see cref="EnvironmentVariable"/>=off so older gates that empty a container at once keep
    /// working; the search itself is covered by its own tests.
    /// </summary>
    public static class LootSearchRules
    {
        public const string EnvironmentVariable = "EMBER_LOOT_SEARCH";

        private static bool? _enabled;

        /// <summary>True unless the process was started with <see cref="EnvironmentVariable"/>=off.</summary>
        public static bool Enabled
        {
            get
            {
                if (!_enabled.HasValue)
                {
                    string value = Environment.GetEnvironmentVariable(EnvironmentVariable);
                    _enabled = !string.Equals(value, "off", StringComparison.OrdinalIgnoreCase);
                }
                return _enabled.Value;
            }
        }

        /// <summary>Seconds of searching one item takes, by its rarity (an unknown rarity counts as common).</summary>
        public static float SecondsFor(int rarity)
        {
            switch ((AffixRarity)rarity)
            {
                case AffixRarity.Poor: return 0.35f;
                case AffixRarity.Common: return 0.45f;
                case AffixRarity.Uncommon: return 0.6f;
                case AffixRarity.Rare: return 0.8f;
                case AffixRarity.Epic: return 1.05f;
                case AffixRarity.Legendary: return 1.35f;
                case AffixRarity.Unique: return 1.5f;
                default: return 0.45f;
            }
        }
    }

    /// <summary>
    /// Per viewer and container search progress on the authority. A search starts when the viewer opens the container; from
    /// then on the not yet found entries are found in ascending entry id order, each <see cref="LootSearchRules.SecondsFor"/>
    /// after the previous one. Found entries stay found; entries the viewer put in themselves are found at once. When
    /// everything is found the search clock waits, so an item added later is searched from the moment it arrives.
    /// </summary>
    public sealed class LootSearchTracker
    {
        private sealed class Search
        {
            public double Cursor;
            public readonly HashSet<ulong> Found = new HashSet<ulong>();
        }

        private readonly Dictionary<(int viewer, ulong container), Search> _searches = new Dictionary<(int, ulong), Search>();
        private readonly List<CorpseItemView> _order = new List<CorpseItemView>();
        private readonly bool _enabled;

        public LootSearchTracker() : this(LootSearchRules.Enabled) { }
        public LootSearchTracker(bool enabled) { _enabled = enabled; }

        public bool IsEnabled => _enabled;
        public bool HasStarted(int viewer, ulong container) => _searches.ContainsKey((viewer, container));

        /// <summary>Starts the viewer's search of the container (no effect when it already runs).</summary>
        public void Begin(int viewer, ulong container, double now)
        {
            if (!_searches.ContainsKey((viewer, container))) _searches[(viewer, container)] = new Search { Cursor = now };
        }

        /// <summary>An entry the viewer put in themselves needs no search.</summary>
        public void MarkFound(int viewer, ulong container, ulong entryId, double now)
        {
            Begin(viewer, container, now);
            _searches[(viewer, container)].Found.Add(entryId);
        }

        public void Forget(ulong container)
        {
            var stale = new List<(int, ulong)>();
            foreach (var key in _searches.Keys) if (key.container == container) stale.Add(key);
            for (int i = 0; i < stale.Count; i++) _searches.Remove(stale[i]);
        }

        public void Clear() => _searches.Clear();

        /// <summary>True when the viewer may take the entry now (always when searching is off).</summary>
        public bool IsFound(int viewer, ulong container, IReadOnlyList<CorpseItemView> items, ulong entryId, double now)
        {
            if (!_enabled) return true;
            if (!_searches.TryGetValue((viewer, container), out Search search)) return false;
            Advance(search, items, now);
            return search.Found.Contains(entryId);
        }

        /// <summary>
        /// Seconds until each item (same order as <paramref name="items"/>) is found by this viewer: 0 when found. A viewer who
        /// has not opened the container gets the schedule a search starting now would have.
        /// </summary>
        public float[] Schedule(int viewer, ulong container, IReadOnlyList<CorpseItemView> items, double now)
        {
            int count = items != null ? items.Count : 0;
            var result = new float[count];
            if (!_enabled || count == 0) return result;

            Search search;
            if (!_searches.TryGetValue((viewer, container), out search)) search = new Search { Cursor = now };
            else Advance(search, items, now);

            SortByEntry(items);
            double at = search.Cursor;
            var due = new Dictionary<ulong, float>();
            for (int i = 0; i < _order.Count; i++)
            {
                CorpseItemView item = _order[i];
                if (search.Found.Contains(item.EntryId)) continue;
                at += LootSearchRules.SecondsFor(item.Rarity);
                due[item.EntryId] = (float)Math.Max(0.0, at - now);
            }
            for (int i = 0; i < count; i++)
                result[i] = due.TryGetValue(items[i].EntryId, out float seconds) ? seconds : 0f;
            return result;
        }

        private void Advance(Search search, IReadOnlyList<CorpseItemView> items, double now)
        {
            SortByEntry(items);
            bool waiting = false;
            for (int i = 0; i < _order.Count; i++)
            {
                CorpseItemView item = _order[i];
                if (search.Found.Contains(item.EntryId)) continue;
                double foundAt = search.Cursor + LootSearchRules.SecondsFor(item.Rarity);
                if (foundAt > now) { waiting = true; break; }
                search.Found.Add(item.EntryId);
                search.Cursor = foundAt;
            }
            // Nothing left to search: the clock waits here, so a later item is searched from when it arrives.
            if (!waiting && search.Cursor < now) search.Cursor = now;
        }

        private void SortByEntry(IReadOnlyList<CorpseItemView> items)
        {
            _order.Clear();
            if (items == null) return;
            for (int i = 0; i < items.Count; i++) _order.Add(items[i]);
            _order.Sort((a, b) => a.EntryId.CompareTo(b.EntryId));
        }
    }
}
