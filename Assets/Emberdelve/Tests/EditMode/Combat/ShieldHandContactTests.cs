using System.Collections.Generic;
using System.Linq;
using Emberdelve.Data;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Combat.Tests
{
    public sealed class ShieldHandContactTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void WarriorGripsInsideOfKiteShield(bool blockMid)
        {
            var root = new GameObject("Shield contact test");
            var meshes = new List<Mesh>();
            bool backfaces = Physics.queriesHitBackfaces;
            try
            {
                var prefab = Resources.Load<GameObject>("Emberdelve/PlayerVisuals/WarriorLowPoly");
                var model = Object.Instantiate(prefab, root.transform);
                var plate = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == "GauntletPlates");
                var sword = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_ArmingSword.asset");
                var shield = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_EmberbulwarkShield.asset");
                var pose = root.AddComponent<RemoteWeaponPresentation>();
                pose.BindBody(root.transform, model);
                pose.Present(sword.weaponId, shield.weaponId, "", blockMid, false, 0, default,
                    new SwingFrame(Vector3.up * 1.68f, Quaternion.identity), bot: true);
                if (blockMid) pose.PresentReaction(new CombatReactionState(CombatReactionKind.BlockMid, .74f, .9f));
                pose.PoseNow();

                var held = root.transform.Find("RemoteOffHand");
                var surface = held.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "kite_shield_body");
                // Express both meshes in metres along the shield axes, independent of any mount or grip constants.
                Vector3 InShield(Vector3 world) => Quaternion.Inverse(held.rotation) * (world - held.position);
                var points = surface.sharedMesh.vertices.Select(p => InShield(surface.transform.TransformPoint(p))).ToArray();
                var pieces = ConnectedPieces(points, surface.sharedMesh.triangles);
                var board = pieces.OrderByDescending(indices => indices.Length).First();
                // The two leather enarmes are vertical. The one towards the sword hand is the grip.
                var strap = pieces.Single(indices =>
                {
                    Bounds bounds = new Bounds(points[indices[0]], Vector3.zero);
                    foreach (int i in indices) bounds.Encapsulate(points[i]);
                    return bounds.center.x > 0 && bounds.size.y > .10f && bounds.size.y > 3 * bounds.size.x;
                });
                MeshCollider Collider(int[] triangles)
                {
                    var mesh = new Mesh { vertices = points, triangles = triangles };
                    meshes.Add(mesh);
                    var go = new GameObject("Measured shield surface");
                    go.transform.SetParent(root.transform, false);
                    var collider = go.AddComponent<MeshCollider>();
                    collider.sharedMesh = mesh;
                    return collider;
                }
                var wood = Collider(board);
                var leather = Collider(strap);
                Physics.queriesHitBackfaces = true;
                Physics.SyncTransforms();

                var baked = new Mesh();
                meshes.Add(baked);
                plate.BakeMesh(baked);
                var skin = baked.vertices;
                var weights = plate.sharedMesh.boneWeights;
                var bones = plate.bones;
                float penetration = float.NegativeInfinity;
                var fingerGap = new Dictionary<string, float>();
                for (int i = 0; i < skin.Length; i++)
                {
                    // The strongest skin influence is first in Unity BoneWeight.
                    string bone = bones[weights[i].boneIndex0].name;
                    if (!bone.EndsWith(".L") || !(bone.StartsWith("finger") || bone.StartsWith("wrist") ||
                        bone.StartsWith("lowerarm") || bone.StartsWith("metacarpal"))) continue;
                    Vector3 p = InShield(plate.transform.TransformPoint(skin[i]));
                    var fromInside = new Ray(new Vector3(p.x, p.y, -1), Vector3.forward);
                    if (wood.Raycast(fromInside, out var rear, 2))
                        penetration = Mathf.Max(penetration, p.z - rear.point.z);
                    if (!bone.StartsWith("finger")) continue;
                    var fromOutside = new Ray(new Vector3(p.x, p.y, 1), Vector3.back);
                    if (!leather.Raycast(fromInside, out var inner, 2) ||
                        !leather.Raycast(fromOutside, out var outer, 2)) continue;
                    string digit = bone.Split('-')[0];
                    float gap = Mathf.Min(Mathf.Abs(p.z - inner.point.z), Mathf.Abs(p.z - outer.point.z));
                    if (!fingerGap.TryGetValue(digit, out float prior) || gap < prior) fingerGap[digit] = gap;
                }

                Assert.That(float.IsNegativeInfinity(penetration), Is.False, "No left-hand vertices projected onto the shield.");
                Assert.That(penetration, Is.LessThanOrEqualTo(.001f), $"Left gauntlet entered the wooden board by {penetration * 1000:F1} mm.");
                Assert.That(fingerGap.Values.Count(gap => gap <= .003f), Is.GreaterThanOrEqualTo(2),
                    "At least two separate digits must touch the actual inner leather strap within 3 mm.");
            }
            finally
            {
                Physics.queriesHitBackfaces = backfaces;
                // The play-mode presentation destroys its held objects in OnDestroy. Dispose them first in EditMode.
                foreach (string name in new[] { "RemoteOffHand", "RemoteMainHand" })
                    if (root.transform.Find(name) is Transform item) Object.DestroyImmediate(item.gameObject);
                Object.DestroyImmediate(root);
                foreach (var mesh in meshes) Object.DestroyImmediate(mesh);
            }
        }

        // The source is one imported mesh with UV seams. Group triangles that share physical vertices.
        private static int[][] ConnectedPieces(Vector3[] vertices, int[] triangles)
        {
            var parents = Enumerable.Range(0, vertices.Length).ToArray();
            int Root(int i)
            {
                while (parents[i] != i) { parents[i] = parents[parents[i]]; i = parents[i]; }
                return i;
            }
            var welded = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3Int key = Vector3Int.RoundToInt(vertices[i] * 100000f);
                if (welded.TryGetValue(key, out int shared)) parents[i] = shared;
                else welded.Add(key, i);
            }
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int root = Root(triangles[i]);
                parents[Root(triangles[i + 1])] = root;
                parents[Root(triangles[i + 2])] = root;
            }
            return Enumerable.Range(0, triangles.Length / 3).GroupBy(i => Root(triangles[i * 3]))
                .Select(group => group.SelectMany(i => new[] { triangles[i * 3], triangles[i * 3 + 1], triangles[i * 3 + 2] }).ToArray())
                .ToArray();
        }
    }
}
