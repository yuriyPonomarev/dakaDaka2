using System.Reflection;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Tests.Visual
{
    public sealed class ThrustWallTests
    {
        private const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;

        [Test]
        public void VisibleEdgeWinsOverTheBlockerAcrossAnOpening()
        {
            var module = new GameObject("Wall");
            try
            {
                module.transform.SetPositionAndRotation(new Vector3(3, 0, 7), Quaternion.Euler(0, 37, 0));
                var collider = module.AddComponent<BoxCollider>();
                var lintel = GameObject.CreatePrimitive(PrimitiveType.Cube);
                lintel.transform.SetParent(module.transform, false);
                lintel.transform.localPosition = Vector3.up * .53f;
                Physics.SyncTransforms();
                var ray = new Ray(module.transform.TransformPoint(Vector3.back), module.transform.forward);
                Assert.That(collider.Raycast(ray, out var hit, 2f));
                var nearest = typeof(RemoteWeaponPresentation).GetMethod("FacingSurface", BindingFlags.NonPublic | BindingFlags.Static);
                Vector3 target = (Vector3)nearest.Invoke(null, new object[] { hit });
                Vector3 local = module.transform.InverseTransformPoint(target);
                Assert.That(local.z, Is.EqualTo(-.5f).Within(.0001f));
                Assert.That(local.y, Is.InRange(.03f, .033f));
            }
            finally { Object.DestroyImmediate(module); }
        }

        [Test]
        public void TransferClosesTheGapWithoutChangingEitherGripOrStretchingBones()
        {
            var root = new GameObject("Warrior");
            try
            {
                var model = Object.Instantiate(Resources.Load<GameObject>("Emberdelve/PlayerVisuals/WarriorLowPoly"), root.transform);
                var animator = model.GetComponentInChildren<Animator>();
                animator.Rebind();
                animator.Update(0f);
                var body = HumanJointRanges.Body.From(animator);
                var view = root.AddComponent<RemoteWeaponPresentation>();
                view.BindBody(root.transform, model);
                var sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_TwoHandedSword.asset");
                var pattern = AssetDatabase.LoadAssetAtPath<SwingPatternData>("Assets/Emberdelve/Data/Pattern_GreatThrust.asset");
                var frame = new SwingFrame(Vector3.up * 1.68f, Quaternion.identity);
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", Instance);
                const float dt = 1f / 30f;
                for (int i = -10; i <= 31; i++)
                {
                    restore.Invoke(view, null);
                    animator.Update(dt);
                    view.Present(sword.weaponId, "", pattern.patternId, false, i >= 0, i * dt, pattern.Timing, frame);
                    view.PoseNow(dt);
                }
                var hilt = root.transform.Find("RemoteMainHand");
                Assert.IsTrue(view.PosedFromTable);
                Assert.IsNotNull(hilt);
                var end = typeof(RemoteWeaponPresentation).GetMethod("HiltEnd", Instance);
                Vector3 Tip() => (Vector3)end.Invoke(view, new object[] { hilt });
                Vector3 at = Tip(), delta = new Vector3(.045f, .055f, .175f);
                Vector3 right = hilt.InverseTransformPoint(body.Hand[0].position);
                Vector3 left = hilt.InverseTransformPoint(body.Hand[1].position);
                var carry = typeof(RemoteWeaponPresentation).GetMethod("CarryThrust", Instance);
                carry.Invoke(view, new object[] { hilt, at, delta });
                Assert.Less(Vector3.Distance(Tip(), at + delta), .001f);
                Assert.Less(Vector3.Distance(hilt.TransformPoint(right), body.Hand[0].position), .001f);
                Assert.Less(Vector3.Distance(hilt.TransformPoint(left), body.Hand[1].position), .001f);
                Assert.Less(body.Stretch(), .001f);
                Assert.That(hilt.localScale, Is.EqualTo(Vector3.one));
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
