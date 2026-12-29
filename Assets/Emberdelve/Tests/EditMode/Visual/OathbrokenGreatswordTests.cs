using System.Linq;
using Emberdelve.AI;
using Emberdelve.Data;
using Emberdelve.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Visual.Tests
{
    public sealed class OathbrokenGreatswordTests
    {
        [Test]
        public void AllRequestedClipsAreOnTheEncounterAndAttackWindowsFollowTheBlade()
        {
            var enemy = AssetDatabase.LoadAssetAtPath<EnemyData>(EmberdelveOathbrokenKnight.EnemyPath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EmberdelveOathbrokenKnight.PrefabPath);
            Assert.That(enemy, Is.Not.Null);
            Assert.That(prefab, Is.Not.Null);
            var instance = Object.Instantiate(prefab);
            try
            {
                var animator = instance.GetComponent<Animator>();
                Assert.That(animator.avatar.isValid, Is.True);
                Assert.That(animator.applyRootMotion, Is.False);
                var clips = animator.runtimeAnimatorController.animationClips.ToDictionary(clip => clip.name);
                Assert.That(clips.Keys, Is.EquivalentTo(new[] { "Idle", "Advance", "Retreat", "Attack", "Spin", "Heavy", "Hit", "Aggro", "Death" }));
                Assert.That(clips.Values.Where(c => c.isLooping).Select(c => c.name), Is.EquivalentTo(new[] { "Idle", "Advance", "Retreat" }));
                Assert.That(enemy.wakeDurationOverride, Is.EqualTo(3.5f).Within(.05f));
                var bones = instance.GetComponentsInChildren<Transform>();
                var bladeBase = bones.Single(bone => bone.name == "BladeBase");
                var bladeTip = bones.Single(bone => bone.name == "BladeTip");
                // The sword is fixed in the right fist in every downloaded clip, as Mixamo carries it.
                var hand = bones.Single(bone => bone.name == "Hand_R");
                clips["Idle"].SampleAnimation(instance, 0f);
                Vector3 guardInHand = hand.InverseTransformPoint(bladeBase.position);
                Vector3 tipInHand = hand.InverseTransformPoint(bladeTip.position);
                foreach (string state in new[] { "Idle", "Advance", "Retreat", "Attack", "Spin", "Heavy", "Hit", "Aggro" })
                {
                    for (int i = 0; i <= 12; i++)
                    {
                        clips[state].SampleAnimation(instance, clips[state].length * i / 12f);
                        Assert.That(Vector3.Distance(hand.TransformPoint(guardInHand), bladeBase.position), Is.LessThan(.002f), state);
                        Assert.That(Vector3.Distance(hand.TransformPoint(tipInHand), bladeTip.position), Is.LessThan(.003f), state);
                    }
                }
                var serialized = new SerializedObject(instance.GetComponent<OathbrokenKnightVisual>());
                var windows = serialized.FindProperty("contactWindows");
                var patterns = enemy.attackWeapon.swingPatterns;
                Assert.That(patterns.Length, Is.EqualTo(3));
                CollectionAssert.AreEqual(new[] { 0, 1, 2 }, EnemyAttackChoice.UsableIndices(enemy.attackWeapon));
                for (int variant = 0; variant < patterns.Length; variant++)
                {
                    var pattern = patterns[variant];
                    Assert.That(pattern.Validate(out string problem), Is.True, problem);
                    AnimationClip clip = clips[OathbrokenKnightVisual.AttackState(variant)];
                    Vector2 window = windows.GetArrayElementAtIndex(variant).vector2Value;
                    float phaseTime = OathbrokenKnightVisual.AttackTime(new EnemyAttackPhase(2, 0f, pattern.activeTime), window, variant);
                    clip.SampleAnimation(instance, phaseTime * clip.length);
                    Vector3 origin = Vector3.up * EnemyAgent.AttackEyeHeight;
                    SwingPose pose = pattern.ActivePose(0f);
                    Assert.That(Vector3.Distance(bladeBase.position, pose.Base + origin), Is.LessThan(.002f));
                    Assert.That(Vector3.Distance(bladeTip.position, pose.Base + origin + pose.LocalDirection * pattern.BladeLength(enemy.attackWeapon)),
                        Is.LessThan(.003f));
                }
                Assert.That(patterns[1].damageMultiplier, Is.GreaterThan(patterns[0].damageMultiplier));
                Assert.That(patterns[2].damageMultiplier, Is.GreaterThan(patterns[1].damageMultiplier));

                // High Spin plays at half speed and strikes twice: the eye-level circle, then the downward cut.
                Vector2 spinWindow = windows.GetArrayElementAtIndex(1).vector2Value;
                Assert.That(patterns[1].activeTime, Is.EqualTo(2f * clips["Spin"].length * (spinWindow.y - spinWindow.x)).Within(.01f));
                Assert.That(patterns[1].StrikeCount, Is.EqualTo(2));
                Assert.That(patterns[1].StrikeAt(.2f), Is.EqualTo(0));
                Assert.That(patterns[1].StrikeAt(.9f), Is.EqualTo(1));
                Assert.That(patterns[0].StrikeCount, Is.EqualTo(1));
                Assert.That(patterns[2].StrikeCount, Is.EqualTo(1));

                // Idle is the guard every attack, the hit reaction and the rise end in (owner report 30 Nov: the hands
                // and the sword of the straightened idle no longer matched the attack ends).
                clips["Idle"].SampleAnimation(instance, 0f);
                Vector3 guardHand = instance.transform.InverseTransformPoint(hand.position);
                Vector3 guardTip = instance.transform.InverseTransformPoint(bladeTip.position);
                foreach (string state in new[] { "Attack", "Spin", "Heavy", "Hit", "Aggro" })
                {
                    clips[state].SampleAnimation(instance, clips[state].length);
                    Assert.That(Vector3.Distance(instance.transform.InverseTransformPoint(hand.position), guardHand), Is.LessThan(.005f), state + " hand");
                    Assert.That(Vector3.Distance(instance.transform.InverseTransformPoint(bladeTip.position), guardTip), Is.LessThan(.01f), state + " tip");
                }

                // Both fists stay on the grip in the two-handed clips (owner report 30 Nov: the left hand slid off in
                // the vertical strike). Aggro is not checked: at 1.75 s the raised sword is beyond the left arm's reach
                // and the fist parts by 8 cm (12 cm as downloaded).
                var leftHand = bones.Single(bone => bone.name == "Hand_L");
                foreach (string state in new[] { "Idle", "Advance", "Attack", "Spin", "Heavy" })
                {
                    clips[state].SampleAnimation(instance, 0f);
                    Vector3 held = hand.InverseTransformPoint(leftHand.position);
                    // On every keyed frame (30 Hz), where the fist is placed. Between keys Unity interpolates each bone
                    // on its own, which parts the fists by up to 3 cm where the hands move fastest.
                    int keys = Mathf.RoundToInt(clips[state].length * 30f);
                    for (int i = 1; i <= keys; i++)
                    {
                        clips[state].SampleAnimation(instance, i / 30f);
                        // Spin: 1.2 cm at frame 21, where the lowered hands ease into the circle with the left arm at full stretch.
                        Assert.That(Vector3.Distance(hand.InverseTransformPoint(leftHand.position), held),
                            Is.LessThan(state == "Spin" ? .015f : .01f), state + " frame " + i);
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void DamageZonesCoverEveryLocationAndFollowTheAnimatedBones()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EmberdelveOathbrokenKnight.PrefabPath);
            var instance = Object.Instantiate(prefab);
            try
            {
                var volumes = instance.GetComponentsInChildren<Emberdelve.Combat.SceneHitVolume>();
                Assert.That(volumes.Length, Is.EqualTo(15));
                Assert.That(volumes.Select(v => v.location).Distinct(), Is.EquivalentTo(new[]
                {
                    Core.HitLocation.Head, Core.HitLocation.Body, Core.HitLocation.Arms,
                    Core.HitLocation.Hands, Core.HitLocation.Legs, Core.HitLocation.Feet
                }));
                var clips = instance.GetComponent<Animator>().runtimeAnimatorController.animationClips.ToDictionary(c => c.name);
                var head = volumes.Single(v => v.name == "Hit_Head");
                var headBone = instance.GetComponentsInChildren<Transform>().Single(b => b.name == "Head");
                clips["Idle"].SampleAnimation(instance, 0f);
                Vector3 offset = headBone.InverseTransformPoint(head.ToWorld().A);
                Vector3 idleHead = head.ToWorld().A;
                // The authored head joint is at the base of the skull. The spherical
                // damage zone is centred ten centimetres above it in the bind pose.
                Assert.AreSame(headBone, head.transform.parent);
                Assert.That(headBone.position.y, Is.InRange(1.6f, 1.8f));
                Assert.That(idleHead.y - headBone.position.y, Is.EqualTo(.10f).Within(.01f));
                Assert.That(head.ToWorld().Radius, Is.EqualTo(.165f).Within(.001f));
                Assert.That(head.ToWorld().B, Is.EqualTo(idleHead));
                // Casting drops the knight into a deep lunge at .55 of the clip: the head zone goes with the head bone.
                clips["Heavy"].SampleAnimation(instance, clips["Heavy"].length * .55f);
                Assert.That(Vector3.Distance(head.ToWorld().A, headBone.TransformPoint(offset)), Is.LessThan(.001f));
                Assert.That(Vector3.Distance(head.ToWorld().A, idleHead), Is.GreaterThan(.2f));
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void TheBladeTrailShowsOnlyInTheCutOfEachAttack()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EmberdelveOathbrokenKnight.PrefabPath);
            var instance = Object.Instantiate(prefab);
            var mesh = new Mesh();
            try
            {
                var animator = instance.GetComponent<Animator>();
                var clips = animator.runtimeAnimatorController.animationClips.ToDictionary(clip => clip.name);
                var trail = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Single(r => r.name == EmberdelveOathbrokenKnight.TrailMaterialName);
                Assert.That(trail.sharedMaterial, Is.EqualTo(AssetDatabase.LoadAssetAtPath<Material>(EmberdelveOathbrokenKnight.TrailMaterialPath)));
                Assert.That(trail.updateWhenOffscreen, Is.True);
                Assert.That(trail.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.Off));
                Assert.That(trail.sharedMesh.colors32.Length, Is.EqualTo(trail.sharedMesh.vertexCount), "the fade is in the vertex colours");

                float Area(string state, float normalisedTime)
                {
                    clips[state].SampleAnimation(instance, normalisedTime * clips[state].length);
                    trail.BakeMesh(mesh, true);
                    Vector3[] v = mesh.vertices;
                    int[] t = mesh.triangles;
                    float area = 0f;
                    for (int i = 0; i < t.Length; i += 3)
                        area += Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).magnitude * .5f;
                    return area;
                }

                // No trail outside the strikes: the ribbon has no area.
                foreach (string state in new[] { "Idle", "Advance", "Retreat", "Hit", "Aggro" })
                    for (int i = 0; i <= 8; i++)
                        Assert.That(Area(state, i / 8f), Is.LessThan(1e-4f), state);
                Assert.That(Area("Attack", 0f), Is.LessThan(1e-4f), "not in the windup");
                Assert.That(Area("Attack", 1f), Is.LessThan(1e-4f), "gone by the recovery");
                // In the middle of each contact window the trail spans the blade's recent arc.
                Assert.That(Area("Attack", .5f), Is.GreaterThan(.1f));
                Assert.That(Area("Spin", .45f), Is.GreaterThan(.1f));
                Assert.That(Area("Heavy", .49f), Is.GreaterThan(.05f));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void ActualGroundMovementPicksAdvanceOrRetreat()
        {
            Assert.That(OathbrokenKnightVisual.Locomotion(Vector3.zero, Vector3.forward, .1f), Is.EqualTo("Idle"));
            Assert.That(OathbrokenKnightVisual.Locomotion(Vector3.forward * .1f, Vector3.forward, .1f), Is.EqualTo("Advance"));
            Assert.That(OathbrokenKnightVisual.Locomotion(Vector3.back * .1f, Vector3.forward, .1f), Is.EqualTo("Retreat"));
        }
    }
}
