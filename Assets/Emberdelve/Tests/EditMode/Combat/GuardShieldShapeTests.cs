using Emberdelve.Player;
using Emberdelve.Data;
using UnityEditor;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Combat.Tests
{
    public sealed class GuardShieldShapeTests
    {
        [TestCase("ArmingSword")]
        [TestCase("AshenShortSword")]
        [TestCase("EmberRapier")]
        [TestCase("TwoHandedSword")]
        [TestCase("HollowBow")]
        [TestCase("EmberCrossbow")]
        public void GuardFollowsHeldModelThroughPitchAndRelease(string id)
        {
            var root = new GameObject("Guard probe");
            try
            {
                var weapon = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_" + id + ".asset");
                var shield = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_EmberbulwarkShield.asset");
                var model = Object.Instantiate(Resources.Load<GameObject>("Emberdelve/PlayerVisuals/Warrior"), root.transform);
                var animator = model.GetComponentInChildren<Animator>();
                animator.Rebind();
                var view = root.AddComponent<RemoteWeaponPresentation>();
                view.BindBody(root.transform, model);
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                void Step(float pitch, bool raised, string off = "")
                {
                    restore.Invoke(view, null);
                    animator.Update(1f / 60);
                    view.Present(weapon.weaponId, off, "", raised, false, 0, default,
                        new SwingFrame(Vector3.up * 1.66f, 0f, pitch), bot: true);
                    view.PoseNow(1f / 60);
                }
                for (int n = 0; n < 90; n++)
                {
                    Step(Mathf.Sin(n * .08f) * 70f, true);
                    if (n < 12) continue;
                    Assert.IsTrue(view.TryGuardModel(weapon, false, out var held, out float length));
                    var main = root.transform.Find("RemoteMainHand");
                    if (weapon.CanBowGuard)
                        Assert.AreSame(main.GetComponentInChildren<BowPresentation>().transform, held);
                    else Assert.AreSame(main, held);
                    if (weapon.IsRanged) continue;
                    var box = GuardBladePose.FromHeldBlade(held.position, held.rotation, held.lossyScale.y, length, weapon.twoHanded);
                    Vector3 tip = main.TransformPoint(Vector3.up * WeaponViewModelSet.Load().Find(weapon.weaponId).length);
                    Assert.Less(Vector3.Distance(tip, box.Center + box.Rotation * Vector3.forward * box.HalfExtents.z), .001f);
                    Vector3 mid = Vector3.Lerp(main.position, tip, .6f);
                    Vector3 ray = main.forward * .25f;
                    Assert.IsTrue(box.TrySweep(mid - ray, mid + ray, .005f, out _));
                    Assert.IsFalse(box.TrySweep(mid - ray + main.right * .10f, mid + ray + main.right * .10f, .005f, out _));
                    Assert.IsFalse(box.TrySweep(main.position - ray, main.position + ray, .005f, out _));
                }
                Step(0, false);
                Assert.IsFalse(view.TryGuardModel(weapon, false, out _, out _));
                if (weapon.twoHanded) return;
                Step(0, true, shield.weaponId);
                Assert.IsFalse(view.TryGuardModel(weapon, false, out _, out _));
                Assert.IsTrue(view.TryGuardModel(shield, true, out var board, out _));
                Assert.AreSame(root.transform.Find("RemoteOffHand"), board);
                Assert.IsTrue(BodyFirstPersonView.EyeInHead(animator, model.transform, 1.68f, out var eyeOffset, out _));
                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                foreach (float pitch in new[] { -84f, 84f, -84f, 45f, 0f })
                {
                    Step(pitch, true, shield.weaponId);
                    var eye = head.position + head.rotation * eyeOffset;
                    var top = Quaternion.Euler(-pitch, 0, 0) * (board.TransformPoint(Vector3.up * .4f) - eye);
                    Assert.Greater(top.z, .05f, $"Shield clipped at {pitch}");
                    Assert.Less(Mathf.Abs(top.y), .7f * top.z, $"Shield rim left view at {pitch}");
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ModelUnderScaledArms_HasTheSameWorldPoseAndSizeAsAuthority()
        {
            var parent = new GameObject("shield scaled arms test");
            var model = new GameObject("shield model");
            try
            {
                parent.transform.localScale = Vector3.one * FirstPersonArmsDriver.ModelScale;
                model.transform.SetParent(parent.transform, false);
                var shield = GuardShieldPose.Resolve(new Vector3(7f,2f,4f), Quaternion.Euler(22f,90f,0f));
                GuardModel.ApplyShield(model.transform,shield);
                Assert.That(Vector3.Distance(model.transform.position,shield.Position),Is.LessThan(.0001f));
                Assert.That(Quaternion.Angle(model.transform.rotation,shield.Rotation),Is.LessThan(.001f));
                Assert.That(Vector3.Distance(model.transform.lossyScale,Vector3.one*shield.Scale),Is.LessThan(.0001f));
                Assert.That(model.transform.localScale.x,Is.EqualTo(FirstPersonArmsDriver.ShieldScale).Within(.0001f));
            }
            finally { Object.DestroyImmediate(model); Object.DestroyImmediate(parent); }
        }

        [TestCase(0f)]
        [TestCase(.025f)]
        public void FaceContact_UsesActualDepthAndProjectileRadius(float radius)
        {
            var shield = new GuardShieldShape(Vector3.zero, Quaternion.identity, 1f);
            Assert.That(shield.TrySweep(Vector3.forward, Vector3.back, radius, out float distance), Is.True);
            Assert.That(distance, Is.EqualTo(1f - GuardShieldShape.Front - radius).Within(.0001f));
        }

        [TestCase(-.14f)]
        [TestCase(.14f)]
        public void EmptyLowerCorner_IsNotAnInvisibleRectangularShield(float x)
        {
            var shield = new GuardShieldShape(Vector3.zero, Quaternion.identity, 1f);
            Assert.That(shield.TrySweep(new Vector3(x, -.35f, 1f), new Vector3(x, -.35f, -1f), .01f, out _), Is.False);
        }

        [Test]
        public void RotationTranslationAndScale_FollowTheVisiblePose()
        {
            Vector3 position = new Vector3(10f, 3f, -4f);
            Quaternion rotation = Quaternion.Euler(37f, 123f, 8f);
            const float scale = .72f;
            var shield = new GuardShieldShape(position, rotation, scale);
            Assert.That(shield.TrySweep(position + rotation * Vector3.forward * scale,
                position + rotation * Vector3.back * scale, .02f * scale, out float distance), Is.True);
            Assert.That(distance, Is.EqualTo((1f - GuardShieldShape.Front - .02f) * scale).Within(.0001f));
        }

        [Test]
        public void RoundedTopCorner_DoesNotUseExpandedBoxCorner()
        {
            var shield = new GuardShieldShape(Vector3.zero, Quaternion.identity, 1f);
            Assert.That(shield.TrySweep(new Vector3(.17f,.42f,1f), new Vector3(.17f,.42f,-1f),.025f,out _), Is.False);
        }

        [Test]
        public void StartingInside_ReturnsImmediateContact_AndShortFlightOutsideMisses()
        {
            var shield = new GuardShieldShape(Vector3.zero, Quaternion.identity, 1f);
            Assert.That(shield.TrySweep(Vector3.zero, Vector3.forward, .01f, out float distance), Is.True);
            Assert.That(distance, Is.Zero);
            Assert.That(shield.TrySweep(Vector3.forward, Vector3.forward * .2f, .01f, out _), Is.False);
        }

        [Test]
        public void InvalidShapeOrRadius_FailsClosed()
        {
            Assert.That(new GuardShieldShape(Vector3.zero,Quaternion.identity,0f)
                .TrySweep(Vector3.forward,Vector3.back,.01f,out _),Is.False);
            Assert.That(new GuardShieldShape(Vector3.zero,Quaternion.identity,1f)
                .TrySweep(Vector3.forward,Vector3.back,float.NaN,out _),Is.False);
        }
    }
}
