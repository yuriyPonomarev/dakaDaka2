using System;
using System.Collections.Generic;
using System.Linq;

namespace Emberdelve.Items
{
    /// <summary>Owned weapon magazines follow item UID; loose ammunition follows its weapon definition.
    /// Missing records mean zero. This sidecar never supplies starting ammunition.</summary>
    [Serializable]
    public sealed class OfflineAmmunition
    {
        public const int StoredCapacity = 999999;
        [Serializable] public sealed class LoadedEntry
        {
            public string uid;
            public string weaponId;
            public int magazine;
            public LoadedEntry Clone() => new LoadedEntry { uid = uid, weaponId = weaponId, magazine = magazine };
        }
        [Serializable] public sealed class ReserveEntry
        {
            public string weaponId;
            public int quantity;
            public ReserveEntry Clone() => new ReserveEntry { weaponId = weaponId, quantity = quantity };
        }
        public LoadedEntry[] loaded = Array.Empty<LoadedEntry>();
        public ReserveEntry[] carried = Array.Empty<ReserveEntry>();
        public ReserveEntry[] stored = Array.Empty<ReserveEntry>();

        public OfflineAmmunition Clone() => new OfflineAmmunition {
            loaded = loaded?.Select(e => e?.Clone()).ToArray(),
            carried = carried?.Select(e => e?.Clone()).ToArray(),
            stored = stored?.Select(e => e?.Clone()).ToArray()
        };
        public int LoadedCount(string uid) => loaded?.FirstOrDefault(e => e != null && e.uid == uid)?.magazine ?? 0;
        public int CarriedCount(string weaponId) => carried?.FirstOrDefault(e => e != null && e.weaponId == weaponId)?.quantity ?? 0;
        public int StoredCount(string weaponId) => stored?.FirstOrDefault(e => e != null && e.weaponId == weaponId)?.quantity ?? 0;
        public void SetLoaded(string uid, string weaponId, int count)
        {
            if (string.IsNullOrEmpty(uid) || string.IsNullOrEmpty(weaponId) || count < 0)
                throw new ArgumentException("A loaded record needs a UID, weapon and nonnegative count");
            loaded = (loaded ?? Array.Empty<LoadedEntry>()).Where(e => e.uid != uid)
                .Concat(count == 0 ? Array.Empty<LoadedEntry>() : new[] { new LoadedEntry { uid = uid, weaponId = weaponId, magazine = count } }).ToArray();
        }
        public void SetReserve(string weaponId, int count, bool stored)
        {
            if (string.IsNullOrEmpty(weaponId) || count < 0) throw new ArgumentException("A reserve needs a weapon and nonnegative count");
            var records = ((stored ? this.stored : carried) ?? Array.Empty<ReserveEntry>()).Where(e => e.weaponId != weaponId)
                .Concat(count == 0 ? Array.Empty<ReserveEntry>() : new[] { new ReserveEntry { weaponId = weaponId, quantity = count } }).ToArray();
            if (stored) this.stored = records; else carried = records;
        }
        public bool ValidateRecords(out string reason)
        {
            reason = "Invalid or duplicate ammunition record";
            if (loaded == null || carried == null || stored == null) return false;
            var uids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in loaded)
                if (entry == null || string.IsNullOrEmpty(entry.uid) || string.IsNullOrEmpty(entry.weaponId) ||
                    entry.magazine < 0 || !uids.Add(entry.uid)) return false;
            foreach (var records in new[] { carried, stored })
            {
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var entry in records)
                    if (entry == null || string.IsNullOrEmpty(entry.weaponId) || entry.quantity < 0 || !keys.Add(entry.weaponId)) return false;
            }
            reason = null; return true;
        }
    }
}
