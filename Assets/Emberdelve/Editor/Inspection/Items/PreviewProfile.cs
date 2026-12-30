#if UNITY_EDITOR
using System;
using System.Linq;
using Emberdelve.Core;
using Emberdelve.Player;
using UnityEngine;
using LaunchMode = Emberdelve.Components.LaunchMode;
using static Emberdelve.Items.OfflineProfileSession;

namespace Emberdelve.Items
{
    /// <summary>Adapter for the editor fixtures that still exercise a physical inventory on a rig.</summary>
    internal static class PreviewProfile
    {
        private static string _appliedRaidId;
        internal static bool Applied => HasRaid && _appliedRaidId == Current.ActiveRaid;

        public static bool Depart(out string reason) =>
            BeginSession(false, RunContext.SelectedRoyaleMode.HasValue, out reason);

        public static void ApplyPrepared(PlayerRig rig)
        {
            if (PlayerView.SceneMode != LaunchMode.Offline || !HasRaid || Applied || Departing == null || rig == null || !rig.IsLocallyControlled || rig.Class?.classId != Current.ClassId) return;
            string reason = "Prepared ammunition is missing";
            if (DepartingAmmo == null || rig.Loadout == null || DepartingAmmo.stored == null || DepartingAmmo.stored.Length != 0
                || !DepartingAmmo.TryValidate(Departing.bag.entries.Concat(Departing.equipment.entries).Select(e => e.item),
                    rig.Inventory.Catalog, rig.Class, out reason)
                || !LoadoutTransfer.TryRestore(Departing, (Inventory)rig.Inventory, (Equipment)rig.Equipment, null, out reason)
                || !rig.Loadout.RestorePreparedAmmo(DepartingAmmo, Departing, out reason))
            {
                ReportPreviewFailure("Could not restore prepared kit: " + reason);
                rig.SetInputEnabled(false);
                throw new InvalidOperationException(LastError);
            }
            _appliedRaidId = Current.ActiveRaid;
            rig.InitializeVitals();
            Debug.Log("[Emberdelve][Profile] prepared kit restored class=" + Current.ClassId);
        }
        public static bool Complete(bool extracted, Level.ITrainingMember rig, out string reason)
        {
            if (!extracted || rig == null) return Abandon(out reason);
            reason = null;
            if (PlayerView.SceneMode != LaunchMode.Offline || !HasRaid) return true;
            if (PendingSettlement) return RetrySettlement(out reason);
            var kit = LoadoutTransfer.Capture((Inventory)rig.Inventory, (Equipment)rig.Equipment);
            return Settle(Current.ActiveRaid, kit, rig.CapturePreparedAmmo(kit), out reason);
        }
    }
}
#endif
