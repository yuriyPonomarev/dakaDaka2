#if UNITY_EDITOR
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Writes the player rig (<see cref="EmberdelveUnifiedHuman.ModelPath"/>) at rest, with its skinned body, to JSON for the
    /// low-poly class models authored in Blender: every bone (name, parent, humanoid role, world position and rotation) and
    /// the body mesh in world space with its bone weights by bone name. Unity space: metres, x right, y up, z ahead,
    /// left-handed, the model's root at the origin. The models come back on the same bones, so every clip and every
    /// procedural pose of the player body applies to them unchanged.
    /// </summary>
    public static class EmberdelveLowPolyPlayerRest
    {
        public const string Output = "SourceArt/Original/LowPolyPlayers/human_rest.json";

        public static void ExportBatch() => Export();

        [MenuItem("Emberdelve/Debug/Export Player Rig At Rest (JSON)")]
        public static void Export()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(EmberdelveUnifiedHuman.ModelPath);
            var model = Object.Instantiate(source);
            try
            {
                model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                model.transform.localScale = Vector3.one;
                var animator = model.GetComponent<Animator>();
                var human = new Dictionary<Transform, string>();
                if (animator != null && animator.avatar != null && animator.avatar.isHuman)
                    for (var b = HumanBodyBones.Hips; b < HumanBodyBones.LastBone; b++)
                    {
                        Transform t = animator.GetBoneTransform(b);
                        if (t != null) human[t] = b.ToString();
                    }

                var json = new StringBuilder("{\n\"space\":\"Unity world, metres, x right, y up, z ahead, left-handed; model root at the origin\",\n\"bones\":[\n");
                Transform[] all = model.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    Transform t = all[i];
                    json.Append(i > 0 ? ",\n" : "").Append("{\"name\":\"").Append(t.name).Append("\",\"parent\":\"").Append(t.parent != null ? t.parent.name : "")
                        .Append("\",\"human\":\"").Append(human.TryGetValue(t, out string role) ? role : "").Append("\",\"p\":").Append(V(t.position)).Append(",\"r\":").Append(Q(t.rotation)).Append('}');
                }
                json.Append("\n],\n\"meshes\":[\n");
                var renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                float bindError = 0f;
                for (int k = 0; k < renderers.Length; k++)
                {
                    SkinnedMeshRenderer r = renderers[k];
                    Mesh mesh = r.sharedMesh;
                    Matrix4x4 toWorld = r.transform.localToWorldMatrix;
                    // The bind poses must agree with the bones as they stand, or world positions would not be the rest pose.
                    Matrix4x4[] bind = mesh.bindposes;
                    for (int b = 0; b < r.bones.Length && b < bind.Length; b++)
                    {
                        if (r.bones[b] == null) continue;
                        Matrix4x4 m = r.bones[b].localToWorldMatrix * bind[b];
                        for (int e = 0; e < 16; e++) bindError = Mathf.Max(bindError, Mathf.Abs(m[e] - toWorld[e]));
                    }
                    Vector3[] v = mesh.vertices, n = mesh.normals;
                    BoneWeight[] w = mesh.boneWeights;
                    json.Append(k > 0 ? ",\n" : "").Append("{\"name\":\"").Append(r.name).Append("\",\"bones\":[")
                        .Append(string.Join(",", r.bones.Select(b => "\"" + (b != null ? b.name : "") + "\""))).Append("],\n\"v\":[");
                    for (int i = 0; i < v.Length; i++) json.Append(i > 0 ? "," : "").Append(F(toWorld.MultiplyPoint3x4(v[i])));
                    json.Append("],\n\"n\":[");
                    for (int i = 0; i < n.Length; i++) json.Append(i > 0 ? "," : "").Append(F(toWorld.MultiplyVector(n[i]).normalized));
                    json.Append("],\n\"w\":[");
                    for (int i = 0; i < w.Length; i++)
                        json.Append(i > 0 ? "," : "").Append(w[i].boneIndex0).Append(',').Append(S(w[i].weight0)).Append(',').Append(w[i].boneIndex1).Append(',').Append(S(w[i].weight1))
                            .Append(',').Append(w[i].boneIndex2).Append(',').Append(S(w[i].weight2)).Append(',').Append(w[i].boneIndex3).Append(',').Append(S(w[i].weight3));
                    json.Append("],\n\"submeshes\":[");
                    for (int s = 0; s < mesh.subMeshCount; s++) json.Append(s > 0 ? "," : "").Append('[').Append(string.Join(",", mesh.GetTriangles(s))).Append(']');
                    json.Append("],\"materials\":[").Append(string.Join(",", r.sharedMaterials.Select(m => "\"" + (m != null ? m.name : "") + "\""))).Append("]}");
                }
                json.Append("\n],\n\"bindError\":").Append(S(bindError)).Append("\n}\n");
                Directory.CreateDirectory(Path.GetDirectoryName(Output));
                File.WriteAllText(Output, json.ToString());
                Debug.Log("[PlayerRest] wrote " + Output + ": " + all.Length + " transforms, " + renderers.Length + " skinned meshes, bind error " + bindError.ToString("0.00000", CultureInfo.InvariantCulture));
            }
            finally { Object.DestroyImmediate(model); }
        }

        private static string S(float f) => f.ToString("0.#####", CultureInfo.InvariantCulture);
        private static string F(Vector3 v) => S(v.x) + "," + S(v.y) + "," + S(v.z);
        private static string V(Vector3 v) => "[" + F(v) + "]";
        private static string Q(Quaternion q) => "[" + S(q.x) + "," + S(q.y) + "," + S(q.z) + "," + S(q.w) + "]";
    }
}
#endif
