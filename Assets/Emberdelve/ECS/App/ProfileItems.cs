using System;
using System.Collections.Generic;
using Emberdelve.Data;
using Emberdelve.Items;
using UnityEngine;

namespace Emberdelve.Flow
{
    /// <summary>One trusted issuer per open profile. No inventory or player state is shared between classes.</summary>
    internal sealed class ProfileItems : IProfileItems
    {
        private readonly ItemCatalog _catalog;
        private readonly ItemIdentityIssuer _issuer = ItemIdentityIssuer.CreateLocalTrusted();

        private ProfileItems(ItemCatalog catalog) => _catalog = catalog;

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            OfflineProfileSession.ReadMode = () => Core.PlayerView.SceneMode;
            OfflineProfile.CreateItems = catalog => catalog is ItemCatalog assets && assets ? new ProfileItems(assets) : null;
        }

        public bool TryDescribe(ItemSnapshot snapshot, out IItemDescription description)
        {
            bool restored = _catalog.TryRestore(snapshot, out var item, out _);
            description = restored ? item : null;
            return restored;
        }

        public bool TryMintCommon(IItemCard definition, out ItemSnapshot snapshot, out string reason)
        {
            snapshot = null;
            if (!_catalog.TryMintCommon(_issuer, (ItemData)definition, out var item, out reason)) return false;
            snapshot = item.ToSnapshot();
            return true;
        }

        public bool TryValidate(ContainerSnapshot container, string kind, out IReadOnlyList<Guid> uids, out string reason)
        {
            uids = null;
            if (!ContainerSnapshotValidator.TryValidate(container, _catalog, null, kind, out var validated, out reason))
                return false;
            uids = validated.Uids;
            return true;
        }
    }
}
