using LaunchMode = Emberdelve.Components.LaunchMode;
using System.Collections.Generic;
using System.Linq;
using Emberdelve.Core;
using Emberdelve.Interaction;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.Level.Tests
{
    public sealed class CryptVesselTests
    {
        [Test]
        public void RaidPropsHaveUniqueIdsAndBreakOnlyTheirOwnTriangles()
        {
            var catalog = Resources.Load<DungeonModuleCatalog>("Emberdelve/DungeonModuleCatalog");
            var ids = new HashSet<ulong>();
            int wood = 0, clay = 0;
            var role = PlayerView.SceneMode;
            try
            {
                PlayerView.PreviewMode = LaunchMode.Offline;
                foreach (var module in catalog.Modules)
                {
                    var room = Object.Instantiate(module.gameObject);
                    try
                    {
                        var props = room.GetComponentsInChildren<BreakableBarrel>();
                        if (props.Length == 0) continue;
                        var filter = room.GetComponentInChildren<CryptPropBatch>().GetComponent<MeshFilter>();
                        var original = filter.sharedMesh;
                        var indices = original.triangles;
                        int old = indices.Length;
                        foreach (var item in props)
                        {
                            Assert.True(ids.Add(item.StableId), item.name);
                            var collider = item.GetComponent<Collider>();
                            Assert.True(collider.enabled);
                            if (item.IsPottery) clay++; else wood++;
                            Assert.True(item.ApplyWeaponDamage(8f, Vector3.forward));
                            Assert.AreEqual(item.IsPottery, item.IsBroken, item.name);
                            if (!item.IsPottery) Assert.True(item.ApplyWeaponDamage(16f));
                            Assert.True(item.IsBroken);
                            Assert.False(collider.enabled);
                            Assert.False(item.ApplyWeaponDamage(20f));
                            int remaining = filter.sharedMesh.triangles.Count(i => i != 0);
                            Assert.Less(remaining, old);
                            old = remaining;
                        }
                        Assert.AreEqual(0, old, module.name);
                        CollectionAssert.AreEqual(indices, original.triangles);
                        Assert.AreNotSame(original, filter.sharedMesh);
                    }
                    finally { Object.DestroyImmediate(room); }
                }
                Assert.Greater(wood, 5);
                Assert.Greater(clay, 20);
            }
            finally { PlayerView.PreviewMode = role; }
        }

        [Test]
        public void ClientBreaksOnlyFromSnapshotAndKeepsNeighbourAndSecondRoomIntact()
        {
            var catalog = Resources.Load<DungeonModuleCatalog>("Emberdelve/DungeonModuleCatalog");
            var source = catalog.Modules.First(m => m.GetComponentsInChildren<BreakableBarrel>().Length > 1);
            var first = Object.Instantiate(source.gameObject);
            var second = Object.Instantiate(source.gameObject);
            var role = PlayerView.SceneMode;
            try
            {
                first.name = "module (0,0)";
                second.name = "module (0,1)";
                var a = first.GetComponentsInChildren<BreakableBarrel>();
                var b = second.GetComponentsInChildren<BreakableBarrel>();
                Assert.AreNotEqual(a[0].StableId, b[0].StableId);
                PlayerView.PreviewMode = LaunchMode.Client;
                Assert.False(a[0].ApplyWeaponDamage(999));
                var original = second.GetComponentInChildren<CryptPropBatch>().GetComponent<MeshFilter>().sharedMesh;
                a[0].ApplyReplicatedBroken(false);
                a[0].ApplyReplicatedBroken();
                Assert.True(a[0].IsBroken);
                Assert.False(a[1].IsBroken);
                Assert.True(a[1].GetComponent<Collider>().enabled);
                Assert.False(b[0].IsBroken);
                Assert.AreNotSame(original, first.GetComponentInChildren<CryptPropBatch>().GetComponent<MeshFilter>().sharedMesh);
                Assert.AreEqual(0, first.GetComponentsInChildren<PropDebris>().Length);
            }
            finally
            {
                PlayerView.PreviewMode = role;
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
            }
        }
    }
}
