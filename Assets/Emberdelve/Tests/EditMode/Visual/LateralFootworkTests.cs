using System.Reflection;
using Emberdelve.Data;
using Emberdelve.Combat;
using Emberdelve.Movement;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.Tests.Visual
{
    public sealed class LateralFootworkTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [TestCase("Warrior", -1, false)]
        [TestCase("Warrior",  1, false)]
        [TestCase("Archer",  -1, false)]
        [TestCase("Archer",   1, false)]
        [TestCase("Warrior", -1, true)]
        [TestCase("Warrior",  1, true)]
        [TestCase("Archer",  -1, true)]
        [TestCase("Archer",   1, true)]
        public void ActualFeetOpenTowardTravelThenCollectWithoutCrossing(string className, int side, bool sprint)
        {
            var carrier = new GameObject(className + " lateral footwork");
            try
            {
                var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>($"Assets/Emberdelve/Data/Class_{className}.asset");
                var rig = carrier.AddComponent<PlayerRig>();
                rig.AssignParty(0, false);
                var movement = carrier.GetComponent<PlayerMovement>();
                Set(movement, "controller", carrier.GetComponent<CharacterController>());
                Set(rig, "movement", movement);
                Set(rig, "_class", data);
                movement.ApplyClass(data, Physics.AllLayers);
                PlayerAvatar.Bind(rig);
                carrier.transform.rotation = Quaternion.Euler(0, 37f, 0);
                var avatar = carrier.GetComponent<PlayerAvatar>();
                var weapons = carrier.GetComponent<RemoteWeaponPresentation>();
                var anim = carrier.transform.Find("ClassAvatar").GetComponentInChildren<Animator>();
                anim.Rebind();
                anim.Update(0f);
                var resetBones = typeof(RemoteWeaponPresentation).GetMethod("Update", Private);
                var move = typeof(PlayerAvatar).GetMethod("PoseGroundMovement", Private);
                Transform left = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
                Transform right = anim.GetBoneTransform(HumanBodyBones.RightFoot);
                using var boots = new BootContacts(anim, className);
                var main = AssetDatabase.LoadAssetAtPath<WeaponData>(className == "Warrior"
                    ? "Assets/Emberdelve/Data/Weapon_ArmingSword.asset" : "Assets/Emberdelve/Data/Weapon_HollowBow.asset");
                var shield = className == "Warrior" ? AssetDatabase.LoadAssetAtPath<WeaponData>(
                    "Assets/Emberdelve/Data/Weapon_EmberbulwarkShield.asset") : null;
                Vector3 across = carrier.transform.right;
                float speed = movement.ResolveGroundSpeed(sprint, false);
                const float dt = 1f / 60f;
                Vector3 delta = across * (side * speed * dt);
                Set(avatar, "_lastPosition", carrier.transform.position);
                float lowWidth = float.PositiveInfinity, highWidth = 0f, maxLeadLift = 0f, maxFollowingLift = 0f;
                int lifts = 0;
                bool leadWasHigher = false;
                var late = typeof(RemoteWeaponPresentation).GetMethod("LateUpdate", Private);
                for (int tick = 0; tick < 140; tick++)
                {
                    Pose(delta, dt, false);
                    if (tick < 30) continue; // full gait following entry from a real standing body
                    boots.Sample(delta.magnitude);
                    Vector3 between = right.position - left.position;
                    float width = Vector3.Dot(between, across);
                    float height = side * between.y;
                    lowWidth = Mathf.Min(lowWidth, width);
                    highWidth = Mathf.Max(highWidth, width);
                    maxLeadLift = Mathf.Max(maxLeadLift, height);
                    maxFollowingLift = Mathf.Max(maxFollowingLift, -height);
                    if (height > .025f && !leadWasHigher) { lifts++; leadWasHigher = true; }
                    if (height < -.025f) leadWasHigher = false;
                }
                Assert.That(lowWidth, Is.GreaterThan(.03f), "Anatomical right boot crosses the left in the aim frame");
                Assert.That(highWidth - lowWidth, Is.GreaterThan(.20f), "Lead foot must open the stance for the following foot to collect");
                Assert.That(lifts, Is.GreaterThanOrEqualTo(2), "Observe repeated weight transfer in actual bone positions");
                Assert.That(Mathf.Min(maxLeadLift, maxFollowingLift), Is.GreaterThan(.035f), "Both shoes must leave and regain support");
                boots.Verify(sprint);
                Assert.That(anim.GetCurrentAnimatorStateInfo(0).IsName("Base Layer." + (sprint ? "Run" : "Walk")), Is.True);
                // Release at different points in the stride. The actor stops immediately,
                // while the actual Run/Walk clip and the armed layer finish their handoff.
                const float gameTick = 1f / 30f;
                for (int take = 0; take < 6; take++)
                {
                    for (int k = 0; k < 61 + take; k++) Pose(across * (side * speed * gameTick), gameTick, true);
                    for (int k = 0; k < 18; k++)
                    {
                        Pose(Vector3.zero, gameTick, true);
                        boots.Sample(0f, k);
                    }
                }

                void Pose(Vector3 step, float interval, bool finalWeaponPass)
                {
                    resetBones.Invoke(weapons, null);
                    carrier.transform.position += step;
                    anim.Update(interval);
                    var aim = new SwingFrame(carrier.transform.position + Vector3.up * 1.65f, carrier.transform.rotation);
                    avatar.PresentCombat(main.weaponId, shield != null ? shield.weaponId : "", "", false, false, 0f, default, aim, bot: true);
                    move.Invoke(avatar, new object[] { step, interval });
                    if (finalWeaponPass) late.Invoke(weapons, null);
                    else weapons.PoseNow(interval);
                }
            }
            finally { Object.DestroyImmediate(carrier); }
        }

        // Sample the mesh addressed by gameplay on this rig. Heel indices are fixed in the
        // source mesh; clearance checks every deformed vertex, including the toe chains.
        private sealed class BootContacts : System.IDisposable
        {
            private readonly SkinnedMeshRenderer _skin;
            private readonly Mesh _baked = new Mesh();
            private readonly System.Collections.Generic.List<Vector3> _points = new System.Collections.Generic.List<Vector3>();
            private readonly int[] _foot, _heel = new int[2];
            private readonly bool[] _wasSupporting = new bool[2];
            private readonly Vector3[] _lastHeel = new Vector3[2];
            private float _travel, _rootTravel, _minClearance = float.PositiveInfinity, _maxWalkingGap;
            private int _pairs;

            public BootContacts(Animator anim, string className)
            {
                string name = className == "Warrior" ? "BootsLeather" : "BootsSoft";
                _skin = System.Array.Find(anim.GetComponentsInChildren<SkinnedMeshRenderer>(true), r => r.name == name);
                Assert.That(_skin, Is.Not.Null);
                var rest = _skin.sharedMesh.vertices;
                _foot = new int[rest.Length];
                float[] score = { float.PositiveInfinity, float.PositiveInfinity };
                for (int i = 0; i < rest.Length; i++)
                {
                    int side = rest[i].x > 0f ? 0 : 1;
                    _foot[i] = side;
                    float heightAtHeel = rest[i].y + .33f * rest[i].z;
                    if (heightAtHeel < score[side]) { score[side] = heightAtHeel; _heel[side] = i; }
                }
            }

            public void Sample(float rootStep, int releaseTick = -1)
            {
                _skin.BakeMesh(_baked);
                _baked.GetVertices(_points);
                float left = float.PositiveInfinity, right = float.PositiveInfinity;
                Matrix4x4 toWorld = _skin.localToWorldMatrix;
                for (int i = 0; i < _points.Count; i++)
                {
                    float y = toWorld.MultiplyPoint3x4(_points[i]).y;
                    if (_foot[i] == 0) right = Mathf.Min(right, y);
                    else left = Mathf.Min(left, y);
                }
                if (releaseTick >= 0)
                {
                    Assert.That(Mathf.Min(left, right), Is.GreaterThanOrEqualTo(-.01f),
                        $"Released stride penetrates the floor at stop tick {releaseTick}, L={left:F4}, R={right:F4}");
                    return;
                }
                float lower = Mathf.Min(left, right);
                _minClearance = Mathf.Min(_minClearance, lower);
                _maxWalkingGap = Mathf.Max(_maxWalkingGap, lower);
                for (int side = 0; side < 2; side++)
                {
                    bool supports = side == 0 ? Mathf.Abs(right) <= .012f && left > .04f
                        : Mathf.Abs(left) <= .012f && right > .04f;
                    Vector3 heel = toWorld.MultiplyPoint3x4(_points[_heel[side]]);
                    heel.y = 0f;
                    if (supports && _wasSupporting[side])
                    {
                        _travel += Vector3.Distance(_lastHeel[side], heel);
                        _rootTravel += rootStep;
                        _pairs++;
                    }
                    _lastHeel[side] = heel;
                    _wasSupporting[side] = supports;
                }
            }

            public void Verify(bool running)
            {
                Assert.That(_minClearance, Is.GreaterThanOrEqualTo(-.01f), "Baked boot penetrates the floor");
                if (!running) Assert.That(_maxWalkingGap, Is.LessThan(.025f), "Walking loses both shoe contacts");
                Assert.That(_pairs, Is.GreaterThan(4), "No sustained support on a real baked sole");
                Assert.That(_travel / _rootTravel, Is.LessThan(.25f), "Supporting heel travels with the moving root");
            }

            public void Dispose() => Object.DestroyImmediate(_baked);
        }

        private static void Set(object obj, string field, object value) =>
            obj.GetType().GetField(field, Private).SetValue(obj, value);
    }
}
