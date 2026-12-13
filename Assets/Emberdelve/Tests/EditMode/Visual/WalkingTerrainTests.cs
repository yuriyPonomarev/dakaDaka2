using System.Reflection;
using Emberdelve.Data;
using Emberdelve.Movement;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.Tests.Visual
{
    public sealed class WalkingTerrainTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [TestCase("Warrior")]
        [TestCase("Archer")]
        public void SolesClearTheInclineAndRiserWithoutMovingTheHeadOrMotor(string hero)
        {
            var actor = new GameObject(hero + " terrain transfer");
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var step = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var baked = new Mesh();
            try
            {
                Vector3 origin = Vector3.up * 100f;
                int level = LayerMask.NameToLayer("Emv_Level");
                slab.layer = step.layer = level;
                slab.transform.localScale = new Vector3(4f, 1f, 8f);
                step.transform.localScale = new Vector3(4f, .12f, .49f);
                actor.transform.position = origin + Vector3.up * .03f;
                var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>($"Assets/Emberdelve/Data/Class_{hero}.asset");
                var rig = actor.AddComponent<PlayerRig>();
                rig.AssignParty(0, false);
                var motor = actor.GetComponent<PlayerMovement>();
                var capsule = actor.GetComponent<CharacterController>();
                typeof(PlayerMovement).GetField("controller", Private).SetValue(motor, capsule);
                typeof(PlayerRig).GetField("movement", Private).SetValue(rig, motor);
                typeof(PlayerRig).GetField("_class", Private).SetValue(rig, data);
                motor.ApplyClass(data, 1 << level);
                PlayerAvatar.Bind(rig);
                var body = actor.GetComponent<RemoteWeaponPresentation>();
                var anim = actor.transform.Find("ClassAvatar").GetComponentInChildren<Animator>();
                anim.Rebind();
                anim.Update(0f);
                var head = anim.GetBoneTransform(HumanBodyBones.Head);
                var left = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
                var right = anim.GetBoneTransform(HumanBodyBones.RightFoot);
                var skin = System.Array.Find(anim.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                    part => part.name == (hero == "Warrior" ? "BootsLeather" : "BootsSoft"));
                var points = new System.Collections.Generic.List<Vector3>(skin.sharedMesh.vertexCount);
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", Private);
                var fit = typeof(RemoteWeaponPresentation).GetMethod("PoseTerrainStep", Private);
                typeof(RemoteWeaponPresentation).GetField("_walkWeight", Private).SetValue(body, 1f);
                step.SetActive(false);
                var input = new object[] { Vector3.forward * .13f };
                // Hold the same double-support pose as the floor changes. An ordinary
                // flat tread must leave the existing gait and its foot roll untouched.
                Vector3 a = left.position, b = right.position;
                Ground(0f);
                fit.Invoke(body, input);
                Assert.That(left.position, Is.EqualTo(a));
                Assert.That(right.position, Is.EqualTo(b));
                Ground(.2f);
                Check("incline up");
                Ground(-.2f);
                Check("incline down");
                Ground(0f);
                step.SetActive(true);
                // Only the front half of the incoming boot reaches the next tread.
                step.transform.position = origin + new Vector3(0f, .06f, Mathf.Max(a.z, b.z) + .1f + .245f);
                Physics.SyncTransforms();
                Check("toe over nosing");
                step.transform.position = origin + new Vector3(0f, .06f, Mathf.Min(a.z, b.z) - .025f - .245f);
                Physics.SyncTransforms();
                Check("heel over nosing");

                // Keep the input pose identical while transferring the foot from a
                // slope to level ground. The outgoing pose must release in stages.
                step.SetActive(false);
                typeof(RemoteWeaponPresentation).GetMethod("ResetPosture", Private).Invoke(body, null);
                typeof(RemoteWeaponPresentation).GetField("_poseDt", Private).SetValue(body, 1f / 30f);
                Ground(.2f);
                for (int i = 0; i < 6; i++)
                {
                    fit.Invoke(body, input);
                    restore.Invoke(body, null);
                }
                Ground(0f);
                for (int i = 0; i < 10; i++)
                {
                    fit.Invoke(body, input);
                    if (i == 0)
                    {
                        Assert.That(Mathf.Max(Vector3.Distance(a, left.position), Vector3.Distance(b, right.position)),
                            Is.GreaterThan(.001f), "Abrupt return to the flat animation");
                    }
                    if (i == 9)
                    {
                        Assert.That(Vector3.Distance(a, left.position), Is.LessThan(.0001f));
                        Assert.That(Vector3.Distance(b, right.position), Is.LessThan(.0001f));
                    }
                    restore.Invoke(body, null);
                }

                void Ground(float slope)
                {
                    slab.transform.rotation = Quaternion.Euler(-Mathf.Atan(slope) * Mathf.Rad2Deg, 0f, 0f);
                    slab.transform.position = origin - slab.transform.up * .5f;
                    Physics.SyncTransforms();
                }

                void Check(string terrain)
                {
                    Vector3 eyes = head.position, root = capsule.transform.position;
                    fit.Invoke(body, input);
                    Assert.That(head.position, Is.EqualTo(eyes), terrain);
                    Assert.That(capsule.transform.position, Is.EqualTo(root), terrain);
                    skin.BakeMesh(baked);
                    baked.GetVertices(points);
                    float minimum = float.PositiveInfinity;
                    foreach (var vertex in points)
                    {
                        Vector3 point = skin.transform.TransformPoint(vertex);
                        if (!Physics.Raycast(point + Vector3.up, Vector3.down, out var hit, 2f, 1 << level))
                            Assert.Fail("Unmeasured boot at " + point);
                        minimum = Mathf.Min(minimum, point.y - hit.point.y);
                    }
                    Assert.That(minimum, Is.InRange(-.010f, .015f), terrain);
                    restore.Invoke(body, null);
                }
            }
            finally
            {
                Object.DestroyImmediate(baked);
                Object.DestroyImmediate(actor);
                Object.DestroyImmediate(step);
                Object.DestroyImmediate(slab);
            }
        }

        // Follow a real flight at the two class speeds. A jump of two treads
        // is the precursor to an unreachable toe plant on descent. Check the
        // world-space stance anchor, not which collider is under the capsule.
        [TestCase("Warrior", .13f, true)]
        [TestCase("Warrior", .13f, false)]
        [TestCase("Archer", .175f, true)]
        [TestCase("Archer", .175f, false)]
        public void TransferUsesSuccessiveTreadsWithoutReplanting(string hero, float speedPerTick, bool up)
        {
            var actor = new GameObject(hero + " stair stride");
            var course = new GameObject("Stair test");
            var baked = new Mesh();
            try
            {
                const float rise = .12f, run = .49f, first = 1.65f;
                Vector3 origin = Vector3.up * 100f;
                int level = LayerMask.NameToLayer("Emv_Level");
                for (int i = 0; i <= 6; i++)
                {
                    float start = i == 0 ? -2f : first + (i - 1) * run;
                    float end = i == 6 ? 8f : first + i * run;
                    var block = new GameObject("Tread " + i);
                    block.layer = level;
                    block.transform.SetParent(course.transform);
                    block.transform.position = origin + new Vector3(0f, i * rise - .5f, (start + end) * .5f);
                    block.AddComponent<BoxCollider>().size = new Vector3(4f, 1f, end - start);
                }

                var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>($"Assets/Emberdelve/Data/Class_{hero}.asset");
                var rig = actor.AddComponent<PlayerRig>();
                rig.AssignParty(0, false);
                var motor = actor.GetComponent<PlayerMovement>();
                var capsule = actor.GetComponent<CharacterController>();
                typeof(PlayerMovement).GetField("controller", Private).SetValue(motor, capsule);
                typeof(PlayerRig).GetField("movement", Private).SetValue(rig, motor);
                typeof(PlayerRig).GetField("_class", Private).SetValue(rig, data);
                motor.ApplyClass(data, 1 << level);
                actor.transform.rotation = Quaternion.Euler(0f, up ? 0f : 180f, 0f);
                PlayerAvatar.Bind(rig);
                var body = actor.GetComponent<RemoteWeaponPresentation>();
                var anim = actor.transform.Find("ClassAvatar").GetComponentInChildren<Animator>();
                anim.Rebind();
                anim.Update(0f);
                var head = anim.GetBoneTransform(HumanBodyBones.Head);
                // Track the same vertex through toe-off and touchdown on each
                // boot. An unmoving internal anchor alone cannot detect a slide
                // on the first frame after the other foot has taken over.
                var boots = System.Array.Find(anim.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                    part => part.name == (hero == "Warrior" ? "BootsLeather" : "BootsSoft"));
                var rest = boots.sharedMesh.vertices;
                var tips = new[] { -1, -1 };
                var vertices = new System.Collections.Generic.List<Vector3>(rest.Length);
                var down = new bool[2];
                var last = new Vector3[2];
                for (int i = 0; i < rest.Length; i++)
                {
                    int j = rest[i].x < 0f ? 0 : 1;
                    int old = tips[j];
                    if (old < 0 || rest[i].y - .33f * rest[i].z < rest[old].y - .33f * rest[old].z)
                        tips[j] = i;
                }
                var type = typeof(RemoteWeaponPresentation);
                var restore = type.GetMethod("Update", Private);
                var fit = type.GetMethod("PoseTerrainStep", Private);
                var active = type.GetField("_terrainWeight", Private);
                var side = type.GetField("_terrainSupport", Private);
                var plants = (System.Array)type.GetField("_terrainPlants", Private).GetValue(body);
                var toeField = plants.GetType().GetElementType().GetField("Toe");
                type.GetField("_walkWeight", Private).SetValue(body, 1f);
                type.GetField("_poseDt", Private).SetValue(body, 1f / 30f);
                var input = new object[] { actor.transform.forward * speedPerTick };
                Physics.SyncTransforms();

                int previous = up ? 0 : 6, held = -1;
                Vector3 anchor = default;
                for (float distance = 0f; distance < 5.5f; distance += speedPerTick)
                {
                    float z = up ? .72f + distance : 6.2f - distance;
                    float center = z + (up ? .18f : .28f);
                    int tread = Mathf.Clamp(Mathf.FloorToInt((center - first) / run) + 1, 0, 6);
                    actor.transform.position = origin + new Vector3(0f, .03f + rise * tread, z);
                    Vector3 eyes = head.position, root = actor.transform.position;
                    fit.Invoke(body, input);
                    Assert.That(head.position, Is.EqualTo(eyes));
                    Assert.That(actor.transform.position, Is.EqualTo(root));
                    if ((float)active.GetValue(body) > 0f)
                    {
                        int foot = (int)side.GetValue(body);
                        Vector3 toe = (Vector3)toeField.GetValue(plants.GetValue(foot));
                        int landing = Mathf.RoundToInt((toe.y - origin.y) / rise);
                        Assert.That((up ? 1 : -1) * (landing - previous), Is.InRange(0, 1),
                            $"Skipped a tread near z={z} ({previous} to {landing})");
                        if (foot == held)
                            Assert.That(Vector3.Distance(anchor, toe), Is.LessThan(.002f), "Moved stance anchor");
                        previous = landing;
                        held = foot;
                        anchor = toe;
                        boots.BakeMesh(baked);
                        baked.GetVertices(vertices);
                        for (int j = 0; j < 2; j++)
                        {
                            Vector3 point = boots.transform.TransformPoint(vertices[tips[j]]);
                            Assert.That(Physics.Raycast(point + Vector3.up, Vector3.down, out var hit, 2f, 1 << level), Is.True);
                            bool contact = Mathf.Abs(point.y - hit.point.y) <= .010f;
                            if (down[j] && contact)
                                Assert.That(Vector3.ProjectOnPlane(point - last[j], Vector3.up).magnitude,
                                    Is.LessThanOrEqualTo(.040f), $"Sliding toe {j} near z={z}");
                            last[j] = point;
                            down[j] = contact;
                        }
                    }
                    restore.Invoke(body, null);
                }
                Assert.That(previous, Is.EqualTo(up ? 6 : 0));
            }
            finally
            {
                Object.DestroyImmediate(actor);
                Object.DestroyImmediate(course);
                Object.DestroyImmediate(baked);
            }
        }
    }
}
