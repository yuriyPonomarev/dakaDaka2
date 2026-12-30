using LaunchMode = Emberdelve.Components.LaunchMode;
using System.Linq;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Tests.Visual
{
    public sealed class WornCloakPresentationTests
    {
        private const string DataPath = "Assets/Emberdelve/Data/";

        [TestCase("Warrior", "AshenCloak", "EmberthreadMantle")]
        [TestCase("Warrior", "EmberthreadMantle", "AshenCloak")]
        [TestCase("Archer", "AshenCloak", "EmberthreadMantle")]
        [TestCase("Archer", "EmberthreadMantle", "AshenCloak")]
        public void EquippedCloaksUseTheAuthoredBodySpaceAndLeaveNoPartsAfterRemoval(
            string className, string firstItem, string secondItem)
        {
            var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>(DataPath + "Class_" + className + ".asset");
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>(DataPath + "EmberdelveGameConfig.asset");
            var first = AssetDatabase.LoadAssetAtPath<ItemData>(DataPath + "Item_" + firstItem + ".asset");
            var second = AssetDatabase.LoadAssetAtPath<ItemData>(DataPath + "Item_" + secondItem + ".asset");
            Assert.That(data?.characterVisual, Is.Not.Null);
            Assert.That(first, Is.Not.Null);
            Assert.That(second, Is.Not.Null);
            Assert.That(config?.itemCatalog, Is.Not.Null);

            var actor = new GameObject(className + " cloak test");
            var previousRole = PlayerView.SceneMode;
            try
            {
                PlayerView.PreviewMode = LaunchMode.Offline;
                actor.transform.SetPositionAndRotation(new Vector3(3.2f, 0.1f, -4.7f), Quaternion.Euler(0f, 53f, 0f));
                var bag = actor.AddComponent<Inventory>();
                bag.SetCatalog(config.itemCatalog);
                bag.ConfigureGrid(10, 4);
                var rig = actor.AddComponent<PlayerRig>();
                rig.ApplyClass(data, config);
                var gear = rig.FixtureEquipment();
                gear.Initialize(rig);
                var model = actor.transform.Find("ClassAvatar");
                Assert.That(model, Is.Not.Null);
                var view = model.GetComponent<EquippedArmorView>();
                Assert.That(view, Is.Not.Null);
                var source = model.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .First(renderer => renderer.sharedMesh != null);
                Assert.That(source.name, Is.EqualTo("HumanBody"));
                Assert.That(source.gameObject.activeSelf, Is.False, "fixture uses the actual hidden source body");

                var firstCloth = Equip(first);
                var firstSkin = firstCloth.Renderer;
                var secondCloth = Equip(second);
                var secondSkin = secondCloth.Renderer;
                Assert.That(firstSkin == null && firstCloth == null, Is.True, "swap removes the two previous cloth objects");

                Assert.That(gear.TryUnequip(EquipmentSlot.Back, out string why), Is.True, why);
                Assert.That(gear.Equipped(EquipmentSlot.Back), Is.Null);
                Assert.That(view.Refresh(), Is.True);
                Assert.That(secondSkin == null && secondCloth == null, Is.True, "unequip removes the renderer and solver");
                Assert.That(model.GetComponentsInChildren<WornClothSimulation>(true), Is.Empty);
                Assert.That(source.gameObject.activeSelf, Is.False);

                var reboundCloth = Equip(first);
                var reboundSkin = reboundCloth.Renderer;
                view.Bind(null);
                Assert.That(reboundSkin == null && reboundCloth == null, Is.True, "unbind clears the slot presentation");

                WornClothSimulation Equip(ItemData item)
                {
                    if (!bag.Slots.Any(slot => slot.Item == item))
                        Assert.That(bag.TryAdd(item, 1, out string addReason), Is.True, addReason);
                    Assert.That(gear.TryEquipItem(item, out string equipReason), Is.True, equipReason);
                    Assert.That(gear.Equipped(EquipmentSlot.Back), Is.SameAs(item));
                    Assert.That(view.Refresh(), Is.True);
                    var simulations = model.GetComponentsInChildren<WornClothSimulation>(true);
                    Assert.That(simulations.Length, Is.EqualTo(1));
                    var cloth = simulations[0];
                    var skin = cloth.Renderer;
                    Assert.That(cloth.isActiveAndEnabled && skin.gameObject.activeInHierarchy && skin.enabled, Is.True, item.itemId + " renderer and simulation are active");
                    Assert.That(source.gameObject.activeSelf, Is.False, "equipping the cloak leaves the original body hidden");
                    Assert.That(skin.transform.parent, Is.SameAs(source.transform.parent));
                    Assert.That(skin.gameObject.layer, Is.EqualTo(source.gameObject.layer));
                    Assert.That(ItemVisualCatalog.Load().TryGet(item.itemId, out var visual), Is.True);
                    Assert.That(skin.sharedMesh, Is.SameAs(visual.cloth.mesh));
                    Assert.That(skin.sharedMaterials, Is.EqualTo(visual.cloth.materials));
                    Assert.That(skin.rootBone, Is.SameAs(cloth.transform));
                    Assert.That(skin.bones.Length, Is.EqualTo(visual.cloth.rest.Length + 1));
                    for (int i = 0; i < 16; i++)
                        Assert.That(skin.transform.localToWorldMatrix[i], Is.EqualTo(source.transform.localToWorldMatrix[i]).Within(0.00001f), "world matrix element " + i);
                    return cloth;
                }
            }
            finally
            {
                Object.DestroyImmediate(actor);
                PlayerView.PreviewMode = previousRole;
            }
        }
    }
}
