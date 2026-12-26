using DakaDaka.CryptDemo;
using Emberdelve.Interaction;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Level.Tests
{
    public sealed class CryptFloorTests
    {
        [Test]
        public void RaidPavingIsLevelWithinEachCourse()
        {
            var catalog = Resources.Load<DungeonModuleCatalog>("Emberdelve/DungeonModuleCatalog");
            Assert.That(catalog.Modules, Is.Not.Empty);
            foreach (var module in catalog.Modules)
            {
                var mesh = module.transform.Find("Architecture").GetComponent<MeshFilter>().sharedMesh;
                var vertices = mesh.vertices;
                var floor = mesh.GetTriangles(1);
                int slabs = 0;
                // MiniFloor emits A,C,B and A,D,C. Ignore chips, ramps and non-rectangular trim.
                for (int i = 0; i + 5 < floor.Length; i += 3)
                {
                    Vector3 a = vertices[floor[i]], c = vertices[floor[i + 1]], b = vertices[floor[i + 2]];
                    if (c.x - a.x < .2f || c.z - a.z < .35f || b.x != c.x || b.z != a.z) continue;
                    Vector3 d = vertices[floor[i + 4]];
                    if (vertices[floor[i + 3]] != a || vertices[floor[i + 5]] != c || d.x != a.x || d.z != c.z) continue;
                    if (Mathf.Abs(a.y - c.y) > .061f || Mathf.Abs(b.y - d.y) > .061f ||
                        Mathf.Abs(a.y + c.y - b.y - d.y) > .00001f) continue;
                    if (a.y != b.y || a.y != c.y || a.y != d.y)
                        Assert.Fail($"{module.name} tilted paving at {a}, {b}, {c}, {d}");
                    slabs++;
                }
                Assert.Greater(slabs, 0, module.name);
            }
        }

        [Test]
        public void RaidModulesCarryDistinctTexturedMasonryAndPropAtlases()
        {
            var catalog = Resources.Load<DungeonModuleCatalog>("Emberdelve/DungeonModuleCatalog");
            Assert.That(catalog.Modules, Is.Not.Empty);
            foreach (var module in catalog.Modules)
            {
                var slots = module.transform.Find("Architecture").GetComponent<Renderer>().sharedMaterials;
                Assert.That(slots.Length, Is.EqualTo(5), module.name);
                var bases = new System.Collections.Generic.HashSet<Texture>();
                for (int i = 0; i < 3; i++)
                {
                    var stone = slots[i];
                    foreach (var map in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" })
                        Assert.IsTrue(stone.GetTexture(map), $"{module.name} {stone.name} {map}");
                    Assert.IsTrue(bases.Add(stone.GetTexture("_BaseMap")), $"{module.name} duplicate stone {i}");
                    foreach (var effect in new[] { "_NoiseAmount", "_NormalAmount", "_RoughnessAmount", "_AOAmount" })
                        Assert.IsTrue(stone.HasProperty(effect), $"{stone.name} {effect}");
                }
                foreach (var map in new[] { "_Standard", "_CraftGrain", "_CutStone", "_Furnishings",
                                            "_Bone", "_Relics", "_Inscriptions", "_Candlework" })
                    Assert.IsTrue(slots[3].GetTexture(map), $"{module.name} props {map}");
            }
        }

        [Test]
        public void SecretAlwaysLeavesEveryLinkUsableAndRosterReplays()
        {
            var catalog = Resources.Load<DungeonModuleCatalog>("Emberdelve/DungeonModuleCatalog");
            var specs = MiniMapRaidPlan.Specs(catalog.Modules);
            for (int seed = 1; seed <= 128; seed++)
            {
                Assert.IsTrue(MiniMapPlanner.TryCreate(seed,specs,MiniMapRaidPlan.Rules,out var plan,out var why),seed+" "+why);
                Assert.That(plan.passage,Is.GreaterThanOrEqualTo(0));
                Assert.That(plan.sockets[plan.passage].cellB,Is.GreaterThanOrEqualTo(0));
                Assert.IsTrue(MiniMapPlanner.TryCreate(seed,specs,MiniMapRaidPlan.Rules,out var other,out _));
                Assert.AreEqual(plan.passage,other.passage);
                CollectionAssert.AreEqual(plan.sockets,other.sockets);
                foreach (var edge in plan.links)
                {
                    bool through = false;
                    for (int j=0;j<plan.sockets.Count;j++)
                    {
                        var s = plan.sockets[j];
                        if (j != plan.passage && s.cellA == edge.x && s.cellB == edge.y &&
                            (s.fill == SocketFill.Open || s.fill == SocketFill.Door)) through = true;
                    }
                    Assert.IsTrue(through,seed+" missing alternative for "+edge);
                }
                var rooms = System.Array.ConvertAll(plan.cellModule, i=>catalog.Modules[i].GetComponent<MiniMapModuleData>());
                var roles = new CryptEncounters(plan,rooms);
                var replica = new CryptEncounters(other,rooms);
                int axes = 0;
                for (int i=0;i<rooms.Length;i++)
                {
                    int ordinal = 0;
                    foreach (var post in rooms[i].posts)
                    {
                        if (post.boss) continue;
                        var k = roles.Post(i,++ordinal);
                        Assert.AreEqual(replica.Post(i,ordinal),k);
                        if (k == CryptEncounters.Kind.Axeman) axes++;
                        if (i == roles.Refuge || i == plan.startCell) Assert.AreEqual(CryptEncounters.Kind.None,k);
                    }
                }
                Assert.AreEqual(2,axes,"seed "+seed);
            }
        }

        [Test]
        public void SealOnlyTouchesTheGroundInsideThePlate()
        {
            Assert.IsTrue(CryptEmberSeal.Touches(Vector3.zero));
            Assert.IsFalse(CryptEmberSeal.Touches(Vector3.forward*.6f));
            Assert.IsFalse(CryptEmberSeal.Touches(Vector3.right*1.1f));
            Assert.IsFalse(CryptEmberSeal.Touches(Vector3.up*.4f));
            Assert.IsFalse(CryptEmberSeal.Touches(Vector3.down*3));
        }

        [Test]
        public void FireIsOwnedByItsLampAndBounceDoesNotOfferInteraction()
        {
            var go = new GameObject("Room");
            try
            {
                var room = go.AddComponent<MiniMapModuleData>();
                room.moduleId = "Vault";
                var lights = new GameObject("Lights").transform;
                lights.SetParent(go.transform);
                var light = new GameObject("Test fire").AddComponent<Light>();
                light.transform.SetParent(lights);
                light.type = LightType.Point;
                var fires = new GameObject("Fire").transform;
                fires.SetParent(go.transform);
                var flame = new GameObject("Emitter").transform;
                flame.SetParent(fires);
                flame.localPosition = Vector3.up*.25f;
                CryptRaidLighting.PrepareRoom(room);
                Assert.AreEqual(light.transform,flame.parent);
                Assert.AreEqual(Vector3.up*.25f,flame.position);
                WorldLightInteractable.Install(go.transform);
                Assert.AreEqual(1,go.GetComponentsInChildren<WorldLightInteractable>().Length);
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
