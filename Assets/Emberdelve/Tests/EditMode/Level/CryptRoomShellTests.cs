using System.Collections.Generic;
using DakaDaka.CryptDemo;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Level.Tests
{
    /// <summary>
    /// The crypt rooms are closed (owner, 24 Dec 2026: a door that does not open with a drop out of the map behind it). The
    /// library's cellar had no solid walls and the vault's stair a bare space without a floor below its landing.
    /// </summary>
    public sealed class CryptRoomShellTests
    {
        const float Cell = .35f, Step = .35f, Jump = 1.15f, Edge = 15.9f;
        const float Crouched = 1.1f, Slim = .32f;     // the archer crouched: gets everywhere
        const float Standing = 1.83f, Wide = .36f;    // the tallest class upright, with the controller's skin
        static readonly Vector3 Away = new Vector3(3000, 0, 3000);

        static MiniMapModuleData[] Rooms()
        {
            var catalog = Resources.Load<DungeonModuleCatalog>("Emberdelve/DungeonModuleCatalog");
            var rooms = new List<MiniMapModuleData>();
            foreach (var m in catalog.Modules) if (m != null && m.TryGetComponent(out MiniMapModuleData room)) rooms.Add(room);
            Assert.AreEqual(10, rooms.Count);
            return rooms.ToArray();
        }

        [Test]
        public void NoRoomLetsAWalkerFallOutOfTheMap()
        {
            var leaks = new List<string>();
            foreach (var prefab in Rooms())
            {
                var room = Object.Instantiate(prefab.gameObject, Away, Quaternion.identity);
                try
                {
                    Physics.SyncTransforms();
                    int places = Walk(room.transform, Crouched, Slim, null, out Vector3 bottom, out _, leaks, prefab.moduleId);
                    int lowest = Mathf.RoundToInt(bottom.y);
                    Assert.Greater(places, 1500, prefab.moduleId + " was not walked");
                    if (prefab.moduleId == "Library" || prefab.moduleId == "Vault" || prefab.moduleId == "Chapel")
                        Assert.LessOrEqual(lowest, prefab.moduleId == "Library" || prefab.moduleId == "Chapel" ? -4 : -3, prefab.moduleId + ": the lower floor was not reached");
                }
                finally { Object.DestroyImmediate(room); }
            }
            Assert.IsEmpty(leaks, string.Join("\n", leaks));
        }

        /// <summary>
        /// The stairs to the lower floors take an upright body both ways (owner, 24 Dec 2026). The library's and the chapel's
        /// slab hung 1.75 and 1.9 m above the steps, so one had to crouch.
        /// </summary>
        [TestCase("Library", -4f)]
        [TestCase("Chapel", -4f)]
        [TestCase("Vault", -3f)]
        public void AStandingBodyWalksDownAndBackUp(string id, float floor)
        {
            var prefab = System.Array.Find(Rooms(), r => r.moduleId == id);
            var room = Object.Instantiate(prefab.gameObject, Away, Quaternion.identity);
            try
            {
                Physics.SyncTransforms();
                Walk(room.transform, Standing, Wide, null, out Vector3 bottom, out _, null, id, false);
                Assert.LessOrEqual(bottom.y, floor + .1f, id + ": an upright body does not get down");
                Walk(room.transform, Standing, Wide, bottom, out _, out float high, null, id, false);
                Assert.GreaterOrEqual(high, -.1f, id + ": an upright body does not get back up");
            }
            finally { Object.DestroyImmediate(room); }
        }

        /// <summary>Everywhere a body can walk, climb a step, jump and drop to, from every place of the main floor or from the one given. Without leaps it only walks: no jump, no drop.</summary>
        static int Walk(Transform room, float tall, float radius, Vector3? from, out Vector3 lowest, out float high, List<string> leaks, string id, bool leaps = true)
        {
            int level = LayerMask.GetMask(Emberdelve.Core.GameConfig.LevelLayerName);
            bool Free(Vector3 p) => !Physics.CheckCapsule(p + Vector3.up * (radius + .02f), p + Vector3.up * (tall - radius), radius, level, QueryTriggerInteraction.Ignore);
            bool Clear(Vector3 p, Vector3 way, float far) => !Physics.CapsuleCast(p + Vector3.up * (radius + .02f), p + Vector3.up * (tall - radius), radius, way, far, level, QueryTriggerInteraction.Ignore);
            (int, int, int) Key(Vector3 p) => (Mathf.RoundToInt(p.x / Cell), Mathf.RoundToInt(p.y / .4f), Mathf.RoundToInt(p.z / Cell));
            // four short steps with the feet kept on the ground: down a stair under a low slab a single long one hits it
            bool Stroll(ref Vector3 p, Vector3 way, float far)
            {
                for (int k = 0; k < 4; k++)
                {
                    Vector3 lifted = p + Vector3.up * .04f, on = lifted + way * (far / 4);
                    if (!Clear(lifted, way, far / 4) || !Free(on)) return false;
                    if (!Physics.SphereCast(on + Vector3.up * (radius + .02f), radius * .9f, Vector3.down, out var under, .5f, level, QueryTriggerInteraction.Ignore)) return false;
                    p = new Vector3(on.x, on.y + .02f + radius - under.distance - radius * .9f, on.z);
                }
                return true;
            }
            var seen = new HashSet<(int, int, int)>();
            var next = new Queue<Vector3>();
            if (from != null) next.Enqueue(room.position + from.Value);
            else for (float x = -14; x <= 14; x += 2)
                for (float z = -14; z <= 14; z += 2)
                    if (Physics.Raycast(room.position + new Vector3(x, .6f, z), Vector3.down, out var ground, 1.4f, level) && Free(ground.point + Vector3.up * .03f) && seen.Add(Key(ground.point)))
                        next.Enqueue(ground.point);
            lowest = Vector3.positiveInfinity; high = float.NegativeInfinity;
            int found = 0;
            while (next.Count > 0)
            {
                Vector3 at = next.Dequeue(), local = at - room.position;
                if (local.y < lowest.y) lowest = local;
                high = Mathf.Max(high, local.y);
                if (Mathf.Abs(local.x) > Edge || Mathf.Abs(local.z) > Edge) continue;   // through a doorway into the next room
                for (int i = 0; i < 8; i++)
                {
                    Vector3 way = Quaternion.Euler(0, i * 45, 0) * Vector3.forward;
                    float far = (i & 1) == 0 ? Cell : Cell * 1.41421f;
                    Vector3 stroll = at;
                    if (Stroll(ref stroll, way, far)) { if (seen.Add(Key(stroll))) next.Enqueue(stroll); continue; }
                    foreach (float up in new[] { .04f, Step, Jump })
                    {
                        if (!leaps && up > Step) break;
                        if (up > .1f && !Clear(at + Vector3.up * .03f, Vector3.up, up)) break;
                        Vector3 lift = at + Vector3.up * up, to = lift + way * far;
                        if (!Clear(lift, way, far) || !Free(to)) continue;
                        Vector3 there = to - room.position;
                        if (!Physics.SphereCast(to + Vector3.up * (radius + .02f), radius * .9f, Vector3.down, out var hit, 30, level, QueryTriggerInteraction.Ignore))
                        {
                            if (leaks != null && Mathf.Abs(there.x) <= Edge && Mathf.Abs(there.z) <= Edge && found++ < 5) leaks.Add(id + " has no floor at " + there.ToString("F2") + ", reached from " + local.ToString("F2"));
                            break;
                        }
                        Vector3 land = new Vector3(to.x, to.y + .02f + radius - hit.distance - radius * .9f, to.z);
                        if (!leaps && land.y < at.y - Step) continue;
                        if (seen.Add(Key(land))) next.Enqueue(land);
                        break;
                    }
                }
            }
            return seen.Count;
        }

        [Test]
        public void EveryFaceHasANormal()
        {
            // a zero normal shades to NaN, and bloom turns one such pixel into a glowing ball (the archive guardians' claws)
            foreach (var room in Rooms())
            {
                Mesh mesh = room.transform.Find("Architecture").GetComponent<MeshFilter>().sharedMesh;
                int bad = 0;
                foreach (Vector3 n in mesh.normals) if (!(n.sqrMagnitude > .5f)) bad++;
                Assert.AreEqual(0, bad, room.moduleId);
            }
        }
    }
}
