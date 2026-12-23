using System.Collections.Generic;
using System.Linq;
using Emberdelve.AI;
using Emberdelve.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Visual.Tests
{
    public sealed class ArcherMantleTests
    {
        const string Model = "Assets/Emberdelve/Art/Models/Original/SaltmarshArcher/SaltmarshArcher.fbx";

        [Test]
        public void BothArmsStayOutsideMantle()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EmberdelveMobCloth.ArcherVisualPath);
            var archer = Object.Instantiate(prefab);
            var clothMesh = new Mesh();
            var bodyMesh = new Mesh();
            try
            {
                var rig = archer.GetComponentInChildren<Animator>();
                var skins = rig.GetComponentsInChildren<SkinnedMeshRenderer>();
                var mantle = skins.Single(s => s.name.StartsWith("Cloth_Mantle"));
                var solver = archer.GetComponentsInChildren<MobClothSimulation>().Single(c => c.Renderers.Contains(mantle));
                var arms = new Dictionary<SkinnedMeshRenderer, List<(string bone, int a, int b, int c)>>();
                foreach (var skin in skins)
                {
                    if (skin.name.StartsWith("Cloth_")) continue;
                    var bones = skin.bones;
                    var weights = skin.sharedMesh.boneWeights;
                    if (weights.Length == 0) continue;
                    var tri = skin.sharedMesh.triangles;
                    for (int i = 0; i < tri.Length; i += 3)
                    {
                        string bone = bones[weights[tri[i]].boneIndex0].name;
                        if (!(bone.StartsWith("UpperArm_") || bone.StartsWith("LowerArm_") || bone.StartsWith("Hand_") ||
                              bone.StartsWith("Thumb") || bone.StartsWith("Index") || bone.StartsWith("Middle") ||
                              bone.StartsWith("Ring") || bone.StartsWith("Little"))) continue;
                        if (!arms.TryGetValue(skin, out var faces)) arms[skin] = faces = new();
                        faces.Add((bone, tri[i], tri[i+1], tri[i+2]));
                    }
                }
                foreach (string side in new[] { "_L", "_R" })
                    Assert.IsTrue(arms.Values.Any(group => group.Any(f => f.bone == "UpperArm" + side)));

                var clothFaces = mantle.sharedMesh.triangles;
                var boxes = new Bounds[clothFaces.Length / 3];
                var errors = new Dictionary<string, string>();
                var clips = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
                Assert.That(clips.Length, Is.GreaterThanOrEqualTo(10));
                int frames = 0;
                foreach (var clip in clips)
                {
                    for (int frame = 0; frame <= Mathf.CeilToInt(clip.length * 60); frame++)
                    {
                        clip.SampleAnimation(rig.gameObject, Mathf.Min(frame / 60f, clip.length));
                        if (frame == 0) solver.ResetToRest();
                        solver.Simulate(1f / 60f);
                        frames++;
                        mantle.BakeMesh(clothMesh);
                        var v = clothMesh.vertices;
                        for (int j = 0; j < boxes.Length; j++)
                        {
                            boxes[j] = new Bounds(v[clothFaces[3*j]], Vector3.zero);
                            boxes[j].Encapsulate(v[clothFaces[3*j+1]]);
                            boxes[j].Encapsulate(v[clothFaces[3*j+2]]);
                        }
                        foreach (var pair in arms)
                        {
                            pair.Key.BakeMesh(bodyMesh);
                            var vertices = bodyMesh.vertices;
                            var matrix = mantle.worldToLocalMatrix * pair.Key.localToWorldMatrix;
                            foreach (var face in pair.Value)
                            {
                                Vector3 a = matrix.MultiplyPoint3x4(vertices[face.a]);
                                Vector3 b = matrix.MultiplyPoint3x4(vertices[face.b]);
                                Vector3 c = matrix.MultiplyPoint3x4(vertices[face.c]);
                                Bounds box = new Bounds(a, Vector3.zero);
                                box.Encapsulate(b);
                                box.Encapsulate(c);
                                if (!clothMesh.bounds.Intersects(box)) continue;
                                for (int j = 0; j < boxes.Length; j++)
                                {
                                    if (!boxes[j].Intersects(box)) continue;
                                    if (EmberdelveBodyContacts.TrianglesCross(a, b, c,
                                        v[clothFaces[3*j]], v[clothFaces[3*j+1]], v[clothFaces[3*j+2]]))
                                        errors.TryAdd(clip.name + "/" + face.bone, $"frame {frame}, vertex {clothFaces[3*j]}");
                                }
                            }
                        }
                    }
                }
                TestContext.WriteLine($"{frames} poses at 60 Hz, {arms.Values.Sum(list => list.Count)} arm faces against {boxes.Length} cloth faces.");
                Assert.IsEmpty(errors, string.Join("\n", errors.Select(pair => pair.Key + " " + pair.Value)));
            }
            finally
            {
                Object.DestroyImmediate(archer);
                Object.DestroyImmediate(clothMesh);
                Object.DestroyImmediate(bodyMesh);
            }
        }
    }
}
