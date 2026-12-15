using System.Reflection;
using Emberdelve.Combat;
using Emberdelve.EditorTools;
using Emberdelve.Data;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Tests.Visual
{
    public sealed class GreatswordEquipTests
    {
        private GameObject _root;
        private Animator _animator;
        private RemoteWeaponPresentation _view;
        private WeaponData _sword, _crossbow;
        private readonly SwingFrame _eye = new SwingFrame(Vector3.up * 1.68f, Quaternion.identity);
        private readonly MethodInfo _restore = typeof(RemoteWeaponPresentation).GetMethod("Update",
            BindingFlags.NonPublic | BindingFlags.Instance);

        [SetUp]
        public void SetUp()
        {
            _sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_TwoHandedSword.asset");
            _crossbow = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_EmberCrossbow.asset");
            _root = new GameObject("Equipment change");
            var model = Object.Instantiate(Resources.Load<GameObject>("Emberdelve/PlayerVisuals/WarriorLowPoly"), _root.transform);
            _animator = model.GetComponentInChildren<Animator>();
            _animator.Rebind();
            _animator.Update(0f);
            _view = _root.AddComponent<RemoteWeaponPresentation>();
            _view.BindBody(_root.transform, model);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        private Transform Tick(WeaponData weapon, float dt, bool guard = false, bool loaded = false)
        {
            _restore.Invoke(_view, null);
            _animator.Update(dt);
            _view.Present(weapon.weaponId, "", "", guard, false, 0f, default, _eye);
            _view.PresentCrossbowLoaded(weapon.weaponId, loaded);
            _view.PoseNow(dt);
            return _root.transform.Find("RemoteMainHand");
        }

        private static bool Visible(Transform held) =>
            System.Array.Exists(held.GetComponentsInChildren<Renderer>(), renderer => renderer.enabled);

        [TestCase(30)]
        [TestCase(60)]
        public void OneModelChangesHandsOnTheMontageMarkers(int hz)
        {
            int stride = hz / 30;
            float dt = 1f / hz;
            Tick(_crossbow, dt);
            Transform sword = null;
            for (int tick = 0; tick <= 41 * stride; tick++)
            {
                var prop = Tick(_sword, dt);
                if (tick == 0) sword = prop;
                Assert.AreSame(sword, prop);
                Assert.AreEqual(tick >= 8 * stride, Visible(prop), $"take {tick}");
                if (tick == 8 * stride)
                {
                    Assert.AreEqual("stand_equip", _view.SwordTracker.State);
                    Assert.Greater(prop.position.y, 1.60f);
                    Assert.Less(prop.up.y, -.4f);
                    Assert.Greater(Vector3.Distance(_animator.GetBoneTransform(HumanBodyBones.LeftHand).position, prop.position), .4f);
                }
            }
            Assert.AreEqual("ready", _view.SwordTracker.State);
            Assert.Greater(sword.up.y, .8f);
            for (int tick = 0; tick < 33 * stride; tick++)
            {
                var prop = Tick(_crossbow, dt, loaded: true);
                Assert.AreSame(sword, prop);
                Assert.AreEqual("stand_unequip", _view.SwordTracker.State);
                Assert.AreEqual(tick < 22 * stride, Visible(prop), $"stow {tick}");
                Assert.IsFalse(_view.HoldsMelee);
                if (tick == 20 * stride) Assert.Less(prop.up.y, -.4f);
            }
            // The last hidden and first visible frames must use the same body.
            // A second hold ramp used to displace the foot by 17 cm for one frame.
            HumanBodyBones[] joints = { HumanBodyBones.RightFoot, HumanBodyBones.LeftFoot,
                HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Head,
                HumanBodyBones.RightHand, HumanBodyBones.LeftHand };
            Vector3[] Snapshot() => System.Array.ConvertAll(joints, joint => _animator.GetBoneTransform(joint).position);
            void CheckSeam(Vector3[] before, Vector3[] after, string frame)
            {
                for (int i = 0; i < joints.Length; i++)
                {
                    bool hand = joints[i] == HumanBodyBones.RightHand || joints[i] == HumanBodyBones.LeftHand;
                    Assert.Less(Vector3.Distance(before[i], after[i]), hand ? .04f : .02f, $"{joints[i]} {frame} at {hz} Hz");
                }
            }

            var hidden = Snapshot();
            var next = Tick(_crossbow, dt, loaded: true);
            Assert.IsTrue(sword == null);
            Assert.IsTrue(Visible(next));
            Assert.AreEqual("ready", _view.RangedTracker.State);
            var first = Snapshot();
            CheckSeam(hidden, first, "first visible frame");
            Assert.AreSame(next, Tick(_crossbow, dt, loaded: true));
            Assert.IsTrue(Visible(next));
            CheckSeam(first, Snapshot(), "next frame");
        }

        [Test]
        public void InitialWeaponNeedsNoTransferAndAnActionNeverWaitsForOne()
        {
            const float dt = 1f / 60f;
            var sword = Tick(_sword, dt);
            Assert.IsTrue(Visible(sword));
            Assert.AreEqual("ready", _view.SwordTracker.State);
            Tick(_crossbow, dt, loaded: true);
            Assert.AreEqual("stand_unequip", _view.SwordTracker.State);
            var shot = Tick(_crossbow, dt, loaded: false);
            Assert.IsTrue(sword == null);
            Assert.IsTrue(Visible(shot));
            Assert.AreEqual("fire", _view.RangedTracker.State);
            Assert.IsFalse(Visible(Tick(_sword, dt)));
            Assert.IsTrue(Visible(Tick(_sword, dt, guard: true)));
            Assert.AreEqual("guard", _view.SwordTracker.State);
        }

        [TestCase(30)]
        [TestCase(60)]
        public void ReplyCarriesTheEyeIntoTheNextInput(int hz)
        {
            Assert.IsTrue(_sword.TryResolveRiposteStrike(0, out _, out var reply));
            var next = _sword.swingPatterns[_sword.comboSteps[0].patternIndex];
            float dt = 1f / hz;
            var head = _animator.GetBoneTransform(HumanBodyBones.Head);
            Assert.IsTrue(BodyFirstPersonView.EyeInHead(_animator, _animator.transform, 1.68f, out var offset, out _));
            Vector3 Eye() => head.position + head.rotation * offset;
            for (int i = 0; i < hz; i++) Tick(_sword, dt, guard: true);
            for (int i = 0; i * dt < reply.Timing.Total; i++)
            {
                _restore.Invoke(_view, null);
                _animator.Update(dt);
                _view.Present(_sword.weaponId, "", reply.patternId, false, true, i * dt, reply.Timing, _eye);
                _view.PoseNow(dt);
            }
            Vector3 previous = Eye();
            _restore.Invoke(_view, null);
            _animator.Update(dt);
            _view.Present(_sword.weaponId, "", next.patternId, false, true, 0f, next.Timing, _eye);
            _view.PoseNow(dt);
            Assert.AreEqual(next.patternId, _view.SwordTracker.State);
            Assert.Less(Vector3.Distance(Eye(), previous), .02f, "Jump in eye position on first input after reply.");
        }

        [TestCase(30)]
        [TestCase(60)]
        public void ReplyClearsFaceAndHelmet(int hz)
        {
            Assert.IsTrue(_sword.TryResolveRiposteStrike(0, out _, out var reply));
            float dt = 1f / hz;
            const CombatReactionKind kind = CombatReactionKind.BlockHeavy;
            float duration = CombatReactionRules.BlockSeconds(kind, CombatFlowTuning.Default);
            GreatswordMotionTests.VerifyArmor(_root, _animator, check =>
            {
                for (int tick = -hz * 2; tick <= hz * 1.35f; tick++)
                {
                    _restore.Invoke(_view, null);
                    _animator.Update(dt);
                    bool swing = tick >= 0 && tick * dt < reply.Timing.Total;
                    _view.Present(_sword.weaponId, "", swing ? reply.patternId : "", tick >= -1.3f * hz && tick < 0,
                        swing, Mathf.Max(0, tick) * dt, swing ? reply.Timing : default, _eye);
                    float sinceContact = tick * dt + .5f;
                    _view.PresentReaction(sinceContact < 0f ? default : new CombatReactionState(kind, duration - sinceContact, duration));
                    _view.PoseNow(dt);
                    if (tick < hz * .15f) continue;
                    check(tick);
                }
            });
        }
    }
}
