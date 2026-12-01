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
                    Assert.That(swing, Is.LessThan(.6f), state + ": the cloth flew off");
                    if (state == "Advance" || state == "Attack") Assert.That(swing, Is.GreaterThan(.05f), state + ": the cloth did not move");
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
