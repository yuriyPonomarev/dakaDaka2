using LaunchMode = Emberdelve.Components.LaunchMode;
using System;
using System.IO;
using Emberdelve.Core;
using Emberdelve.Data;
using UnityEngine;

namespace Emberdelve.Items
{
    /// <summary>Opt-in only through offline preparation. CLI network and test raids never touch player saves.</summary>
    public static class OfflineProfileSession
    {
        public static OfflineProfile Current { get; private set; }
        public static string LastError { get; private set; }
        internal static Func<LaunchMode> ReadMode { private get; set; }
        private static ProfileRaid _raid;
        public static bool HasRaid => _raid != null;
        internal static bool PendingSettlement => _raid?.Pending == true;
        internal static LoadoutSnapshot Departing => _raid?.Kit;
        internal static OfflineAmmunition DepartingAmmo => _raid?.Ammunition;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Current?.Dispose();
            Current = null;
            LastError = null;
            _raid = null;
        }

        public static bool Select(IProfileCatalog catalog, IProfileClass character, out string reason)
        {
            if (ReadMode?.Invoke() != LaunchMode.Offline) { reason = "Persistent preparation is available offline"; return false; }
            if (PendingSettlement && !RetrySettlement(out reason)) return false;
            if (HasRaid)
            {
                // Returning to preparation before extraction is abandonment.
                if (!Abandon(out reason)) return false;
            }
            if (Current != null && Current.ClassId == character.classId) { reason = null; return true; }
            if (!ItemIdentityRules.IsStableItemId(character.classId, out reason)) return false;
            string root = Path.Combine(Application.persistentDataPath, "OfflineProfiles");
#if UNITY_EDITOR || DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE
            // An isolated disk directory for lifecycle acceptance; never affects a normal player's save.
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "--ember-profile-dir") root = Path.GetFullPath(args[i + 1]);
#endif
            if (!OfflineProfile.TryOpen(Path.Combine(root, character.classId + ".json"), catalog, character, out var profile, out reason))
            { LastError = reason; return false; }
            Current?.Dispose(); Current = profile; LastError = null; return true;
        }

#if UNITY_EDITOR
        internal static void ReportPreviewFailure(string message) => LastError = message;
#endif

        public static bool DepartEcs(bool royale, out string reason) => BeginSession(true, royale, out reason);

        internal static bool BeginSession(bool ecs, bool royale, out string reason)
        {
            if (Current == null || ReadMode?.Invoke() != LaunchMode.Offline) { reason = "Open offline preparation first"; return false; }
            if (PendingSettlement && !RetrySettlement(out reason)) return false;
            if (HasRaid) { reason = "A raid is already in progress"; return false; }

            string id;
            LoadoutSnapshot kit;
            OfflineAmmunition ammo;
            bool began = ecs
                ? Current.BeginEcsRaid(royale, out id, out kit, out ammo, out reason)
                : royale
                    ? Current.BeginRoyaleRaid(out id, out kit, out ammo, out reason)
                    : Current.BeginRaid(out id, out kit, out ammo, out reason);
            if (!began) return false;
            _raid = new ProfileRaid(id, kit, ammo, Current.FinishRaid);
            LastError = null;
            return true;
        }

        internal static bool Abandon(out string reason)
        {
            reason = null;
            if (!HasRaid || ReadMode?.Invoke() != LaunchMode.Offline) return true;
            return Settle(_raid.Id, null, new OfflineAmmunition(), out reason);
        }

        internal static bool Settle(string raidId, LoadoutSnapshot kit, OfflineAmmunition ammo, out string reason)
        {
            if (!HasRaid || !_raid.QueueResult(raidId, kit, ammo)) { reason = "Wrong raid"; return false; }
            return RetrySettlement(out reason);
        }

        public static bool CancelDeparture(out string reason)
        {
            _raid?.QueueCancellation();
            return RetrySettlement(out reason);
        }

        public static bool RetrySettlement(out string reason)
        {
            reason = null;
            if (!PendingSettlement) return true;
            if (!_raid.TrySave(out reason)) { LastError = reason; return false; }
            _raid = null;
            LastError = null;
            Debug.Log("[Emberdelve][Profile] raid settled and saved class=" + Current.ClassId);
            return true;
        }
    }
}
