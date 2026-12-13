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
        public void ActualFeetAlternateAcrossSeparateTracksWithStableSupport(string className, int side, bool sprint)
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
                Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                Transform leftKnee = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                Transform rightKnee = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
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
                int lifts = 0, crossings = 0;
                float lowHip = float.PositiveInfinity, highHip = float.NegativeInfinity;
                float previousHip = 0f, maxHipStep = 0f;
                bool crossed = false;
                bool leadWasHigher = false;
                var late = typeof(RemoteWeaponPresentation).GetMethod("PoseLateFrame", Private);
                for (int tick = 0; tick < 140; tick++)
                {
                    Pose(delta, dt, false);
                    if (tick < 30) continue; // full gait following entry from a real standing body
                    boots.Sample(delta.magnitude);
                    Vector3 between = right.position - left.position;
                    float width = Vector3.Dot(between, across);
                    float height = side * between.y;
                    if (width < -.1f && !crossed) { crossed = true; crossings++; }
                    if (width > .1f) crossed = false;
                    Assert.That(-Vector3.Dot(between, carrier.transform.forward), Is.GreaterThan(.28f),
                        "Left boot needs clearance ahead of the right as they exchange sides");
                    Assert.That(Vector3.Distance(leftKnee.position, rightKnee.position), Is.GreaterThan(.11f),
                        "Knees must remain separated in the crossover");
                    lowHip = Mathf.Min(lowHip, hips.position.y);
                    highHip = Mathf.Max(highHip, hips.position.y);
                    if (tick > 30) maxHipStep = Mathf.Max(maxHipStep, Mathf.Abs(hips.position.y - previousHip));
                    previousHip = hips.position.y;
                    lowWidth = Mathf.Min(lowWidth, width);
                    highWidth = Mathf.Max(highWidth, width);
                    maxLeadLift = Mathf.Max(maxLeadLift, height);
                    maxFollowingLift = Mathf.Max(maxFollowingLift, -height);
                    if (height > .025f && !leadWasHigher) { lifts++; leadWasHigher = true; }
                    if (height < -.025f) leadWasHigher = false;
                }
                Assert.That(crossings, Is.GreaterThanOrEqualTo(2), "Each cycle should cross and open");
                Assert.That(lowWidth, Is.InRange(-.55f, -.15f));
                Assert.That(highWidth, Is.InRange(.4f, .92f));
                Assert.That(highHip - lowHip, Is.LessThan(.075f), "Excessive hip bounce");
                Assert.That(maxHipStep, Is.LessThan(.04f), "Abrupt vertical correction at 60 Hz");
                Assert.That(lifts, Is.GreaterThanOrEqualTo(2), "Observe repeated weight transfer in actual bone positions");
                Assert.That(Mathf.Min(maxLeadLift, maxFollowingLift), Is.GreaterThan(.035f), "Both shoes must leave and regain support");
                boots.Verify(sprint);
                Assert.That(anim.GetCurrentAnimatorStateInfo(0).IsName("Base Layer." + (sprint ? "Run" : "Walk")), Is.True);
                // Release at different points in the stride. The actor stops immediately,
                // while the actual Run/Walk clip and the armed layer finish their handoff.
                const float gameTick = 1f / 30f;
                // A change of sample rate is still continuous travel. Preserve this
                // release, then start all six entry probes from a settled armed pose.
                for (int k = 0; k < 61; k++)
                {
                    Pose(across * (side * speed * gameTick), gameTick, true);
                    if (k < 8 || k == 60) boots.Sample(speed * gameTick, k, speed * (140 * dt + (k + 1) * gameTick));
                }
                Stop();
                for (int take = 0; take < 6; take++)
                {
                    float distance = 0f;
                    for (int k = 0; k < 61 + take; k++)
                    {
                        Pose(across * (side * speed * gameTick), gameTick, true);
                        distance += speed * gameTick;
                        if (k < 8 || k == 60 + take) boots.Sample(speed * gameTick, k, distance);
                    }
                    Stop();
                }

                // Compare the same accelerating start from idle (A-D-A entry)
                // and after the camera turns 90 degrees in place (opening A).
                // First sprint after walking, then another sprint after a pause.
                if (sprint) Set(weapons, "_lateralJog", 0f);
                ProbeEntry(false);
                for (int k = 0; k < 26; k++) Pose(Vector3.zero, gameTick, true);
                carrier.transform.rotation *= Quaternion.Euler(0f, 90f, 0f);
                for (int k = 0; k < 33; k++) Pose(Vector3.zero, gameTick, true);
                Assert.That((float)typeof(RemoteWeaponPresentation).GetField("_turnWeight", Private).GetValue(weapons),
                    Is.EqualTo(1f), "Probe must start on the completed turn contacts");
                Assert.That((int)typeof(RemoteWeaponPresentation).GetField("_turnSteps", Private).GetValue(weapons),
                    Is.Zero, "Both feet must finish turning before the first lateral tick");
                ProbeEntry(true);

                void ProbeEntry(bool afterTurn)
                {
                    using var contacts = new BootContacts(anim, className);
                    contacts.Sample(0f, 0);
                    Transform planted = side < 0 ? left : right;
                    Vector3 anchor = planted.position;
                    float velocity = 0f, distance = 0f;
                    // Match the accelerated Solo capture even if the EditMode
                    // class has no live equipment or attribute modifiers.
                    float entrySpeed = className == "Archer" ? Mathf.Max(speed, sprint ? 7.8065f : 5.245f) : speed;
                    Vector3 direction = carrier.transform.right * side;
                    Vector3 lastLeft = left.position, lastRight = right.position;
                    for (int k = 0; k < 3 || distance < 1.57f; k++)
                    {
                        velocity = Mathf.Lerp(velocity, entrySpeed, 11f * gameTick);
                        float travel = velocity * gameTick;
                        distance += travel;
                        Pose(carrier.transform.right * (side * travel), gameTick, true);
                        contacts.Sample(travel, k, distance, walkingEntry: !sprint, runningEntry: sprint);
                        Assert.That(Mathf.Min(Vector3.Dot(left.position - lastLeft, direction),
                            Vector3.Dot(right.position - lastRight, direction)), Is.GreaterThan(-.035f),
                            $"Ankle reversed during transfer at tick {k}, after turn={afterTurn}");
                        lastLeft = left.position;
                        lastRight = right.position;
                        if (k >= 3) continue;
                        Assert.That(Vector3.ProjectOnPlane(planted.position - anchor, Vector3.up).magnitude,
                            Is.LessThan(.025f), $"Support moved at entry tick {k}, after turn={afterTurn}");
                    }
                }

                void Stop()
                {
                    for (int k = 0; k < 26; k++)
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
                    if (finalWeaponPass) late.Invoke(weapons, new object[] { interval });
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
            private readonly int[] _foot, _heel = new int[2], _toe = new int[2];
            private readonly Vector3[] _lastMarkers = new Vector3[4];
            private bool _haveMarkers;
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
                float[] toeScore = { float.PositiveInfinity, float.PositiveInfinity };
                for (int i = 0; i < rest.Length; i++)
                {
                    int side = rest[i].x > 0f ? 0 : 1;
                    _foot[i] = side;
                    float heightAtToe = rest[i].y - .33f * rest[i].z;
                    if (heightAtToe < toeScore[side]) { toeScore[side] = heightAtToe; _toe[side] = i; }
                    float heightAtHeel = rest[i].y + .33f * rest[i].z;
                    if (heightAtHeel < score[side]) { score[side] = heightAtHeel; _heel[side] = i; }
                }
            }

            public void Sample(float rootStep, int releaseTick = -1, float entryDistance = 0f, bool walkingEntry = false, bool runningEntry = false)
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
                        $"Stride penetrates the floor at transition tick {releaseTick}, L={left:F4}, R={right:F4}");
                    bool transfer = rootStep > 0f && entryDistance <= 1.04f;
                    if (transfer || walkingEntry)
                        Assert.That(Mathf.Min(left, right), Is.LessThan(.025f), $"Lost support on entry tick {releaseTick}");
                    for (int i = 0; i < 4; i++)
                    {
                        int vertex = i < 2 ? _heel[i] : _toe[i - 2];
                        Vector3 marker = toWorld.MultiplyPoint3x4(_points[vertex]);
                        Vector3 prev = _lastMarkers[i];
                        if ((walkingEntry || runningEntry) && _haveMarkers)
                            Assert.That(Vector3.ProjectOnPlane(marker - prev, Vector3.up).magnitude, Is.LessThan(runningEntry ? .60f : .435f),
                                $"Abrupt foot travel at entry tick {releaseTick}, marker {i}, distance {entryDistance:F3}");
                        if ((rootStep == 0f || transfer || walkingEntry || runningEntry) && _haveMarkers && Mathf.Max(marker.y, prev.y) <= .012f)
                            Assert.That(Vector3.ProjectOnPlane(marker - prev, Vector3.up).magnitude, Is.LessThan(.025f),
                                $"Floor contact slid on transition at tick {releaseTick}, marker {i}, from {prev:F4} to {marker:F4}");
                        _lastMarkers[i] = marker;
                    }
                    _haveMarkers = true;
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
