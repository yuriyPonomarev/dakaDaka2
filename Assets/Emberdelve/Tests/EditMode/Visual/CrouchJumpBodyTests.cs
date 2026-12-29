using LaunchMode = Emberdelve.Components.LaunchMode;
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
    public sealed class CrouchJumpBodyTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [TestCase("Warrior")]
        [TestCase("Archer")]
        public void ReplicaFindsTheRaidPlateThroughoutAnInterpolatedJump(string hero)
        {
            var previousRole = Emberdelve.Core.PlayerView.SceneMode;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var actor = new GameObject(hero + " interpolated replica");
            try
            {
                Emberdelve.Core.PlayerView.PreviewMode = LaunchMode.Client;
                floor.layer = LayerMask.NameToLayer(Emberdelve.Core.GameConfig.LevelLayerName);
                floor.transform.localScale = new Vector3(6f, 1f, 8f);
                floor.transform.position = Vector3.down * .5f;
                var config = AssetDatabase.LoadAssetAtPath<Emberdelve.Core.GameConfig>("Assets/Emberdelve/Data/EmberdelveGameConfig.asset");
                var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>($"Assets/Emberdelve/Data/Class_{hero}.asset");
                var rig = actor.AddComponent<PlayerRig>();
                // The preview represents the remote player before initialization.
                rig.AssignParty(0, false);
                rig.InitializeReplicatedClass(data, config);
                Assert.That(BodyFirstPersonView.ShowsBody(rig), Is.True, "The observer must present the remote body");
                var motor = rig.Movement;
                motor.ExternalDriven = true;
                actor.GetComponent<CharacterController>().enabled = false;
                Assert.That(motor.GroundMask.value, Is.Zero, "A replica does not receive owner movement parameters");
                var body = actor.GetComponent<RemoteWeaponPresentation>();
                body.PresentObserverStance(false);
                var anim = actor.transform.Find("ClassAvatar").GetComponentInChildren<Animator>();
                anim.Rebind(); anim.Update(0f);
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", Private);
                var late = typeof(RemoteWeaponPresentation).GetMethod("PoseLateFrame", Private);
                var hip = anim.GetBoneTransform(HumanBodyBones.Hips);
                var shoe = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
                Transform level = floor.transform;
                bool Jump() => (bool)typeof(RemoteWeaponPresentation).GetField("_jumpPose", Private).GetValue(body);
                float Landing() => (float)typeof(RemoteWeaponPresentation).GetField("_landingTime", Private).GetValue(body);
                void At(float z, float y, float dt = 1f/30f)
                {
                    restore.Invoke(body, null);
                    actor.transform.position = new Vector3(0f, y, z);
                    Physics.SyncTransforms();
                    anim.Update(dt);
                    late.Invoke(body, new object[] { dt });
                }
                // Root Y and sample times of real independent observer Warrior 074800-006,
                // frames 116..157. The owner's controller and jump input are absent here.
                float[] heights = {
                    0.03000f, 0.03000f, 0.11557f, 0.27480f, 0.34217f, 0.54637f, 0.64234f,
                    0.72080f, 0.78946f, 0.83609f, 0.86760f, 0.87966f, 0.86202f, 0.85014f,
                    0.79805f, 0.70210f, 0.64242f, 0.55423f, 0.48840f, 0.39465f, 0.29406f,
                    0.20617f, 0.15337f, 0.11300f, 0.08857f, 0.06903f, 0.05678f, 0.04902f,
                    0.04280f, 0.03912f, 0.03617f, 0.03474f, 0.03474f, 0.03474f, 0.03474f,
                    0.03474f, 0.03474f, 0.03474f, 0.03474f, 0.03474f, 0.03474f, 0.03474f
                 };
                float[] times = {
                    3.86844f, 3.90518f, 3.93468f, 3.96681f, 4.00024f, 4.03587f, 4.06677f,
                    4.10243f, 4.13703f, 4.16907f, 4.20322f, 4.23412f, 4.26743f, 4.30470f,
                    4.33582f, 4.36983f, 4.40590f, 4.43491f, 4.46680f, 4.50430f, 4.53513f,
                    4.56967f, 4.60032f, 4.63576f, 4.66888f, 4.70459f, 4.73705f, 4.76984f,
                    4.80433f, 4.83467f, 4.86975f, 4.90427f, 4.93616f, 4.97129f, 5.00123f,
                    5.03646f, 5.07208f, 5.10269f, 5.13672f, 5.16964f, 5.20023f, 5.23612f
                 };
                for (int i=0; i<10; i++) At(0f, heights[0]);
                float restShoe = shoe.position.y - actor.transform.position.y;
                float standHip = hip.position.y - actor.transform.position.y;
                bool gathered = false, compressed = false;
                int airSamples = 0, landingSamples = 0;
                for (int i=1;i<heights.Length;i++)
                {
                    At(0f, heights[i], times[i] - times[i-1]);
                    if (Jump()) airSamples++;
                    if (Landing() > 0f) landingSamples++;
                    if (heights[i] > .7f && Jump() && shoe.position.y - heights[i] > restShoe + .055f) gathered = true;
                    if (Landing() > 0f && heights[i] <= .055f && standHip - (hip.position.y - heights[i]) > .05f) compressed = true;
                }
                TestContext.WriteLine($"Observed {airSamples} jumping and {landingSamples} landing samples");
                Assert.That(gathered, Is.True, "Observed jump must gather a real boot above the rising replica root");
                Assert.That(compressed, Is.True, "Observed landing must receive weight after descending to the raid plate");
                for (int i=0;i<16;i++) At(0f,.03f);

                // On an incline and on a step the support surface rises along with the actor.
                level.rotation = Quaternion.Euler(-16f, 0f, 0f);
                for (int i=0;i<16;i++)
                {
                    float z=i*.11f;
                    Vector3 up=level.up;
                    Vector3 top=level.position+up*.5f;
                    float surface=top.y-(z-top.z)*up.z/up.y;
                    At(z,surface+.03f);
                    Assert.That(Jump(), Is.False, "A supported slope is not a takeoff");
                }
                level.rotation=Quaternion.identity;
                level.position=new Vector3(0f,-.5f,0f);
                At(0f,.03f);
                level.position+=Vector3.up*.23f;
                At(.10f,.26f);
                Assert.That(Jump(),Is.False,"A supported step must not trigger the jump pose");
                // Floor transfer is a discontinuity; merely descending from a ledge
                // also has no upward launch to present.
                At(0f,2.4f);
                Assert.That(Jump(),Is.False,"Floor relocation must clear the launch");
                for (int i=1;i<=12;i++)
                {
                    At(0f,Mathf.Max(.26f,2.4f-i*.2f));
                    Assert.That(Jump(),Is.False,"A descending-only path must not invent a takeoff");
                }
            }
            finally
            {
                Object.DestroyImmediate(actor);
                Object.DestroyImmediate(floor);
                Emberdelve.Core.PlayerView.PreviewMode = previousRole;
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void GreatGuardTransfersWeightAboveTheFloor(bool low)
        {
            const string hero = "Warrior", weapon = "TwoHandedSword";
            var actor = new GameObject("Guard foot contact");
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mesh = new Mesh();
            try
            {
                floor.transform.localScale = new Vector3(5f, 1f, 5f);
                floor.transform.position = Vector3.down * .5f;
                actor.transform.position = Vector3.up * .015f;
                var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>($"Assets/Emberdelve/Data/Class_{hero}.asset");
                var main = AssetDatabase.LoadAssetAtPath<WeaponData>($"Assets/Emberdelve/Data/Weapon_{weapon}.asset");
                var rig = actor.AddComponent<PlayerRig>();
                rig.AssignParty(0, false);
                var motor = actor.GetComponent<PlayerMovement>();
                var cc = actor.GetComponent<CharacterController>();
                typeof(PlayerMovement).GetField("controller", Private).SetValue(motor, cc);
                typeof(PlayerRig).GetField("movement", Private).SetValue(rig, motor);
                typeof(PlayerRig).GetField("_class", Private).SetValue(rig, data);
                motor.ApplyClass(data, Physics.AllLayers);
                PlayerAvatar.Bind(rig);
                var avatar = actor.GetComponent<PlayerAvatar>();
                var body = actor.GetComponent<RemoteWeaponPresentation>();
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", Private);
                var late = typeof(RemoteWeaponPresentation).GetMethod("PoseLateFrame", Private);
                var model = actor.transform.Find("ClassAvatar");
                var anim = model.GetComponentInChildren<Animator>();
                anim.Rebind();
                anim.Update(0f);
                var shoes = System.Array.Find(anim.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                    part => part.name == "BootsLeather");
                var rest = shoes.sharedMesh.vertices;
                var points = new System.Collections.Generic.List<Vector3>(rest.Length);
                var last = new Vector3[2];
                var previous = new float[2];
                var lifted = new bool[2];
                Physics.SyncTransforms();
                motor.SetCrouched(low);
                for (int tick = -32; tick < 42; ++tick)
                {
                    restore.Invoke(body, null);
                    anim.Update(1f / 30f);
                    float height = low ? data.crouchEyeHeight : data.standEyeHeight;
                    var frame = new SwingFrame(actor.transform.position + Vector3.up * height, actor.transform.rotation);
                    avatar.PresentCombat(main.weaponId, "", "", tick >= 0 && tick < 21, false, 0f, default, frame, bot: true);
                    late.Invoke(body, new object[] { 1f / 30f });
                    if (tick < -1) continue;
                    shoes.BakeMesh(mesh);
                    mesh.GetVertices(points);
                    float support = float.PositiveInfinity;
                    for (int side = 0; side < 2; side++)
                    {
                        float gap = float.PositiveInfinity;
                        for (int i = 0; i < points.Count; i++)
                            if ((rest[i].x > 0f ? 0 : 1) == side)
                                gap = Mathf.Min(gap, shoes.transform.TransformPoint(points[i]).y);
                        Assert.That(gap, Is.GreaterThan(-.005f), $"Boot {side} under floor at {tick}");
                        support = Mathf.Min(support, gap);
                        lifted[side] |= gap > .014f;
                        Vector3 ankle = anim.GetBoneTransform(side == 0 ? HumanBodyBones.RightFoot : HumanBodyBones.LeftFoot).position;
                        if (low && tick >= 0 && gap < .009f && previous[side] < .009f)
                            Assert.That(Vector3.ProjectOnPlane(ankle - last[side], Vector3.up).magnitude, Is.LessThan(.012f),
                                $"Loaded boot {side} moved at {tick}");
                        previous[side] = gap;
                        last[side] = ankle;
                    }
                    Assert.That(support, Is.LessThan(.012f), $"Both feet unloaded at {tick}");
                }
                Assert.That(lifted[0] && lifted[1], Is.True);
                if (low) return;

                float Sole(int side)
                {
                    shoes.BakeMesh(mesh);
                    mesh.GetVertices(points);
                    float gap = float.PositiveInfinity;
                    for (int i = 0; i < points.Count; i++)
                        if ((rest[i].x > 0f ? 0 : 1) == side)
                            gap = Mathf.Min(gap, shoes.transform.TransformPoint(points[i]).y);
                    return gap;
                }

                // Rewind both footprint headings in one sample as a new body
                // key can do. Only one sole may leave the plate at a time.
                var type = typeof(RemoteWeaponPresentation);
                var table = (BodySwordMotion.Tracker)type.GetField("_table", Private).GetValue(body);
                var key = table.LastPose;
                key.Body.FootTurnR = Quaternion.Euler(0f, 27f, 0f) * key.Body.FootTurnR;
                key.Body.FootTurnL = Quaternion.Euler(0f, -15f, 0f) * key.Body.FootTurnL;
                table.GetType().GetField("Shown", Private).SetValue(table, key);
                var state = table.GetType().GetProperty("State");
                var step = type.GetMethod("TransferGreatFeet", Private);
                Transform hip = anim.GetBoneTransform(HumanBodyBones.Hips);
                Transform right = anim.GetBoneTransform(HumanBodyBones.RightFoot);
                Vector3 pelvis = hip.position;
                Quaternion planted = right.rotation;
                state.SetValue(table, "great_riposte_cut back to ready");
                step.Invoke(body, new object[] { 1f / 30f });
                Assert.That(Quaternion.Angle(planted, right.rotation), Is.LessThan(1f), "Recovery replayed the foot turn");
                state.SetValue(table, "stand_equip");
                bool rightUp = false, leftUp = false;
                for (int i = 0; i < 13; i++)
                {
                    step.Invoke(body, new object[] { 1f / 30f });
                    float r = Sole(0), l = Sole(1);
                    Assert.That(Mathf.Min(r, l), Is.InRange(-.005f, .012f), $"Support during transfer {i}");
                    rightUp |= r > .015f;
                    leftUp |= l > .015f;
                }
                Assert.That(rightUp && leftUp, Is.True, "Both changes of direction require unloading");
                Assert.That(Quaternion.Angle(planted, right.rotation), Is.GreaterThan(15f));

                // A toe-down stride can be below the floor with the ankle
                // above it. Correct only the leg while retaining the shoe roll.
                right.rotation = Quaternion.AngleAxis(12f, actor.transform.right) * right.rotation;
                Quaternion pitched = right.rotation;
                Assert.That(Sole(0), Is.LessThan(-.005f), "The test must enter the floor");
                type.GetMethod("ClearGreatSole", Private).Invoke(body, new object[] { 0 });
                Assert.That(Sole(0), Is.GreaterThan(-.005f));
                Assert.That(Quaternion.Angle(pitched, right.rotation), Is.LessThan(.1f));
                Assert.That(Vector3.Distance(pelvis, hip.position), Is.LessThan(.0001f));
                // Translation must not pull the weight-bearing toe with it.
                state.SetValue(table, "ready");
                var walk = type.GetMethod("WalkGreatFeet", Private);
                Transform left = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
                Vector3 Toe(Transform foot, int side)
                {
                    var modelRig = (HumanJointRanges.Body)type.GetField("_anatomy", Private).GetValue(body);
                    var shoeRest = (Quaternion[])typeof(HumanJointRanges.Body).GetField("FootRest", Private).GetValue(modelRig);
                    Quaternion shoe = foot.rotation * Quaternion.Inverse(shoeRest[side]);
                    return foot.position + shoe * new Vector3(0f, -modelRig.RestAnkleHeight[side] - .004f, .21f);
                }
                Vector3 pinned = default;
                for (int i = 0; i < 5; i++)
                {
                    Vector3 delta = Vector3.forward * .075f;
                    actor.transform.position += delta;
                    walk.Invoke(body, new object[] { delta, 1f / 30f });
                    if (i == 0) pinned = Toe(left, 1);
                    Assert.That(Vector3.Distance(pinned, Toe(left, 1)), Is.LessThan(.008f), $"Propelled support toe {i}");
                }
                for (int i = 0; i < 4; i++)
                {
                    step.Invoke(body, new object[] { 1f / 30f });
                    Assert.That(Vector3.Distance(pinned, Toe(left, 1)), Is.LessThan(.008f), $"Stop dragged support toe {i}");
                }

                // Interrupt the first half of a lateral stop before the free
                // shoe touches down. This is the mirrored case (left planted).
                var resume = type.GetMethod("ResumeGreatSideStep", Private);
                var anchors = (Pose[])type.GetField("_shoeAnchor", Private).GetValue(body);
                anchors[1] = new Pose(left.position, left.rotation);
                type.GetField("_firstToLand", Private).SetValue(body, 0);
                type.GetField("_settleTime", Private).SetValue(body, .27f);
                type.GetField("_lateralNormal", Private).SetValue(body, Vector3.up);
                type.GetField("_lateralFloor", Private).SetValue(body, Vector3.zero);
                type.GetField("_entryDistance", Private).SetValue(body, float.PositiveInfinity);
                resume.Invoke(body, new object[] { false });
                type.GetField("_wasStrafing", Private).SetValue(body, true);
                for (int i = 0; i < 3; i++)
                {
                    actor.transform.position += Vector3.left * .035f;
                    Vector3 beforeHip = hip.position, free = right.position;
                    resume.Invoke(body, new object[] { true });
                    Assert.That(Vector3.Distance(pinned, Toe(left, 1)), Is.LessThan(.008f), $"Lateral support slid at {i}");
                    Assert.That(Sole(1), Is.InRange(-.005f, .012f));
                    Assert.That(hip.position, Is.EqualTo(beforeHip));
                    Assert.That(right.position, Is.EqualTo(free));
                }
                var rigBody = (HumanJointRanges.Body)type.GetField("_anatomy", Private).GetValue(body);
                type.GetField("_lateralFloor", Private).SetValue(body, right.position - Vector3.up * rigBody.RestAnkleHeight[0]);
                actor.transform.position += Vector3.left * .035f;
                Vector3 released = left.position;
                resume.Invoke(body, new object[] { true });
                Assert.That(left.position, Is.EqualTo(released), "New support must release the old toe");
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(actor);
                Object.DestroyImmediate(floor);
            }
        }

        [TestCase("Warrior", "TwoHandedSword", false)]
        [TestCase("Warrior", "TwoHandedSword", true)]
        [TestCase("Archer", "HollowBow", false)]
        [TestCase("Archer", "HollowBow", true)]
        public void CrouchedAimLowersTheSharedWeaponOnlyOnce(string hero, string weapon, bool guarding)
        {
            var actor = new GameObject(hero + " eye and grip");
            try
            {
                var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>($"Assets/Emberdelve/Data/Class_{hero}.asset");
                var main = AssetDatabase.LoadAssetAtPath<WeaponData>($"Assets/Emberdelve/Data/Weapon_{weapon}.asset");
                var rig = actor.AddComponent<PlayerRig>();
                rig.AssignParty(0, false);
                var motor = actor.GetComponent<PlayerMovement>();
                var cc = actor.GetComponent<CharacterController>();
                typeof(PlayerMovement).GetField("controller", Private).SetValue(motor, cc);
                typeof(PlayerRig).GetField("movement", Private).SetValue(rig, motor);
                typeof(PlayerRig).GetField("_class", Private).SetValue(rig, data);
                motor.ApplyClass(data, Physics.AllLayers);
                PlayerAvatar.Bind(rig);
                var avatar = actor.GetComponent<PlayerAvatar>();
                var body = actor.GetComponent<RemoteWeaponPresentation>();
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", Private);
                var late = typeof(RemoteWeaponPresentation).GetMethod("PoseLateFrame", Private);
                var model = actor.transform.Find("ClassAvatar");
                var anim = model.GetComponentInChildren<Animator>();
                anim.Rebind();
                anim.Update(0f);
                Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
                Assert.That(BodyFirstPersonView.EyeInHead(anim, model, data.standEyeHeight, out var inHead, out _), Is.True);
                float Tick(float height)
                {
                    restore.Invoke(body, null);
                    anim.Update(1f / 30f);
                    var frame = new SwingFrame(actor.transform.position + Vector3.up * height, actor.transform.rotation);
                    avatar.PresentCombat(main.weaponId, "", "", guarding, false, 0f, default, frame, bot: true);
                    late.Invoke(body, new object[] { 1f / 30f });
                    return (head.position + head.rotation * inHead).y;
                }
                float standing = 0f;
                for (int i = 0; i < 32; ++i) standing = Tick(data.standEyeHeight);
                Transform item = actor.transform.Find("RemoteMainHand");
                float gap = standing - item.position.y;
                float prior = standing;
                motor.SetCrouched(true);
                for (int i = 0; i < 20; ++i)
                {
                    float eyes = Tick(data.crouchEyeHeight);
                    Assert.That(Mathf.Abs(eyes - prior), Is.LessThan(.105f), "Abrupt descent at 30 Hz");
                    prior = eyes;
                }
                Assert.That(standing - prior, Is.GreaterThan(.34f));
                Assert.That(prior - item.position.y, Is.EqualTo(gap).Within(.075f),
                    "The pose and grip must travel together, including the raised ready carry");
            }
            finally { Object.DestroyImmediate(actor); }
        }

        [TestCase("Warrior", false)]
        [TestCase("Archer", false)]
        [TestCase("Warrior", true)]
        [TestCase("Archer", true)]
        public void EquippedBodyCrouchesPushesAndReceivesWeight(string hero, bool observer)
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var actor = new GameObject(hero + " posture");
            var baked = new Mesh();
            try
            {
                floor.transform.position = new Vector3(0, -.5f, 0);
                floor.transform.localScale = new Vector3(30, 1, 30);
                actor.transform.position = new Vector3(0, .015f, 0);
                var rig = actor.AddComponent<PlayerRig>();
                rig.AssignParty(0, false);
                var motor = actor.GetComponent<PlayerMovement>();
                var cc = actor.GetComponent<CharacterController>();
                var template = AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Emberdelve/Editor/PreviewFighter.prefab").GetComponent<CharacterController>();
                // A bare Unity controller has an 80 mm skin. The raid controller settles
                // 30 mm above the plate after walking, as it does in the owner recording.
                cc.skinWidth = template.skinWidth;
                cc.slopeLimit = template.slopeLimit;
                cc.stepOffset = template.stepOffset;
                var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>($"Assets/Emberdelve/Data/Class_{hero}.asset");
                typeof(PlayerMovement).GetField("controller", Private).SetValue(motor, cc);
                typeof(PlayerRig).GetField("movement", Private).SetValue(rig, motor);
                typeof(PlayerRig).GetField("_class", Private).SetValue(rig, data);
                motor.ApplyClass(data, Physics.AllLayers);
                var main = AssetDatabase.LoadAssetAtPath<ItemData>(
                    $"Assets/Emberdelve/Data/Item_{(hero == "Warrior" ? "ArmingSword" : "HollowBow")}Item.asset").grantedWeapon;
                var off = hero == "Warrior" ? AssetDatabase.LoadAssetAtPath<ItemData>(
                    "Assets/Emberdelve/Data/Item_EmberbulwarkShieldItem.asset").grantedWeapon : null;
                Assert.That(main.weaponId, Is.EqualTo(hero == "Warrior" ? "arming_sword" : "hollow_bow"));
                if (hero == "Warrior") Assert.That(off.weaponId, Is.EqualTo("emberbulwark_shield"));
                PlayerAvatar.Bind(rig);
                if (observer) { motor.enabled = false; cc.enabled = false; }
                Physics.SyncTransforms();
                var avatar = actor.GetComponent<PlayerAvatar>();
                var body = actor.GetComponent<RemoteWeaponPresentation>();
                var restore = typeof(RemoteWeaponPresentation).GetMethod("Update", Private);
                var later = typeof(RemoteWeaponPresentation).GetMethod("PoseLateFrame", Private);
                var move = typeof(PlayerAvatar).GetMethod("PoseGroundMovement", Private);
                var replicated = typeof(RemoteWeaponPresentation).GetMethod("PresentObserverStance");
                var anim = actor.transform.Find("ClassAvatar").GetComponentInChildren<Animator>();
                anim.Rebind(); anim.Update(0f);
                Transform hip = anim.GetBoneTransform(HumanBodyBones.Hips), head = anim.GetBoneTransform(HumanBodyBones.Head);
                Transform lumbar = anim.GetBoneTransform(HumanBodyBones.Spine);
                Transform left = anim.GetBoneTransform(HumanBodyBones.LeftHand), right = anim.GetBoneTransform(HumanBodyBones.RightHand);
                var shoes = System.Array.Find(anim.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                    part => part.name == (hero == "Warrior" ? "BootsLeather" : "BootsSoft"));
                var points = new System.Collections.Generic.List<Vector3>(shoes.sharedMesh.vertexCount);
                var rest = shoes.sharedMesh.vertices;
                const float dt = 1f/30f;
                void Tick(float dy, float dz = 0f)
                {
                    restore.Invoke(body, null);
                    Vector3 old = actor.transform.position;
                    Vector3 delta = new Vector3(0f, dy, dz);
                    if (observer)
                    {
                        Vector3 target = old + delta;
                        target.y = Mathf.Max(.015f, target.y);
                        actor.transform.position = target;
                    }
                    else cc.Move(delta);
                    Physics.SyncTransforms();
                    anim.Update(dt);
                    var aim = new SwingFrame(actor.transform.position + Vector3.up * 1.65f, actor.transform.rotation);
                    avatar.PresentCombat(main.weaponId, off != null ? off.weaponId : "", "", false, false, 0f, default, aim, bot:true);
                    Vector3 ground = actor.transform.position-old; ground.y = 0f;
                    move.Invoke(avatar, new object[] {ground, dt});
                    later.Invoke(body, new object[]{dt});
                }
                void Crouch(bool value)
                {
                    if (observer) replicated?.Invoke(body, new object[] {value});
                    else motor.SetCrouched(value);
                }
                // Track the same piece of rubber throughout a support interval.
                int[] heel = new int[2];
                float[] heelScore = { float.PositiveInfinity, float.PositiveInfinity };
                for (int i = 0; i < rest.Length; i++)
                {
                    int side = rest[i].x > 0f ? 0 : 1;
                    float score = rest[i].y + .33f * rest[i].z;
                    if (score < heelScore[side]) { heelScore[side] = score; heel[side] = i; }
                }
                Vector2 Soles()
                {
                    shoes.BakeMesh(baked); baked.GetVertices(points);
                    Vector2 low = new Vector2(float.PositiveInfinity,float.PositiveInfinity);
                    for (int i=0;i<points.Count;i++)
                    {
                        float y=shoes.transform.TransformPoint(points[i]).y;
                        if(rest[i].x>0f) low.x=Mathf.Min(low.x,y); else low.y=Mathf.Min(low.y,y);
                    }
                    return low;
                }
                Crouch(false);
                for(int i=0;i<16;i++) Tick(-.04f);
                float standHip=hip.position.y-actor.transform.position.y, standHead=head.position.y-actor.transform.position.y;
                float lumbarLength=Vector3.Distance(hip.position,lumbar.position);
                Transform held=actor.transform.Find("RemoteMainHand");
                Assert.That(held,Is.Not.Null);
                Vector3 rightGrip=held.InverseTransformPoint(right.position), leftGrip=held.InverseTransformPoint(left.position);
                Transform shield = actor.transform.Find("RemoteOffHand");
                var elbow = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                Vector3 shieldWrist = default, shieldElbow = default;
                if (hero == "Warrior")
                {
                    Assert.That(shield, Is.Not.Null);
                    shieldWrist = shield.InverseTransformPoint(left.position);
                    shieldElbow = shield.InverseTransformPoint(elbow.position);
                }
                void ShieldGrip(string phase)
                {
                    if (hero != "Warrior") return;
                    Assert.That(Vector3.Distance(shield.InverseTransformPoint(left.position), shieldWrist),
                        Is.LessThan(.012f), phase + " left wrist relative to shield");
                    Assert.That(Vector3.Distance(shield.InverseTransformPoint(elbow.position), shieldElbow),
                        Is.LessThan(.012f), phase + " left forearm relative to shield");
                }
                Crouch(true);
                for(int i=0;i<18;i++) Tick(-.04f);
                float crouchHip=hip.position.y-actor.transform.position.y;
                float fixedFloor = floor.GetComponent<Collider>().bounds.max.y;
                float crouchAbovePlate = hip.position.y - fixedFloor;
                Assert.That(standHip-crouchHip,Is.GreaterThan(.34f),"Held crouch must lower the pelvis on the same actor");
                Assert.That(standHead-(head.position.y-actor.transform.position.y),Is.EqualTo(standHip-crouchHip).Within(.02f));
                Assert.That(Vector3.Distance(held.InverseTransformPoint(right.position),rightGrip),Is.LessThan(.025f),"Right grip follows lowered shoulders");
                Assert.That(Vector3.Distance(held.InverseTransformPoint(left.position),leftGrip),Is.LessThan(.025f),"Left grip follows lowered shoulders");
                Assert.That(Vector3.Distance(hip.position,lumbar.position),Is.EqualTo(lumbarLength).Within(.001f));
                Vector2 soles=Soles();
                Assert.That(soles.x,Is.InRange(-.015f,.025f)); Assert.That(soles.y,Is.InRange(-.015f,.025f));
                ShieldGrip("held crouch");
                Vector3[] lastHeel = new Vector3[2];
                bool[] supported = new bool[2];
                int[] heldPairs = new int[2];
                for (int frame = 0; frame < 32; frame++)
                {
                    Tick(-.04f, .055f);
                    Vector2 shoesAt = Soles() - Vector2.one * fixedFloor;
                    Assert.That(Mathf.Min(shoesAt.x, shoesAt.y), Is.InRange(-.01f, .012f),
                        $"Low walk must retain a real shoe contact at {frame}, soles {shoesAt:F4}");
                    for (int side = 0; side < 2; side++)
                    {
                        bool planted = Mathf.Abs(shoesAt[side]) <= .012f && shoesAt[1 - side] > .025f;
                        Vector3 point = shoes.transform.TransformPoint(points[heel[side]]);
                        if (planted && supported[side])
                        {
                            float slip = Vector3.ProjectOnPlane(point - lastHeel[side], Vector3.up).magnitude;
                            Assert.That(slip, Is.LessThan(.012f), $"Low walk supporting heel {side} slips at {frame}");
                            heldPairs[side]++;
                        }
                        supported[side] = planted;
                        lastHeel[side] = point;
                    }
                }
                Assert.That(heldPairs[0], Is.GreaterThan(2), "Right boot bears weight through the transfer");
                Assert.That(heldPairs[1], Is.GreaterThan(2), "Left boot bears weight through the transfer");
                void ReleaseLowStep(int steps)
                {
                    Vector2 prior = Soles() - Vector2.one * fixedFloor;
                    Vector3[] previous = { shoes.transform.TransformPoint(points[heel[0]]),
                        shoes.transform.TransformPoint(points[heel[1]]) };
                    for (int frame = 0; frame < steps; frame++)
                    {
                        Tick(-.04f);
                        Vector2 next = Soles() - Vector2.one * fixedFloor;
                        Assert.That(Mathf.Min(next.x, next.y), Is.InRange(-.01f, .012f), "One boot supports the stop");
                        for (int side = 0; side < 2; side++)
                        {
                            Vector3 point = shoes.transform.TransformPoint(points[heel[side]]);
                            if (Mathf.Abs(next[side]) < .004f && Mathf.Abs(prior[side]) < .004f)
                                Assert.That(Vector3.ProjectOnPlane(point - previous[side], Vector3.up).magnitude,
                                    Is.LessThan(.012f), $"Planted heel {side} jumped at stop frame {frame}");
                            previous[side] = point;
                        }
                        prior = next;
                    }
                }
                ReleaseLowStep(18);
                Assert.That(hip.position.y - fixedFloor, Is.EqualTo(crouchAbovePlate).Within(.018f),
                    "Held crouch settles at the same height over the plate when the controller stops");
                Assert.That(Soles().x, Is.EqualTo(soles.x).Within(.012f));
                Assert.That(Soles().y, Is.EqualTo(soles.y).Within(.012f));
                // Release at different swing phases; reapply W before the first
                // boot has landed and again while the second is settling.
                for (int phase = 0; phase < 3; phase++)
                {
                    for (int i = 0; i < 9 + phase * 3; i++) Tick(-.04f, .055f);
                    ReleaseLowStep(phase == 0 ? 2 : phase == 1 ? 6 : 14);
                    Vector2 beforeRestart = Soles() - Vector2.one * fixedFloor;
                    Vector3[] plantedBefore = { shoes.transform.TransformPoint(points[heel[0]]),
                        shoes.transform.TransformPoint(points[heel[1]]) };
                    Tick(-.04f, .055f);
                    Vector2 restart = Soles() - Vector2.one * fixedFloor;
                    bool keptSupport = false;
                    for (int side = 0; side < 2; side++)
                    {
                        if (Mathf.Abs(beforeRestart[side]) > .012f || Mathf.Abs(restart[side]) > .012f) continue;
                        Vector3 current = shoes.transform.TransformPoint(points[heel[side]]);
                        keptSupport |= Vector3.ProjectOnPlane(current - plantedBefore[side], Vector3.up).magnitude < .012f;
                    }
                    Assert.That(keptSupport, Is.True, "Restarted low walk must retain the existing planted support");
                }
                ReleaseLowStep(18);
                Crouch(false);
                for (int i=0;i<18;i++) Tick(-.04f);
                Assert.That(hip.position.y-actor.transform.position.y,Is.EqualTo(standHip).Within(.018f));
                Tick(.14f);
                ShieldGrip("push-off");
                Assert.That(Mathf.Min(Soles().x,Soles().y),Is.LessThan(.065f),"A shoe must push off the launch plate");
                foreach(float dy in new[]{.12f,.10f,.085f,.06f,.045f,.025f,0f}) Tick(dy);
                soles=Soles()-Vector2.one*actor.transform.position.y;
                Assert.That(Mathf.Min(soles.x,soles.y),Is.GreaterThan(.07f),"At apex both shoes gather under the airborne hips");
                ShieldGrip("apex");
                float airborneHip=hip.position.y-actor.transform.position.y;
                foreach(float dy in new[]{-.055f,-.085f,-.14f,-.20f,-.26f,-.04f,-.04f}) Tick(dy);
                ShieldGrip("landing");
                Assert.That(airborneHip-(hip.position.y-actor.transform.position.y),Is.GreaterThan(.055f),"Actual contact must soften the landing");
                for (int i=0;i<18;i++) Tick(-.04f);
                Assert.That(hip.position.y-actor.transform.position.y,Is.EqualTo(standHip).Within(.018f),"Landing returns to the ordinary stance");
            }
            finally { Object.DestroyImmediate(baked); Object.DestroyImmediate(actor); Object.DestroyImmediate(floor); }
        }
    }
}
