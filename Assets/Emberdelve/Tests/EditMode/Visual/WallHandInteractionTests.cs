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
    public sealed class WallHandInteractionTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const float Step = 1f / 60f;
        private GameObject actor, wall;
        private BoxCollider surface;
        private PlayerAvatar avatar;
        private RemoteWeaponPresentation pose;
        private Animator animator;
        private CharacterClassData hero;
        private WeaponData rapier, shield;
        private MethodInfo undo, move;
        private Vector3 origin;
        private int level;

        private void Spawn(string name)
        {
            origin = Vector3.up * 100f;
            level = LayerMask.NameToLayer("Emv_Level");
            actor = new GameObject("Hand contact " + name);
            actor.transform.position = origin;
            wall = new GameObject("Wall") { layer = level };
            wall.transform.position = origin + new Vector3(0f, 1.4f, 2.1f);
            surface = wall.AddComponent<BoxCollider>();
            surface.size = new Vector3(5f, 2.8f, .20f);
            var ground = new GameObject("Floor") { layer = level };
            ground.transform.SetParent(wall.transform, true);
            ground.transform.position = origin - Vector3.up * .5f;
            ground.AddComponent<BoxCollider>().size = new Vector3(10f, 1f, 10f);
            hero = AssetDatabase.LoadAssetAtPath<CharacterClassData>($"Assets/Emberdelve/Data/Class_{name}.asset");
            rapier = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_EmberRapier.asset");
            shield = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_EmberbulwarkShield.asset");
            var rig = actor.AddComponent<PlayerRig>();
            rig.AssignParty(0, false);
            var motor = actor.GetComponent<PlayerMovement>();
            typeof(PlayerMovement).GetField("controller", Private).SetValue(motor, actor.GetComponent<CharacterController>());
            typeof(PlayerRig).GetField("movement", Private).SetValue(rig, motor);
            typeof(PlayerRig).GetField("_class", Private).SetValue(rig, hero);
            motor.ApplyClass(hero, 1 << level);
            PlayerAvatar.Bind(rig);
            pose = actor.GetComponent<RemoteWeaponPresentation>();
            pose.PresentObserverStance(false);
            avatar = actor.GetComponent<PlayerAvatar>();
            animator = actor.transform.Find("ClassAvatar").GetComponentInChildren<Animator>();
            animator.Rebind();
            animator.Update(0f);
            undo = pose.GetType().GetMethod("Update", Private);
            move = typeof(PlayerAvatar).GetMethod("PoseGroundMovement", Private);
            Physics.SyncTransforms();
        }

        [TearDown]
        public void RemoveActors()
        {
            if (actor) Object.DestroyImmediate(actor);
            if (wall) Object.DestroyImmediate(wall);
        }

        private float Read(string key) => (float)pose.GetType().GetField(key, Private).GetValue(pose);
        private Transform Bone(HumanBodyBones which) => animator.GetBoneTransform(which);
        private void StepTo(float distance, bool withShield = false, bool guard = false, WeaponData other = null, float lateral = 0f)
        {
            Vector3 p = origin + Vector3.right * lateral + Vector3.forward * (2f - distance);
            Vector3 delta = p - actor.transform.position;
            actor.transform.position = p;
            undo.Invoke(pose, null);
            animator.Update(Step);
            var frame = new SwingFrame(p + Vector3.up * hero.standEyeHeight, Quaternion.identity);
            avatar.PresentCombat((other ? other : rapier).weaponId, withShield ? shield.weaponId : "",
                "", guard, false, 0f, default, frame);
            move.Invoke(avatar, new object[] { delta, Step });
            pose.PoseNow(Step);
            Assert.That(actor.transform.position, Is.EqualTo(p), "Cosmetic IK moved the motor");
        }

        private void Hold(float distance, bool withShield = false, bool guard = false, WeaponData other = null)
        {
            for (int i = 0; i < 32; i++) StepTo(distance, withShield, guard, other);
        }

        private Vector3 PalmSide()
        {
            Vector3 across = Bone(HumanBodyBones.LeftIndexProximal).position - Bone(HumanBodyBones.LeftLittleProximal).position;
            Vector3 along = Bone(HumanBodyBones.LeftMiddleProximal).position - Bone(HumanBodyBones.LeftHand).position;
            return Vector3.Cross(across, along).normalized;
        }

        // Test the rendered model, not just the weapon's nominal data length.
        private float Nearest(string part)
        {
            var item = actor.transform.Find(part);
            Assert.That(item, Is.Not.Null);
            float margin = float.PositiveInfinity;
            Vector3 plane = wall.transform.position - wall.transform.forward * .1f;
            foreach (var filter in item.GetComponentsInChildren<MeshFilter>())
            {
                if (!filter.sharedMesh || !filter.sharedMesh.isReadable) continue;
                Matrix4x4 toWorld = filter.transform.localToWorldMatrix;
                foreach (Vector3 v in filter.sharedMesh.vertices)
                    margin = Mathf.Min(margin, Vector3.Dot(plane - toWorld.MultiplyPoint3x4(v), wall.transform.forward));
            }
            Assert.That(float.IsInfinity(margin), Is.False);
            return margin;
        }

        // Independently bake the final pose. A bone close to a wall does not
        // prove that any part of the worn palm actually touches its surface.
        private float WornPalmGap()
        {
            var wrist = Bone(HumanBodyBones.LeftHand);
            Vector3 axis = Bone(HumanBodyBones.LeftMiddleProximal).position - wrist.position;
            Vector3 across = Bone(HumanBodyBones.LeftIndexProximal).position - Bone(HumanBodyBones.LeftLittleProximal).position;
            Vector3 plane = wall.transform.position - wall.transform.forward * .1f;
            float gap = float.PositiveInfinity;
            float[] fingerGap = new float[5];
            for (int i = 0; i < 5; i++) fingerGap[i] = float.PositiveInfinity;
            var baked = new Mesh();
            try
            {
                foreach (var skin in animator.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!skin.enabled || !skin.sharedMesh || System.Array.IndexOf(skin.bones, wrist) < 0) continue;
                    skin.BakeMesh(baked, true);
                    var frame = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
                    var vertices = baked.vertices;
                    var bones = skin.bones;
                    if (!skin.sharedMesh.isReadable) continue;
                    var weights = skin.sharedMesh.boneWeights;
                    var digitOf = new int[bones.Length];
                    for (int i = 0; i < bones.Length; i++)
                    {
                        digitOf[i] = -1;
                        if (!bones[i]) continue;
                        for (int digit = 0; digit < 5; digit++)
                        {
                            var proximal = Bone(HumanBodyBones.LeftThumbProximal + 3 * digit);
                            if (proximal && bones[i].IsChildOf(proximal)) digitOf[i] = digit;
                        }
                    }
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        Vector3 point = frame.MultiplyPoint3x4(vertices[i]);
                        if (i < weights.Length)
                        {
                            int bone = weights[i].boneIndex0;
                            int digit = bone < digitOf.Length ? digitOf[bone] : -1;
                            if (digit >= 0)
                                fingerGap[digit] = Mathf.Min(fingerGap[digit], Vector3.Dot(plane - point, wall.transform.forward));
                        }
                        Vector3 delta = point - wrist.position;
                        float t = Vector3.Dot(delta, axis) / axis.sqrMagnitude;
                        if (t < .20f || t > .96f || Mathf.Abs(Vector3.Dot(delta, across)) > .48f * across.sqrMagnitude) continue;
                        if (delta.sqrMagnitude > .018f) continue;
                        gap = Mathf.Min(gap, Vector3.Dot(plane - point, wall.transform.forward));
                    }
                }
            }
            finally { Object.DestroyImmediate(baked); }
            Assert.That(float.IsInfinity(gap), Is.False, "No worn vertices in the centre of the palm");
            for (int digit = 0; digit < 5; digit++)
            {
                string joint = (HumanBodyBones.LeftThumbProximal + 3 * digit).ToString();
                Assert.That(float.IsInfinity(fingerGap[digit]), Is.False, "No readable worn vertices for " + joint);
                Assert.That(fingerGap[digit], Is.GreaterThanOrEqualTo(-.003f), joint + " penetrates the wall");
            }
            return gap;
        }

        [TestCase("Warrior")]
        [TestCase("Archer")]
        public void ReachHoldAndReleaseKeepBothArmLengths(string name)
        {
            Spawn(name);
            Hold(1.6f);
            var wrist = Bone(HumanBodyBones.LeftHand);
            var upper = Bone(HumanBodyBones.LeftUpperArm);
            var elbow = Bone(HumanBodyBones.LeftLowerArm);
            float arm = Vector3.Distance(upper.position, elbow.position);
            float forearm = Vector3.Distance(elbow.position, wrist.position);
            Assert.That(Read("_wallPalm"), Is.Zero);
            for (int i = 1; i <= 75; i++)
            {
                StepTo(Mathf.SmoothStep(1.6f, .35f, i / 75f));
                if (i % 5 == 0) Assert.That(Nearest("RemoteMainHand"), Is.GreaterThan(-.003f), "Frame " + i);
            }
            Hold(.35f);
            Assert.That(Read("_wallPalm"), Is.GreaterThan(.98f));
            Assert.That(Vector3.Dot(PalmSide(), Vector3.forward), Is.GreaterThan(.96f));
            Assert.That(2f - wrist.position.z, Is.InRange(.012f, .061f));
            Assert.That(WornPalmGap(), Is.InRange(-.003f, .005f), "Worn palm penetrates or floats");
            Assert.That(Nearest("RemoteMainHand"), Is.GreaterThan(.002f));
            Assert.That(Vector3.Distance(upper.position, elbow.position), Is.EqualTo(arm).Within(.0005f));
            Assert.That(Vector3.Distance(elbow.position, wrist.position), Is.EqualTo(forearm).Within(.0005f));
            Vector3 rest = wrist.position;
            for (int i = 0; i < 15; i++)
            {
                StepTo(.35f);
                Assert.That(Vector3.Distance(rest, wrist.position), Is.LessThan(.004f), "Sliding wrist");
            }
            for (int i = 1; i <= 60; i++) StepTo(Mathf.SmoothStep(.35f, 1.6f, i / 60f));
            Hold(1.6f);
            Assert.That(Read("_yieldBlade"), Is.Zero);
            Assert.That(Read("_wallPalm"), Is.Zero);
        }

        [TestCase("Warrior")]
        [TestCase("Archer")]
        public void FingersClearTheWallThroughoutApproachAndRetreat(string name)
        {
            Spawn(name);
            Hold(1.6f);
            for (int i = 0; i <= 144; i++)
            {
                float distance = Mathf.SmoothStep(.38f, 1.6f, Mathf.Abs(i - 72) / 72f);
                StepTo(distance);
                if (Read("_wallPalm") > 0f)
                    Assert.That(WornPalmGap(), Is.GreaterThanOrEqualTo(-.003f), "Frame " + i);
            }
            Assert.That(Read("_wallPalm"), Is.Zero);
        }

        [Test]
        public void CrossingADoorJambReleasesTheWholeGripWithoutSnapping()
        {
            Spawn("Warrior");
            surface.center = Vector3.left * 2.5f;
            Physics.SyncTransforms();
            for (int i = 0; i < 32; i++) StepTo(.38f, lateral: -1.55f);
            Assert.That(Read("_wallPalm"), Is.GreaterThan(.98f));
            var wrist = Bone(HumanBodyBones.RightHand);
            var head = Bone(HumanBodyBones.Head);
            Vector3 last = wrist.position - head.position;
            for (int i = 1; i <= 135; i++)
            {
                StepTo(.38f, lateral: Mathf.SmoothStep(-1.55f, .63f, i / 111f));
                Vector3 current = wrist.position - head.position;
                Assert.That(Vector3.Distance(last, current), Is.LessThan(.06f), "Right wrist frame " + i);
                last = current;
                var tip = Bone(HumanBodyBones.LeftIndexDistal).position;
                if (tip.x <= 0f) Assert.That(tip.z, Is.LessThanOrEqualTo(2.003f), "Jamb frame " + i);
            }
            Assert.That(Read("_wallPalm"), Is.Zero);
            Assert.That(Read("_yieldBlade"), Is.Zero);
        }

        [Test]
        public void ShieldBlockReturnsTheCarriedRapierWithoutThrowingTheElbowBack()
        {
            Spawn("Warrior");
            Hold(.42f, true);
            var hand = Bone(HumanBodyBones.RightHand);
            var elbow = Bone(HumanBodyBones.RightLowerArm);
            var head = Bone(HumanBodyBones.Head);
            Vector3 lastHand = hand.position - head.position;
            Vector3 lastElbow = elbow.position - head.position;
            for (int i = 0; i < 66; i++)
            {
                StepTo(.42f, true, i < 33);
                Vector3 nextHand = hand.position - head.position;
                Vector3 nextElbow = elbow.position - head.position;
                Assert.That(Vector3.Distance(nextHand, lastHand), Is.LessThan(.06f), "Right wrist frame " + i);
                Assert.That(Vector3.Distance(nextElbow, lastElbow), Is.LessThan(.06f), "Right elbow frame " + i);
                lastHand = nextHand;
                lastElbow = nextElbow;
            }
            Assert.That(Nearest("RemoteMainHand"), Is.GreaterThan(.002f));
        }

        [Test]
        public void BlockingAgainAwayFromTheWallDoesNotReplayThePreviousBladeCorrection()
        {
            Spawn("Warrior");
            Hold(.42f, true);
            Assert.That(Read("_yieldBlade"), Is.GreaterThan(.98f));
            Hold(.42f, true, true);
            for (int i = 1; i <= 69; i++) StepTo(Mathf.SmoothStep(.42f, 1.8f, i / 69f), true, true);
            Hold(1.8f, true);
            Assert.That(Read("_yieldBlade"), Is.Zero);

            var head = Bone(HumanBodyBones.Head);
            var hand = Bone(HumanBodyBones.RightHand);
            var hilt = actor.transform.Find("RemoteMainHand");
            Vector3 readyHand = hand.position - head.position;
            Vector3 readyBlade = hilt.up;
            for (int i = 0; i < 13; i++)
            {
                StepTo(1.8f, true, true);
                Assert.That(Vector3.Distance(hand.position - head.position, readyHand),
                    Is.LessThanOrEqualTo(.005f), "Free wrist frame " + i);
                Assert.That(Vector3.Angle(hilt.up, readyBlade), Is.LessThanOrEqualTo(2f), "Blade frame " + i);
            }
        }

        [Test]
        public void CorrectingACarriedBladePreservesTheLocalGripAndEyes()
        {
            Spawn("Warrior");
            surface.enabled = false;
            Hold(.35f);
            var grip = actor.transform.Find("RemoteMainHand");
            var wrist = Bone(HumanBodyBones.RightHand);
            var head = Bone(HumanBodyBones.Head);
            Vector3 eyes = head.position;
            Vector3 point = wrist.InverseTransformPoint(grip.position);
            Quaternion turn = Quaternion.Inverse(wrist.rotation) * grip.rotation;
            surface.enabled = true;
            Physics.SyncTransforms();
            var solve = pose.GetType().GetMethod("PoseWallHands", Private);
            pose.GetType().GetField("_poseDt", Private).SetValue(pose, float.PositiveInfinity);
            solve.Invoke(pose, null);
            Assert.That(Read("_yieldBlade"), Is.GreaterThan(.5f));
            Assert.That(Vector3.Distance(point, wrist.InverseTransformPoint(grip.position)), Is.LessThan(.0001f));
            Assert.That(Quaternion.Angle(turn, Quaternion.Inverse(wrist.rotation) * grip.rotation), Is.LessThan(.1f));
            Assert.That(head.position, Is.EqualTo(eyes));
            Assert.That(Nearest("RemoteMainHand"), Is.GreaterThan(.002f));
        }

        [Test]
        public void OnlySolidLevelSurfacesAcceptThePalm()
        {
            Spawn("Warrior");
            surface.isTrigger = true;
            Physics.SyncTransforms();
            Hold(.35f);
            Assert.That(Read("_wallPalm"), Is.Zero);
            Assert.That(Read("_yieldBlade"), Is.Zero);
            surface.isTrigger = false;
            wall.layer = 0;
            Physics.SyncTransforms();
            Hold(.35f);
            Assert.That(Read("_wallPalm"), Is.Zero);
            wall.layer = level;
            wall.transform.rotation = Quaternion.Euler(0, -12, 0);
            Physics.SyncTransforms();
            Hold(.35f);
            Assert.That(Vector3.Dot(PalmSide(), wall.transform.forward), Is.GreaterThan(.95f));
            Assert.That(WornPalmGap(), Is.InRange(-.003f, .005f));
            Assert.That(Nearest("RemoteMainHand"), Is.GreaterThan(-.003f));
            surface.enabled = false;
            StepTo(.35f);
            Assert.That(Read("_wallPalm"), Is.InRange(.6f, .99f), "Abrupt release");
            Hold(.35f);
            Assert.That(Read("_wallPalm"), Is.Zero);
            Assert.That(Read("_yieldBlade"), Is.Zero);
        }

        [Test]
        public void ShieldAndCombatRetainExclusiveControlOfTheirHands()
        {
            Spawn("Warrior");
            Hold(.35f);
            Assert.That(Read("_wallPalm"), Is.GreaterThan(.98f));
            Hold(.35f, true);
            Assert.That(pose.HoldsShield, Is.True);
            Assert.That(Read("_wallPalm"), Is.Zero);
            Assert.That(Nearest("RemoteOffHand"), Is.GreaterThan(-.003f));
            Hold(.35f, true, true);
            Assert.That(Read("_yieldBlade"), Is.Zero);
            Assert.That(Read("_wallPalm"), Is.Zero);
            var great = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_TwoHandedSword.asset");
            Assert.That(great, Is.Not.Null);
            Hold(.35f, other: great);
            Assert.That(Read("_yieldBlade"), Is.Zero);
            Assert.That(Read("_wallPalm"), Is.Zero);
        }
    }
}
