using DakaDaka.CryptDemo;
using Emberdelve.Interaction;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Level.Tests
{
    public sealed class CryptFloorTests
    {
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
                                            "_Relics", "_Candlework" })
                    Assert.IsTrue(slots[3].GetTexture(map), $"{module.name} props {map}");
            }
        }
    }
}
