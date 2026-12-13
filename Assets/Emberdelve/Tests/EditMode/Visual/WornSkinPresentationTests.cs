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
    public sealed class WornSkinPresentationTests
    {
        private const string DataPath = "Assets/Emberdelve/Data/";

        [TestCase("Warrior", "GauntletPlates", false)]
        [TestCase("Archer", "GlovesLeather", false)]
        [TestCase("Warrior", "GauntletPlates", true)]
        [TestCase("Archer", "GlovesLeather", true)]
        public void GlovesFollowBothHandsWithoutRevealingTheHiddenBody(string className, string original, bool replicated)
        {
            var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>(DataPath + "Class_" + className + ".asset");
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>(DataPath + "EmberdelveGameConfig.asset");
            var gloves = AssetDatabase.LoadAssetAtPath<ItemData>(DataPath + "Item_GraspwrapGloves.asset");
            var actor = new GameObject(className + " glove test");
            var previousRole = NetRole.Current;
            try
            {
                NetRole.Set(NetRoleKind.Offline);
                var bag = actor.AddComponent<Inventory>();
                bag.SetCatalog(config.itemCatalog);
                bag.ConfigureGrid(10, 4);
                var rig = actor.AddComponent<PlayerRig>();
                rig.ApplyClass(data, config);
                var gear = rig.Equipment;
                gear.Initialize(rig);
                var avatar = actor.GetComponent<PlayerAvatar>();
                var model = actor.transform.Find("ClassAvatar");
                var view = model.GetComponent<EquippedArmorView>();
                var source = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == "HumanBody");
                var body = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == "Body");
                var originalMesh = body.sharedMesh;
                var originalIndices = originalMesh.triangles;
                var stock = model.GetComponentsInChildren<Renderer>(true).Single(r => r.name == original);
                Assert.That(source.gameObject.activeSelf, Is.False);
                Assert.That(stock.gameObject.activeInHierarchy, Is.True);

                if (replicated)
                    avatar.PresentArmor("", "mail_hauberk", "padded_leggings", gloves.itemId, "", "");
                else
                {
                    Assert.That(bag.TryAdd(gloves, 1, out string addReason), Is.True, addReason);
                    Assert.That(gear.TryEquipItem(gloves, out string why), Is.True, why);
                    Assert.That(view.Refresh(), Is.True);
                }
                actor.transform.SetPositionAndRotation(new Vector3(3f, .4f, -7f), Quaternion.Euler(0, 57, 0));
                var skin = CheckSkin(gloves.itemId);
                var firstFit = body.sharedMesh;
                if (className == "Archer")
                {
                    Assert.That(firstFit, Is.Not.SameAs(originalMesh));
                    Assert.That(firstFit.triangles.Length, Is.EqualTo(originalIndices.Length - 2 * 96 * 3));
                    var bodyBones = body.bones;
                    var bodyBind = firstFit.bindposes;
                    var positions = firstFit.vertices;
                    foreach (string suffix in new[] { ".L", ".R" })
                    {
                        Vector3 wrist = bodyBind[System.Array.FindIndex(bodyBones, b => b.name == "wrist" + suffix)]
                            .inverse.MultiplyPoint3x4(Vector3.zero);
                        float nearest = firstFit.triangles.Min(i => Vector3.Distance(wrist, positions[i]));
                        Assert.That(nearest, Is.InRange(.108f, .113f), "Retain the covered sleeve ring " + suffix);
                    }
                }
                else Assert.That(firstFit, Is.SameAs(originalMesh));
                Assert.That(source.gameObject.activeSelf, Is.False);
                Assert.That(stock.gameObject.activeSelf, Is.False);
                foreach (string bone in new[] { "wrist.R", "wrist.L", "finger3-3.R", "finger3-3.L" })
                    Assert.That(skin.bones, Does.Contain(source.bones.Single(b => b != null && b.name == bone)));

                // Warrior has no forearm surface in the last 105 mm before the wrist.
                // Require a continuous cuff beyond that cut on both sides, in bind space.
                var mesh = skin.sharedMesh;
                var vertices = mesh.vertices;
                var bind = mesh.bindposes;
                var bones = skin.bones;
                foreach (string suffix in new[] { ".L", ".R" })
                {
                    Vector3 Joint(string name) => bind[System.Array.FindIndex(bones, b => b.name == name + suffix)]
                        .inverse.MultiplyPoint3x4(Vector3.zero);
                    Vector3 wrist = Joint("wrist");
                    Vector3 axis = (Joint("lowerarm01") - wrist).normalized;
                    Vector3 u = Vector3.Cross(axis, Vector3.right).normalized;
                    for (int angle = 0; angle < 360; angle += 30)
                    {
                        Vector3 radial = Quaternion.AngleAxis(angle, axis) * u;
                        bool covered = vertices.Any(p =>
                        {
                            Vector3 delta = p - wrist;
                            float depth = Vector3.Dot(delta, axis);
                            return depth > .11f && depth < .14f && delta.sqrMagnitude < .15f * .15f &&
                                Vector3.Dot(delta, radial) > .041f;
                        });
                        Assert.That(covered, Is.True, $"Missing cuff on {suffix} at {angle} degrees");
                    }
                }

                if (replicated)
                {
                    var chest = CheckSkin("mail_hauberk");
                    var legs = CheckSkin("padded_leggings");
                    avatar.PresentArmor("", "mail_hauberk", "padded_leggings", "", "", "");
                    Assert.That(CheckSkin("mail_hauberk"), Is.SameAs(chest));
                    Assert.That(CheckSkin("padded_leggings"), Is.SameAs(legs));
                    avatar.PresentArmor("", "", "", "", "", "");
                }
                else
                {
                    Assert.That(gear.TryUnequip(EquipmentSlot.Hands, out string why), Is.True, why);
                    Assert.That(view.Refresh(), Is.True);
                }
                Assert.That(skin == null, Is.True);
                Assert.That(source.gameObject.activeSelf, Is.False);
                Assert.That(stock.gameObject.activeInHierarchy, Is.True);
                Assert.That(model.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("Worn_")), Is.False);

                Assert.That(body.sharedMesh, Is.SameAs(originalMesh));
                Assert.That(originalMesh.triangles, Is.EqualTo(originalIndices));
                if (className == "Archer")
                {
                    Assert.That(firstFit == null, Is.True, "Removing the gloves releases the first fitted mesh");
                    if (replicated) avatar.PresentArmor("", "", "", gloves.itemId, "", "");
                    else
                    {
                        Assert.That(gear.TryEquipItem(gloves, out string why), Is.True, why);
                        Assert.That(view.Refresh(), Is.True);
                    }
                    var secondFit = body.sharedMesh;
                    Assert.That(secondFit, Is.Not.SameAs(originalMesh));
                    Assert.That(secondFit, Is.Not.SameAs(firstFit));
                    Object.DestroyImmediate(view);
                    Assert.That(secondFit == null, Is.True, "Destroying the view releases the equipped mesh");
                    Assert.That(body.sharedMesh, Is.SameAs(originalMesh));
                    Assert.That(originalMesh.triangles, Is.EqualTo(originalIndices));
                }

                SkinnedMeshRenderer CheckSkin(string id)
                {
                    var shown = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == "Worn_" + id + "_Skin");
                    Assert.That(shown.gameObject.activeInHierarchy && shown.enabled && !shown.forceRenderingOff, Is.True, id);
                    Assert.That(shown.gameObject.layer, Is.EqualTo(source.gameObject.layer));
                    Assert.That(shown.rootBone, Is.SameAs(source.rootBone));
                    Assert.That(ItemVisualCatalog.Load().TryGet(id, out var item), Is.True);
                    Assert.That(shown.sharedMesh, Is.SameAs(item.skin.mesh));
                    Assert.That(shown.sharedMaterials, Is.EqualTo(item.skin.materials));
                    for (int i = 0; i < 16; i++)
                        Assert.That(shown.transform.localToWorldMatrix[i], Is.EqualTo(source.transform.localToWorldMatrix[i]).Within(.00001f), id);
                    return shown;
                }
            }
            finally
            {
                Object.DestroyImmediate(actor);
                NetRole.Set(previousRole);
            }
        }
    }
}
