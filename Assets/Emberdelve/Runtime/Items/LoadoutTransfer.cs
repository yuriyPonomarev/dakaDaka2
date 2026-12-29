#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using Emberdelve.Data;
using Emberdelve.Core;
using static Emberdelve.Items.LoadoutSnapshot;

namespace Emberdelve.Items
{
    /// <summary>Applies validated snapshots to a pair of inventory components in one transaction.</summary>
    public static class LoadoutTransfer
    {
        /// <summary>Captures and seals the current bag and equipment. Read-only.</summary>
        public static LoadoutSnapshot Capture(Inventory bag, Equipment equipment)
        {
            LoadoutSnapshot snapshot = new LoadoutSnapshot
            {
                bag = bag != null ? bag.ToContainerSnapshot() : null,
                equipment = equipment != null ? equipment.ToContainerSnapshot() : null,
                weaponSet = equipment != null ? equipment.ActiveWeaponSet : 0
            };

            if (bag != null)
            {
                BeltIdentity[] identities = bag.Hotbar.CaptureIdentities();
                for (int i = 0; i < BeltSlotCount; i++) snapshot.belt[i] = identities[i].ToSnapshotText();
            }

            return snapshot.Seal();
        }

        internal static bool TryParseBeltText(string text, ItemCatalog catalog, out BeltIdentity identity, out string reason)
        {
            identity = default;
            if (!TryReadBeltKey(text, out string itemId, out Guid uid, out reason)) return false;
            ItemData definition = null;
            if (itemId != null && catalog != null &&
                (!catalog.TryResolveItem(itemId, out definition, out string why) || definition == null))
            {
                reason = $"names the item '{itemId}', which the catalog does not have ({why})";
                return false;
            }
            identity = new BeltIdentity(definition, uid);
            return true;
        }

        /// <summary>
        /// Restores bag and equipment as one unit, all or nothing, and as one step for observers: both containers are
        /// validated first, both are applied with no event raised, and only then is anyone notified, so no observer
        /// ever sees a uid both worn and carried. <paramref name="others"/> is the profile's uid ledger; it may still
        /// hold the OLD 'bag' and 'equipment' holdings (a uid that moved between them is not a conflict), is checked
        /// as if those two owners were already released, and is updated atomically with the restore. Null = no ledger.
        /// </summary>
        public static bool TryRestore(LoadoutSnapshot snapshot, Inventory bag, Equipment equipment, ItemUidRegistry others,
            out string reason)
        {
            if (snapshot == null)
            {
                reason = "no loadout snapshot";
                return false;
            }

            if (bag == null || equipment == null)
            {
                reason = "a loadout restore needs both a bag and an equipment component";
                return false;
            }

            if (!ReferenceEquals(equipment.BagPartner(), bag))
            {
                reason = "this equipment does not belong to this bag";
                return false;
            }

            if (!ContainerSchema.IsCurrent(snapshot.schemaVersion, "loadout snapshot", out reason)) return false;

            if (snapshot.bag == null || snapshot.equipment == null)
            {
                reason = "loadout snapshot is missing its bag or equipment section";
                return false;
            }

            if (string.IsNullOrEmpty(snapshot.checksum))
            {
                reason = "loadout snapshot has no checksum";
                return false;
            }

            if (!TryCheckWeaponSetAndBelt(snapshot.weaponSet, snapshot.belt, out reason)) return false;

            if (!ContainerSnapshot.IsChecksumShape(snapshot.checksum))
            {
                reason = "loadout checksum is malformed (expected 'sha256:' and 64 lowercase hex digits)";
                return false;
            }

            if (!snapshot.ChecksumMatches())
            {
                reason = "loadout checksum does not match its content: the snapshot was changed after it was written";
                return false;
            }

            // Validate BOTH halves before anything is committed. The partner checks are skipped on purpose: both
            // containers are being replaced, so the uids they hold today are about to be released.
            ItemUidRegistry view = others != null ? others.WithoutOwners(Inventory.SnapshotContainerId, Equipment.SnapshotContainerId) : null;

            if (!bag.TryPrepareRestore(snapshot.bag, view, false, out ValidatedContainer validatedBag, out string bagReason))
            {
                reason = "bag section refused: " + bagReason;
                return false;
            }

            if (!equipment.TryPrepareRestore(snapshot.equipment, view, false, out ValidatedContainer validatedGear, out string gearReason))
            {
                reason = "equipment section refused: " + gearReason;
                return false;
            }

            // D3c: the weapon set in hand must have a weapon to hold once the equipment is restored, and every belt key must read.
            if (!equipment.WouldHoldWeapon(validatedGear, snapshot.weaponSet))
            {
                reason = $"weapon set {snapshot.weaponSet + 1} would hold no weapon after this restore";
                return false;
            }

            BeltIdentity[] belt = new BeltIdentity[BeltSlotCount];
            for (int i = 0; i < BeltSlotCount; i++)
            {
                if (!TryParseBeltText(snapshot.belt[i], bag.Catalog, out belt[i], out string beltReason))
                {
                    reason = $"loadout belt key {i + 1}: {beltReason}";
                    return false;
                }
            }

            HashSet<Guid> bagUids = new HashSet<Guid>(validatedBag.Uids);
            for (int i = 0; i < validatedGear.Uids.Count; i++)
            {
                if (bagUids.Contains(validatedGear.Uids[i]))
                {
                    reason = $"uid {validatedGear.Uids[i]:N} is in both the bag and the equipment sections: one uid is one item";
                    return false;
                }
            }

            if (!bag.CanCommitRevision(out reason)) return false;

            // Both validated and disjoint. The ledger moves both owners in one atomic step (it was checked above, so
            // this cannot refuse; if it ever did, nothing has been applied yet).
            if (others != null)
            {
                Dictionary<string, IReadOnlyCollection<Guid>> holdings = new Dictionary<string, IReadOnlyCollection<Guid>>
                {
                    { Inventory.SnapshotContainerId, validatedBag.Uids },
                    { Equipment.SnapshotContainerId, validatedGear.Uids }
                };
                if (!others.TryReplaceOwners(holdings, out reason)) return false;
            }

            // Bag first (silent), then the equipment: its slots are replaced before any hand or pool change it causes
            // can run a subscriber, so by then both containers are final. Then notify once.
            using (GameEventTransaction.Defer())
            {
                bag.ApplyRestore(validatedBag);
                bag.Hotbar.RebindFromIdentities(belt, allowEmpty: true); // Full loadout snapshots preserve even an explicitly empty belt.
                List<ItemData> removed = equipment.ApplyRestore(validatedGear);
                equipment.ApplyRestoredWeaponSet(snapshot.weaponSet);
                bag.CommitRevision();
                equipment.NotifyRestore(removed, validatedGear); // raises InventoryChanged once, then the equipment events
            }
            reason = null;
            return true;
        }

        /// <summary>Parse then restore, for a store that holds the loadout as JSON text.</summary>
        public static bool TryRestoreJson(string json, Inventory bag, Equipment equipment, ItemUidRegistry others, out string reason)
        {
            if (!TryFromJson(json, out LoadoutSnapshot snapshot, out reason)) return false;
            return TryRestore(snapshot, bag, equipment, others, out reason);
        }
    }
}
#endif
