using System.Collections.Generic;
using System.Linq;
using Emberdelve.AI;
using Emberdelve.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Visual.Tests
{
    public sealed class MobClothTests
    {
        private static GameObject Knight()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EmberdelveOathbrokenKnight.PrefabPath);
            Assert.That(prefab, Is.Not.Null);
            var knight = Object.Instantiate(prefab);
            var animator = knight.GetComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // nothing renders in an EditMode test
            animator.Rebind();
            animator.Play("Idle", 0, 0f);
            animator.Update(0f);
            return knight;
        }

        [Test]
        public void TabardIsSkinnedToABakedGridUnderTheHips()
        {
            var knight = Knight();
            try
            {
                var cloth = knight.GetComponent<MobClothSimulation>();
                Assert.That(cloth, Is.Not.Null);
                Assert.That(cloth.Anchor.parent.name, Is.EqualTo("Hips"));
                Assert.That(cloth.Ring, Is.True);
                Assert.That(cloth.PointCount, Is.InRange(40, 100), "cheap enough for several knights a frame");
                Assert.That(cloth.CapsuleCount, Is.EqualTo(4));
                Assert.That(cloth.Renderers.Count, Is.EqualTo(8));
                var gridPoints = new HashSet<Transform>(Enumerable.Range(0, cloth.PointCount).Select(slot => cloth.Anchor.GetChild(slot)));
                foreach (SkinnedMeshRenderer renderer in cloth.Renderers)
                {
                    Assert.That(renderer.name, Does.StartWith("Madder tabard"));
                    Assert.That(renderer.bones.Count(gridPoints.Contains), Is.EqualTo(cloth.PointCount), renderer.name);
                    Assert.That(renderer.sharedMesh.bindposes.Length, Is.EqualTo(renderer.bones.Length), renderer.name);
                }
            }
            finally { Object.DestroyImmediate(knight); }
        }

        [Test]
        public void ClothAtRestShowsTheModelledTabard()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(EmberdelveOathbrokenKnight.ModelPath);
            var imported = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToDictionary(r => r.name);
            var knight = Knight();
            var baked = new Mesh();
            var reference = new Mesh();
            try
            {
                var cloth = knight.GetComponent<MobClothSimulation>();
                cloth.ResetToRest();
                double sum = 0; int count = 0; float worst = 0f;
                foreach (SkinnedMeshRenderer renderer in cloth.Renderers)
                {
                    var source = imported[renderer.name];
                    var copy = new GameObject("Imported").AddComponent<SkinnedMeshRenderer>();
                    copy.transform.SetParent(renderer.transform.parent, false);
                    copy.transform.SetLocalPositionAndRotation(renderer.transform.localPosition, renderer.transform.localRotation);
                    copy.sharedMesh = source.sharedMesh;
                    copy.bones = renderer.bones.Take(source.bones.Length).ToArray();
                    renderer.BakeMesh(baked, true);
                    copy.BakeMesh(reference, true);
                    var a = baked.vertices; var b = reference.vertices;
                    for (int i = 0; i < a.Length; i++)
                    {
                        float distance = Vector3.Distance(renderer.transform.TransformPoint(a[i]), copy.transform.TransformPoint(b[i]));
                        sum += distance; count++; worst = Mathf.Max(worst, distance);
                    }
                    Object.DestroyImmediate(copy.gameObject);
                }
                // The grid rides on the hips alone, where the imported skin also leaned part of the back panel on the chest:
                // in Idle that moves a few vertices by up to 4 cm (measured 39.7 mm, mean 5.3 mm on 30 Nov 2026).
                Assert.That(sum / count, Is.LessThan(.008f));
                Assert.That(worst, Is.LessThan(.045f));
            }
            finally
            {
                Object.DestroyImmediate(knight);
                Object.DestroyImmediate(baked);
                Object.DestroyImmediate(reference);
            }
        }

        [Test]
        public void TabardSwingsWithTheKnightStaysOffHisLegsAndSettlesBackToTheDrape()
        {
            var knight = Knight();
            int logged = 0;
            string first = null;
            void Count(string message, string stack, LogType type) { logged++; first ??= message; }
            Application.logMessageReceived += Count;
            try
            {
                var animator = knight.GetComponent<Animator>();
                var cloth = knight.GetComponent<MobClothSimulation>();
                cloth.ResetToRest();
                cloth.Simulate(0f);
                const float dt = 1f / 30f;
                foreach (var (state, seconds) in new[] { ("Idle", 2f), ("Advance", 3f), ("Attack", 2.5f), ("Spin", 3f), ("Heavy", 3f), ("Hit", 1.3f), ("Idle", 4f) })
                {
                    animator.CrossFadeInFixedTime(state, .1f, 0);
                    float swing = 0f, deepest = 0f, settled = 0f;
                    for (float time = 0f; time < seconds; time += dt)
                    {
                        if (state == "Advance") knight.transform.position += knight.transform.forward * 1.23f * dt;
                        animator.Update(dt);
                        cloth.Simulate(dt);
                        settled = 0f;
                        for (int slot = 0; slot < cloth.PointCount; slot++)
                        {
                            Vector3 point = cloth.Point(slot);
                            Assert.That(float.IsNaN(point.x) || float.IsInfinity(point.x), Is.False, state);
                            float off = Vector3.Distance(point, cloth.RestPoint(slot));
                            swing = Mathf.Max(swing, off); settled = Mathf.Max(settled, off);
                            if (cloth.GridIndex(slot) < cloth.Columns) continue;
                            for (int capsule = 0; capsule < cloth.CapsuleCount; capsule++)
                            {
                                cloth.CapsuleNow(capsule, out Vector3 a, out Vector3 b, out float radius);
                                deepest = Mathf.Max(deepest, radius - EmberdelveMobCloth.DistanceToSegment(point, a, b));
                            }
                        }
                    }
                    Assert.That(deepest, Is.LessThan(.002f), state + ": a cloth point went into a leg");
                    // The loose tabard flares out in the spin (76 cm); its hem, 0.8 m below the belt, cannot swing further than
                    // about 0.95 m from its drape unless the cloth came apart.
                    Assert.That(swing, Is.LessThan(.9f), state + ": the cloth flew off");
                    // Loose since 1 Dec (owner: the same as the archer and the mage); at the old pull Advance swung 6 cm.
                    if (state == "Advance") Assert.That(swing, Is.GreaterThan(.15f), state + ": the cloth hardly moved");
                    if (state == "Attack") Assert.That(swing, Is.GreaterThan(.05f), state + ": the cloth did not move");
                    if (state == "Idle") Assert.That(settled, Is.LessThan(.03f), "standing still the tabard hangs in its modelled drape");
                }
                // A log line per frame (Unity's LookRotation complains about short vectors) would cost more than the cloth.
                Assert.That(logged, Is.EqualTo(0), "the cloth logged: " + first);
            }
            finally
            {
                Application.logMessageReceived -= Count;
                Object.DestroyImmediate(knight);
            }
        }

        /// <summary>
        /// Walks a roster visual with its locomotion parameters, turns it, then stands it still. Returns the largest offset of a
        /// hem point (the lowest point of every column) from the modelled drape while moving and of any point after standing 4 s
        /// (the loose cloth swings out for a couple of seconds after a stop, as hanging cloth does).
        /// </summary>
        private static (float moving, float standing, float meanHem) WalkTurnAndStand(string prefabPath, float metresPerSecond, float frameRate = 30f)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.That(prefab, Is.Not.Null, prefabPath);
            var body = Object.Instantiate(prefab);
            try
            {
                var animator = body.GetComponentInChildren<Animator>();
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.Rebind();
                animator.Update(0f);
                var cloths = body.GetComponentsInChildren<MobClothSimulation>();
                Assert.That(cloths, Is.Not.Empty, prefabPath + " has no cloth");
                foreach (var cloth in cloths) { cloth.ResetToRest(); cloth.Simulate(0f); }
                var strides = body.GetComponentInChildren<LocomotionStrides>();
                float dt = 1f / frameRate, moving = 0f, standing = 0f, hemSum = 0f;
                int hemFrames = 0;
                foreach (var (seconds, speed, turn) in new[] { (2.5f, metresPerSecond, 0f), (.8f, metresPerSecond, 120f), (1f, metresPerSecond, 0f), (4f, 0f, 0f) })
                {
                    animator.SetFloat(EnemyVisualDriver.SpeedParameter, speed);
                    LocomotionGait.Resolve(body.transform.forward * speed, body.transform.forward, strides != null ? strides.StrideFor(false) : 1f, 1f, out float rate, out _);
                    animator.SetFloat(LocomotionGait.ScaleParameter, rate);
                    for (float time = 0f; time < seconds - 1e-4f; time += dt)
                    {
                        body.transform.rotation = Quaternion.Euler(0f, turn / seconds * dt, 0f) * body.transform.rotation;
                        body.transform.position += body.transform.forward * speed * dt;
                        animator.Update(dt);
                        standing = 0f;
                        foreach (var cloth in cloths)
                        {
                            cloth.Simulate(dt);
                            var lowest = new Dictionary<int, int>();
                            for (int slot = 0; slot < cloth.PointCount; slot++)
                            {
                                int column = cloth.GridIndex(slot) % cloth.Columns;
                                if (!lowest.TryGetValue(column, out int was) || cloth.GridIndex(slot) > cloth.GridIndex(was)) lowest[column] = slot;
                                standing = Mathf.Max(standing, Vector3.Distance(cloth.Point(slot), cloth.RestPoint(slot)));
                            }
                            if (speed > 0f)
                            {
                                float hem = 0f;
                                foreach (int slot in lowest.Values) hem = Mathf.Max(hem, Vector3.Distance(cloth.Point(slot), cloth.RestPoint(slot)));
                                moving = Mathf.Max(moving, hem); hemSum += hem; hemFrames++;
                            }
                        }
                    }
                }
                return (moving, standing, hemSum / Mathf.Max(1, hemFrames));
            }
            finally { Object.DestroyImmediate(body); }
        }

        [Test]
        public void TheClothSwingsAlikeAtSixtyAndAHundredFortyFourFramesASecond()
        {
            // The pull back to the drape feeds the point's velocity and soft links and body friction act once per sub-step:
            // unscaled by the sub-step, the archer's hem swung half as far at 144 Hz as at 60 Hz (both sample the walk finely).
            float slow = WalkTurnAndStand(EmberdelveMobCloth.ArcherVisualPath, 1f, 60f).meanHem;
            float fast = WalkTurnAndStand(EmberdelveMobCloth.ArcherVisualPath, 1f, 144f).meanHem;
            Assert.That(fast / slow, Is.InRange(.8f, 1.25f), $"hem swing {slow * 100f:F1} cm at 60 Hz, {fast * 100f:F1} cm at 144 Hz");
        }

        // Owner, 1 Dec 2026: the mage's and the archer's cloth looked static, then "the same for every monster, the knight
        // too". At the old pull the hems kept within 5-6 cm of the drape on this walk. At rest the cloth may lean on a leg
        // (body friction holds it) but must not sag: cutting only the pull left it 7-10 cm off. The Bell Keeper's cape is
        // modelled partly inside his thigh capsules: it rested 6.6 cm off its drape before the change (probe) and 7.2 here.
        [Test]
        public void WidowMantleMeshSitsOnItsChestGridBeforeRelease()
        {
            // Grid motion alone cannot detect an incorrectly scaled vertex stream.
            const string path = "Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/EnemyVisual_TempleWidow.prefab";
            var actor = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            var mesh = new Mesh();
            try
            {
                var animator = actor.GetComponentInChildren<Animator>();
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.Rebind();
                animator.Update(0f);
                var skin = actor.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == "TW_Mantle");
                var cloth = actor.GetComponentsInChildren<MobClothSimulation>().Single(c => c.Renderers.Contains(skin));
                cloth.ResetToRest();
                skin.BakeMesh(mesh);
                var toGrid = cloth.Anchor.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                var vertices = mesh.vertices;
                var bounds = new Bounds(toGrid.MultiplyPoint3x4(vertices[0]), Vector3.zero);
                foreach (var vertex in vertices) bounds.Encapsulate(toGrid.MultiplyPoint3x4(vertex));
                Assert.That(bounds.center.magnitude, Is.LessThan(.4f), "Mantle detached from the chest");
                Assert.That(bounds.size.x, Is.InRange(.4f, 1.1f), "Mantle must span both shoulders");
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(actor);
            }
        }

        [TestCase("EnemyVisual_Archer", 1f, .05f)]
        [TestCase("EnemyVisual_EmberKeeper", .45f, .05f)]
        [TestCase("EnemyVisual_BellKeeper", .88f, .08f)]
        [TestCase("EnemyVisual_TempleWidow", 2f, .05f)]
        public void EveryMonstersClothSwingsWhileItWalksAndHangsAsModelledAtRest(string visual, float metresPerSecond, float restLimit)
        {
            var result = WalkTurnAndStand("Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/" + visual + ".prefab", metresPerSecond);
            Assert.That(result.moving, Is.GreaterThan(.12f), $"{visual}: hem swung {result.moving * 100f:F1} cm");
            Assert.That(result.standing, Is.LessThan(restLimit), $"{visual}: cloth hangs {result.standing * 100f:F1} cm off its drape at rest");
        }

        [Test]
        public void BudgetGivesFullDetailToTheNearestSeenClothsAndNothingToTheRest()
        {
            const int count = 20;
            var distance = Enumerable.Range(0, count).Select(i => 1f + i * 1.5f).ToArray(); // 1 .. 29.5 m
            var seen = Enumerable.Range(0, count).Select(i => i != 2).ToArray();          // the third is behind the camera
            var previous = new ClothTier[count];
            var result = new ClothTier[count];
            var limits = ClothBudget.For(ClothQuality.High);
            ClothBudget.Assign(count, distance, seen, previous, limits, int.MaxValue, result, new int[count], new float[count]);
            var full = Enumerable.Range(0, count).Where(i => result[i] == ClothTier.Full).ToArray();
            var reduced = Enumerable.Range(0, count).Where(i => result[i] == ClothTier.Reduced).ToArray();
            Assert.That(result[2], Is.EqualTo(ClothTier.Off), "unseen");
            Assert.That(full, Is.EqualTo(new[] { 0, 1, 3, 4, 5, 6 }), "the six nearest seen within 12 m");
            Assert.That(reduced, Is.EqualTo(new[] { 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 }), "the next ten within 25 m");
            Assert.That(Enumerable.Range(17, 3).All(i => result[i] == ClothTier.Off), Is.True, "beyond the limits");

            // The cost limit lowers the full tier only.
            ClothBudget.Assign(count, distance, seen, previous, limits, 2, result, new int[count], new float[count]);
            Assert.That(result.Count(t => t == ClothTier.Full), Is.EqualTo(2));
            Assert.That(result.Count(t => t == ClothTier.Reduced), Is.EqualTo(10));

            // A cloth that has a tier keeps it a little past the limit, so two monsters at one distance do not trade it every frame.
            var pair = new[] { 12.5f, 12.4f };
            ClothBudget.Assign(2, pair, new[] { true, true }, new[] { ClothTier.Full, ClothTier.Off }, new ClothBudget.Limits(1, 0, 12f, 25f),
                int.MaxValue, result, new int[2], new float[2]);
            Assert.That(result[0], Is.EqualTo(ClothTier.Full));
            Assert.That(result[1], Is.EqualTo(ClothTier.Off));
        }

        [Test]
        public void QualityOffAndRunsWithoutPlayNeverSimulate()
        {
            var off = ClothBudget.For(ClothQuality.Off);
            var result = new ClothTier[3];
            ClothBudget.Assign(3, new[] { 1f, 2f, 3f }, new[] { true, true, true }, new ClothTier[3], off, int.MaxValue, result, new int[3], new float[3]);
            Assert.That(result.All(t => t == ClothTier.Off), Is.True);
            Assert.That(ClothBudget.For(ClothQuality.Low).full, Is.LessThan(ClothBudget.For(ClothQuality.High).full));
            Assert.That(ClothBudget.CanSimulate, Is.False, "EditMode, batch runs and headless servers show the modelled drape only");
        }
    }
}
