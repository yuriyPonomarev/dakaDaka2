using System.Collections.Generic;
using Emberdelve.Core;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Level.Tests
{
    public sealed class RatNestTests
    {
        private readonly List<Object> _made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _made) if (o != null) Object.DestroyImmediate(o);
            _made.Clear();
        }

        private RatNest Make(Vector3 position, int rats = 6, int seed = 7)
        {
            var go = new GameObject("Nest");
            _made.Add(go);
            go.transform.position = position;
            var nest = go.AddComponent<RatNest>();
            var idle = new Mesh(); var a = new Mesh(); var b = new Mesh();
            _made.Add(idle); _made.Add(a); _made.Add(b);
            nest.Configure(idle, a, b, null, rats, seed);
            return nest;
        }

        [Test]
        public void ConfigureCreatesRatsAtRestNearNest()
        {
            RatNest nest = Make(new Vector3(3f, 0f, 4f), 6);
            Assert.AreEqual(6, nest.RatCount);
            int found = 0;
            foreach (Transform child in nest.transform)
            {
                if (!child.name.StartsWith("Rat_")) continue;
                found++;
                Assert.LessOrEqual(child.localPosition.magnitude, .45f);
                Assert.IsNotNull(child.GetComponent<MeshFilter>());
                Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, child.GetComponent<MeshRenderer>().shadowCastingMode);
            }
            Assert.AreEqual(6, found);
        }

        [Test]
        public void StableIdMatchesForSamePositionAndDiffersByOneCentimetre()
        {
            RatNest a = Make(new Vector3(1f, 0f, 2f));
            RatNest b = Make(new Vector3(1f, 0f, 2f));
            RatNest c = Make(new Vector3(1.01f, 0f, 2f));
            Assert.AreEqual(a.StableId, b.StableId);
            Assert.AreNotEqual(a.StableId, c.StableId);
        }

        [Test]
        public void ScatterIncrementsEpochRaisesEventOnceAndRejectsSecondCall()
        {
            RatNest nest = Make(Vector3.zero);
            int raised = 0;
            void Handler(RatNest n) { if (n == nest) raised++; }
            RatNest.ScatteredAuthoritatively += Handler;
            try
            {
                Assert.IsTrue(nest.TryScatterAuthoritatively(Vector3.forward));
                Assert.IsFalse(nest.TryScatterAuthoritatively(Vector3.forward));
            }
            finally { RatNest.ScatteredAuthoritatively -= Handler; }
            Assert.AreEqual(1, nest.Epoch);
            Assert.AreEqual(1, raised);
            Assert.IsTrue(nest.IsScattered);
        }

        [Test]
        public void RestoreResetsStateAndRaisesEvent()
        {
            RatNest nest = Make(Vector3.zero);
            int raised = 0;
            void Handler(RatNest n) { if (n == nest) raised++; }
            RatNest.RestoredAuthoritatively += Handler;
            try
            {
                Assert.IsFalse(nest.TryRestoreAuthoritatively());
                nest.TryScatterAuthoritatively(Vector3.zero);
                Assert.IsTrue(nest.TryRestoreAuthoritatively());
            }
            finally { RatNest.RestoredAuthoritatively -= Handler; }
            Assert.IsFalse(nest.IsScattered);
            Assert.AreEqual(1, raised);
            Assert.IsTrue(nest.TryScatterAuthoritatively(Vector3.zero));
            Assert.AreEqual(2, nest.Epoch);
        }

        [Test]
        public void ScatterIsDeterministicForSameSeedAndPosition()
        {
            int level = LayerMask.NameToLayer(GameConfig.LevelLayerName);
            if (level >= 0)
            {
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _made.Add(floor);
                floor.layer = level;
                floor.transform.position = new Vector3(0f, -.5f, 0f);
                floor.transform.localScale = new Vector3(40f, 1f, 40f);
                Physics.SyncTransforms();
            }
            RatNest a = Make(new Vector3(0f, 0f, 0f), 8, 11);
            RatNest b = Make(new Vector3(0f, 0f, 0f), 8, 11);
            a.TryScatterAuthoritatively(Vector3.zero);
            b.TryScatterAuthoritatively(Vector3.zero);
            Assert.AreEqual(a.ScatterSeed, b.ScatterSeed);
            for (int i = 0; i < 40; i++) { a.SimulateForTests(1f / 60f); b.SimulateForTests(1f / 60f); }
            bool moved = false;
            for (int i = 0; i < a.RatCount; i++)
            {
                Vector3 pa = a.transform.GetChild(i).position, pb = b.transform.GetChild(i).position;
                Assert.AreEqual(pa.x, pb.x, 1e-5f);
                Assert.AreEqual(pa.y, pb.y, 1e-5f);
                Assert.AreEqual(pa.z, pb.z, 1e-5f);
                if (new Vector2(pa.x, pa.z).magnitude > .8f) moved = true;
            }
            if (level >= 0) Assert.IsTrue(moved, "rats should run away from the nest on level ground");
        }

        [Test]
        public void ApplyReplicatedStateIsIgnoredWhenNotClientOnly()
        {
            RatNest nest = Make(Vector3.zero);
            nest.ApplyReplicatedState(5, true, 123, true);
            Assert.AreEqual(0, nest.Epoch);
            Assert.IsFalse(nest.IsScattered);
        }
    }
}
