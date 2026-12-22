using System.Linq;
using Emberdelve.Data;
using Emberdelve.EditorTools;
using Emberdelve.Items;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Tests.Visual
{
    public sealed class HandheldTorchTests
    {
        [TestCase("Warrior", 0)]
        [TestCase("Warrior", 1)]
        [TestCase("Archer", 0)]
        [TestCase("Archer", 1)]
        public void BodyKeepsTorchInFistAndFireOnHeadAcrossStrikeAndRecoil(string hero, int step)
        {
            var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>(EmberdelveTorchContent.DataRoot + "Class_" + hero + ".asset");
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>(EmberdelveTorchContent.WeaponPath);
            var pattern = weapon.swingPatterns[weapon.comboSteps[step].patternIndex];
            var frame = new Emberdelve.Combat.SwingFrame(Vector3.up * data.standEyeHeight, Quaternion.identity);
            var root = new GameObject("Torch pose");
            try
            {
                var model = Object.Instantiate(data.characterVisual, root.transform);
                var animator = model.GetComponentInChildren<Animator>();
                animator.Rebind();
                var body = root.AddComponent<RemoteWeaponPresentation>();
                body.BindBody(root.transform, model);
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Transform wrist = animator.GetBoneTransform(HumanBodyBones.RightHand);
                var timing = weapon.ComboTiming(step, pattern);
                Vector3 grip = default;
                float high = float.MinValue, low = float.MaxValue;
                Vector3 first = default, last = default;
                Quaternion previous = default;
                void Sample(float time, float recoil = -1f)
                {
                    restore.Invoke(body, null);
                    animator.Update(1f / 60f);
                    body.Present(weapon.weaponId, "", time < 0f ? "" : pattern.patternId, false,
                        time >= 0f && recoil < 0f, time, timing, frame, recoil >= 0f, .5f, recoil);
                    body.PoseNow(1f / 60f);
                    var torch = root.GetComponentInChildren<HandheldTorchVisual>();
                    torch.AlignFlame();
                    Transform shaft = torch.transform;
                    var contact = wrist.InverseTransformPoint(shaft.position);
                    if (grip == default)
                    {
                        grip = contact;
                        Assert.That(Vector3.Distance(wrist.position, shaft.position), Is.GreaterThan(.03f));
                    }
                    Assert.That(Vector3.Distance(wrist.TransformPoint(grip), shaft.position), Is.LessThan(.003f));
                    Assert.That(shaft.localScale, Is.EqualTo(Vector3.one));
                    Vector3 head = shaft.TransformPoint(Vector3.up * .55f);
                    Assert.That(Vector3.Distance(head, torch.flame.position), Is.LessThan(.001f));
                    Assert.That(Vector3.Angle(torch.flame.up, Vector3.up), Is.LessThan(.1f));
                    Assert.That(Vector3.Distance(head + Vector3.up * .12f, torch.source.transform.position), Is.LessThan(.001f));
                    if (time >= 0f && recoil < 0f && previous != default)
                        Assert.That(Quaternion.Angle(previous, shaft.rotation), Is.LessThan(15f), $"Frame turn at {time}");
                    previous = shaft.rotation;
                    if (time >= timing.Windup && time <= timing.ActiveEnd && recoil < 0f)
                    {
                        if (high == float.MinValue) first = head;
                        last = head;
                        high = Mathf.Max(high, head.y);
                        low = Mathf.Min(low, head.y);
                    }
                }
                Sample(-1f);
                for (int i = 0; i <= Mathf.CeilToInt(timing.Total * 60); i++) Sample(i / 60f);
                if (step == 0)
                {
                    Assert.That(high - low, Is.GreaterThan(.9f), "Opening cut must sweep down through the hit window");
                    Assert.That(last.x - first.x, Is.GreaterThan(.2f));
                }
                else Assert.That(first.x - last.x, Is.GreaterThan(.8f), "Second cut must cross back to the left");
                Assert.That(low, Is.LessThan(frame.Eye.y - .15f), "Strike must finish below the eyes");
                for (int i = 0; i <= 20; i++) Sample(timing.Windup + timing.Active * .5f, i / 20f);
                Sample(-1f);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void LegacyCameraFillMigrationLeavesItemAndWorldLightsAlone()
        {
            var migrate = typeof(PlayerRig).GetMethod("DisableLegacyCameraFill",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(migrate);
            System.Action<Transform> disable = camera => migrate.Invoke(null, new object[] { camera });
            var root = new GameObject("TemporaryCamera");
            try
            {
                var legacy = new GameObject("Player_Torch");
                legacy.transform.SetParent(root.transform, false);
                var fill = legacy.AddComponent<Light>();
                var other = new GameObject("OtherLight");
                other.transform.SetParent(root.transform, false);
                var otherLight = other.AddComponent<Light>();
                var item = new GameObject("EquippedTorch");
                item.transform.SetParent(root.transform, false);
                var nested = new GameObject("Player_Torch");
                nested.transform.SetParent(item.transform, false);
                var heldLight = nested.AddComponent<Light>();
                var visual = item.AddComponent<HandheldTorchVisual>();
                visual.source = heldLight;
                disable(null);
                disable(root.transform);
                Assert.IsTrue(fill.enabled, "A non-camera pivot is not migrated");
                root.AddComponent<Camera>();
                disable(root.transform);
                disable(root.transform);
                Assert.IsFalse(fill.enabled, "Legacy direct camera fill stays off");
                Assert.IsTrue(otherLight.enabled, "Other camera lights are untouched");
                Assert.IsTrue(heldLight.enabled, "Nested item light is untouched even with the legacy name");
                Object.DestroyImmediate(legacy);
                disable(root.transform);
                Assert.IsTrue(heldLight.enabled, "Missing legacy light is harmless");
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void TorchIsCatalogGearWithUniqueIdentityAndNoDefense()
        {
            var item=AssetDatabase.LoadAssetAtPath<ItemData>(EmberdelveTorchContent.ItemPath);
            Assert.IsNotNull(item);
            Assert.AreEqual(EquipmentSlot.Weapon,item.equipSlot);
            Assert.AreEqual(1,item.maxStack);
            Assert.AreEqual(HandUse.OneHanded,item.grantedWeapon.Hands);
            Assert.IsFalse(item.grantedWeapon.CanBlock);
            Assert.IsFalse(item.grantedWeapon.CanParry);
            Assert.IsFalse(item.grantedWeapon.IsShield);
            var catalog=AssetDatabase.LoadAssetAtPath<ItemCatalog>(EmberdelveTorchContent.DataRoot+"EmberdelveItemCatalog.asset");
            var issuer=ItemIdentityIssuer.CreateLocalTrusted();
            Assert.IsTrue(catalog.TryMintCommon(issuer,item,out var first,out var reason),reason);
            Assert.IsTrue(catalog.TryMintCommon(issuer,item,out var second,out reason),reason);
            Assert.AreNotEqual(first.Uid,second.Uid);
            foreach(string name in new[]{"Warrior","Archer"})
            {
                var data=AssetDatabase.LoadAssetAtPath<CharacterClassData>(EmberdelveTorchContent.DataRoot+"Class_"+name+".asset");
                Assert.AreEqual(1,data.startingItems.Count(x=>x==item),name+" starts with one torch");
            }
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(EmberdelveTorchContent.PrefabPath);
            var visual=prefab.GetComponent<HandheldTorchVisual>();
            Assert.IsNotNull(visual.source);
            Assert.IsNotNull(visual.flame);
            Assert.AreEqual(LightShadows.Soft,visual.source.shadows);
            Assert.AreEqual(0,prefab.GetComponentsInChildren<Collider>(true).Length);
        }
    }
}
