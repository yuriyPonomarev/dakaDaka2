using System.Reflection;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Movement;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.Tests.Visual
{
    public sealed class StationaryTurnTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [TestCase("Warrior",  1)]
        [TestCase("Warrior", -1)]
        [TestCase("Archer",  1)]
        [TestCase("Archer", -1)]
        public void AimTurnsImmediatelyAsTheArmedFeetAlternateSupport(string className, int sign)
        {
            var carrier = new GameObject(className + " turn");
            var baked = new Mesh();
            try
            {
                var rig = carrier.AddComponent<PlayerRig>();
                rig.AssignParty(0, false); // no owner input device: observe the world root
                var movement = carrier.GetComponent<PlayerMovement>();
                var look = carrier.GetComponent<PlayerLook>();
                var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>($"Assets/Emberdelve/Data/Class_{className}.asset");
                typeof(PlayerMovement).GetField("controller", Private).SetValue(movement, carrier.GetComponent<CharacterController>());
                typeof(PlayerRig).GetField("movement", Private).SetValue(rig, movement);
                typeof(PlayerRig).GetField("_class", Private).SetValue(rig, data);
                movement.ApplyClass(data, Physics.AllLayers);
                PlayerAvatar.Bind(rig);
                var avatar = carrier.GetComponent<PlayerAvatar>();
                var body = carrier.GetComponent<RemoteWeaponPresentation>();
                var animator = carrier.transform.Find("ClassAvatar").GetComponentInChildren<Animator>();
                animator.Rebind();
                animator.Update(0f);
                var finalBody = typeof(RemoteWeaponPresentation).GetMethod("PoseLateFrame", Private);
                var move = typeof(PlayerAvatar).GetMethod("PoseGroundMovement", Private);
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", Private);
                string weapon = className == "Warrior" ? "arming_sword" : "hollow_bow";
                string off = className == "Warrior" ? "emberbulwark_shield" : "";
                Transform[] feet = {animator.GetBoneTransform(HumanBodyBones.RightFoot), animator.GetBoneTransform(HumanBodyBones.LeftFoot)};
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                var spine = animator.GetBoneTransform(HumanBodyBones.Spine);
                float maxSpineStretch = 0f;
                var shoes = System.Array.Find(animator.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                    part => part.name == (className == "Warrior" ? "BootsLeather" : "BootsSoft"));
                Assert.That(shoes, Is.Not.Null);
                var rest = shoes.sharedMesh.vertices;
                var points = new System.Collections.Generic.List<Vector3>(rest.Length);
                var chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                float maxUpperStretch = 0f;
                const float dt = 1f / 30f, initial = 353f;
                for (int k = 0; k < 18; k++) Tick(initial, Vector3.zero);
                Vector3[] start = {feet[0].position, feet[1].position};
                for (int k = 1; k <= 30; k++) Tick(initial + sign * .5f * k, Vector3.zero);
                for (int i = 0; i < 2; i++)
                    Assert.That(Planar(feet[i].position - start[i]), Is.LessThan(.035f), "Small accumulated aim must not drag either planted boot");
                int first = sign > 0 ? 0 : 1;
                Vector3[] previous = {feet[0].position, feet[1].position};
                int[] supported = new int[2];
                int firstFrame = -1, secondFrame = -1;
                for (int k = 1; k <= 45; k++)
                {
                    float yaw = initial + sign * (15f + Mathf.Min(75f, k * 5f));
                    Tick(yaw, Vector3.zero);
                    Assert.That(Mathf.Abs(Mathf.DeltaAngle(carrier.transform.eulerAngles.y, yaw)), Is.LessThan(.02f));
                    shoes.BakeMesh(baked);
                    baked.GetVertices(points);
                    float leftSole = float.PositiveInfinity, rightSole = float.PositiveInfinity;
                    var shoeMatrix = shoes.localToWorldMatrix;
                    for (int v = 0; v < points.Count; v++)
                    {
                        float y = shoeMatrix.MultiplyPoint3x4(points[v]).y;
                        if (rest[v].x > 0f) rightSole = Mathf.Min(rightSole, y);
                        else leftSole = Mathf.Min(leftSole, y);
                    }
                    Assert.That(Mathf.Min(leftSole, rightSole), Is.InRange(-.01f, .01f),
                        $"The planted boot must hold the plate during transfer at tick {k}: L={leftSole:F4}, R={rightSole:F4}");
                    for (int swing = 0; swing < 2; swing++)
                    {
                        int support = 1 - swing;
                        if (feet[swing].position.y - feet[support].position.y > .035f &&
                            Planar(feet[support].position - previous[support]) < .008f)
                        {
                            supported[swing]++;
                            if (swing == first && firstFrame < 0) firstFrame = k;
                            if (swing != first && secondFrame < 0) secondFrame = k;
                        }
                    }
                    previous[0] = feet[0].position;
                    previous[1] = feet[1].position;
                }
                Assert.That(Mathf.Min(supported[0], supported[1]), Is.GreaterThanOrEqualTo(3), "Each foot must support a distinct phase while the other rises");
                Assert.That(firstFrame, Is.LessThan(secondFrame), "The outward foot should open before the opposite foot collects");
                for (int i = 0; i < 2; i++)
                    Assert.That(Planar(feet[i].position - start[i]), Is.GreaterThan(.07f), "Both shoes must reach the new stance");
                for (int k = 0; k < 8; k++) Tick(initial + sign * 90f, Vector3.zero);
                for (int i = 0; i < 2; i++)
                    Assert.That(Vector3.Distance(feet[i].position, previous[i]), Is.LessThan(.005f), "The finished turn must hold the plate");
                var step = carrier.transform.forward * .095f;
                for (int k = 0; k < 24; k++) Tick(initial + sign * 90f, step);
                Assert.That(Vector3.Dot(feet[0].position - previous[0], step.normalized), Is.GreaterThan(1.5f), "Starting W must release the stationary foot placement");

                Assert.That(maxSpineStretch, Is.LessThan(.001f), "Pivoting must retain the anatomical length from hips to lumbar spine");

                Assert.That(maxUpperStretch, Is.LessThan(.001f), "Pivoting must retain the complete upper spine link to the shoulders");

                void Tick(float yaw, Vector3 displacement)
                {
                    restore.Invoke(body, null);
                    carrier.transform.position += displacement;
                    look.ApplyAimPose(yaw, 0f);
                    animator.Update(dt);
                    var aim = new SwingFrame(carrier.transform.position + Vector3.up * 1.65f, carrier.transform.rotation);
                    avatar.PresentCombat(weapon, off, "", false, false, 0f, default, aim, bot:true);
                    move.Invoke(avatar, new object[] {displacement, dt});
                    float upperLength = Vector3.Distance(chest.position, chest.parent.position);
                    float lumbarLength = Vector3.Distance(hips.position, spine.position);
                    finalBody.Invoke(body, new object[] {dt});
                    maxUpperStretch = Mathf.Max(maxUpperStretch, Mathf.Abs(Vector3.Distance(chest.position, chest.parent.position) - upperLength));
                    maxSpineStretch = Mathf.Max(maxSpineStretch, Mathf.Abs(Vector3.Distance(hips.position, spine.position) - lumbarLength));
                }
            }
            finally { Object.DestroyImmediate(baked); Object.DestroyImmediate(carrier); }
        }

        private static float Planar(Vector3 move) => Mathf.Sqrt(move.x * move.x + move.z * move.z);
    }
}
