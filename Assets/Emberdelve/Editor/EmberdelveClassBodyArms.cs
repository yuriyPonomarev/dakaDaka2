#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Emberdelve.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// First-person arms made from the class's own third-person body (owner, 7 Dec 2026: "the first-person hands must be the
    /// same as the third-person ones"). The arm triangles of the low-poly Warrior and Archer parts (skin, sleeves, bracers,
    /// gloves; SourceArt/Original/LowPolyPlayers/&lt;Class&gt;_parts.json, as EmberdelveLowPolyClassVisuals builds the bodies)
    /// keep their part names, vertex colours, rest grain and material, and are moved onto the first-person skeleton
    /// (the Crypt Delver arms prefab: avatar, controller, grips and driver settings stay):
    /// - first the prefab's fingers are fitted to the body's: knuckles where the body has them, segments the body's lengths,
    ///   every joint slid along its own bone only (moving the joints anywhere else turned the avatar's curls sideways);
    /// - the palm as one piece, turned onto the first-person palm (its size the body's after the fitting);
    /// - the forearm, the upper arm and every finger segment along its own bone, stretched to the first-person bone length
    ///   (the arm's; the fingers' are now the body's), its girth kept.
    /// Every segment is turned about its bone by the back of the hand of that side, so the forearm's straps and the glove's
    /// cuff stay where the body has them. Hoods, quivers, cloaks and pauldrons are not arms and stay out.
    /// Install writes the warrior and archer entries of WeaponViewModelSet.classArms; the default arms and the mage's stay.
    /// </summary>
    public static class EmberdelveClassBodyArms
    {
        public const string Folder = "Assets/Emberdelve/Art/Models/FirstPerson/ClassBodyArms";
        public static readonly (string className, string classId)[] Classes = { ("Warrior", "warrior"), ("Archer", "archer") };
        public static string PrefabPath(string className) => Folder + "/" + className + "BodyArms.prefab";

        static readonly string[] SkippedParts = { "Hood", "Quiver", "Cloak", "Shoulder", "GreatHelm" };
        static readonly string[] Digits = { "Thumb", "Index", "Middle", "Ring", "Little" };
        static readonly string[] Segments = { "Proximal", "Intermediate", "Distal" };
        const float KeepArmWeight = .5f;

        [Serializable] class PartsFile { public string format; public string character; public Part[] parts; }
        [Serializable] class Part { public string name; public string[] bones; public float[] v, n, c, a, ww; public int[] t, wi; }

        [MenuItem("Emberdelve/Visual/Build Class Body First-Person Arms")]
        public static void MenuBuild() { Debug.Log("[ClassBodyArms] " + Build(true)); }

        /// <summary>Batch entry: builds and installs, then exits with 0 (or 1 on an exception).</summary>
        public static void BuildBatch()
        {
            try { Debug.Log("[ClassBodyArms] " + Build(true)); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        public static string Build(bool install)
        {
            EmberdelveVisualSetup.EnsureFolder(Folder);
            var report = Classes.Select(c => c.className + ": " + Build(c.className)).ToList();
            AssetDatabase.SaveAssets();
            if (install)
            {
                WeaponViewModelSet set = WeaponViewModelSet.Load();
                var table = (set.classArms ?? new WeaponViewModelSet.ClassArms[0]).Where(e => e != null).ToList();
                foreach (var (className, classId) in Classes)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(className));
                    if (prefab == null) throw new InvalidOperationException("Not built: " + PrefabPath(className));
                    var entry = table.FirstOrDefault(e => e.classId == classId);
                    if (entry == null) table.Add(entry = new WeaponViewModelSet.ClassArms { classId = classId });
                    entry.prefab = prefab;
                }
                set.classArms = table.ToArray();
                EditorUtility.SetDirty(set);
                AssetDatabase.SaveAssets();
                report.Add("installed: " + string.Join(", ", Classes.Select(c => c.classId + " -> " + c.className + "BodyArms")));
            }
            return string.Join("\n", report);
        }

        static string Build(string className)
        {
            PartsFile file = Load(className);
            var material = AssetDatabase.LoadAssetAtPath<Material>(EmberdelveLowPolyClassVisuals.MaterialPath);
            if (material == null) throw new InvalidOperationException("Missing " + EmberdelveLowPolyClassVisuals.MaterialPath);
            var humanModel = AssetDatabase.LoadAssetAtPath<GameObject>(EmberdelveUnifiedHuman.ModelPath);
            Avatar bodyAvatar = AssetDatabase.LoadAllAssetsAtPath(EmberdelveUnifiedHuman.ModelPath).OfType<Avatar>().First(a => a.isHuman);

            GameObject body = Object.Instantiate(humanModel);
            GameObject root = PrefabUtility.LoadPrefabContents(EmberdelveMeshyCharacter.ArmsPrefab);
            try
            {
                // The parts are in the body model's world space at its rest pose with the root at the origin (as the body builder reads them).
                body.transform.position = Vector3.zero;
                Dictionary<string, Transform> bodyBones = ByName(body);
                Dictionary<string, string> bodyHuman = HumanMap(bodyAvatar);          // bone name -> HumanBodyBones name
                Animator animator = root.GetComponentInChildren<Animator>(true);
                Dictionary<string, string> fpHuman = HumanMap(animator.avatar);
                Dictionary<string, Transform> fpBones = ByName(root);
                Transform FpBone(string human) => fpBones[fpHuman.First(p => p.Value == human).Key];
                Vector3 BodyJoint(string human) => bodyBones[bodyHuman.First(p => p.Value == human).Key].position;
                Vector3 FpJoint(string human) => FpBone(human).position;
                Transform BodyBone(string human) => bodyBones[bodyHuman.First(p => p.Value == human).Key];
                Quaternion BodyTurn(string human, string from) => BodyBone(human).rotation * Quaternion.Inverse(BodyBone(from).rotation);

                SkinnedMeshRenderer template = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single();

                var notes = new List<string>();
                // The first-person fingers fitted to the body's: every knuckle where the body has it on the palm (the palms laid on
                // each other by wrist, middle knuckle and back of the hand, unscaled), every segment the body's length. Each joint
                // only slides along its own bone, so the avatar's curl axes and the baked grip rotations still bend every finger in
                // its own plane. (The prefab's fingers are 1.2 to 2.1 times the body's: stretched onto them the body's fingers
                // turned into straws.)
                foreach (string side in new[] { "Left", "Right" })
                {
                    Vector3 bw = BodyJoint(side + "Hand"), fw = FpJoint(side + "Hand");
                    Quaternion turn = Frame(FpJoint(side + "MiddleProximal") - fw, Dorsal(FpJoint, side))
                                      * Quaternion.Inverse(Frame(BodyJoint(side + "MiddleProximal") - bw, Dorsal(BodyJoint, side)));
                    foreach (string digit in Digits)
                    {
                        Transform[] fp = Segments.Select(s => FpBone(side + digit + s)).ToArray();
                        Vector3[] bj = Segments.Select(s => BodyJoint(side + digit + s)).ToArray();
                        float before = (fp[2].position - fp[0].position).magnitude;
                        float tipRatio = (bj[2] - bj[1]).magnitude / (fp[2].position - fp[1].position).magnitude;
                        fp[0].position = fw + turn * (bj[0] - bw);
                        for (int k = 1; k < 3; k++)
                            fp[k].position = fp[k - 1].position + (fp[k].position - fp[k - 1].position).normalized * (bj[k] - bj[k - 1]).magnitude;
                        // Past the last joint (end bones, helpers): as the body's end bone, or as the middle segment.
                        Transform bodyDistal = BodyBone(side + digit + "Distal");
                        foreach (Transform child in fp[2])
                        {
                            Vector3 offset = child.position - fp[2].position;
                            float length = bodyDistal.childCount > 0 ? (bodyDistal.GetChild(0).position - bj[2]).magnitude : offset.magnitude * tipRatio;
                            if (offset.sqrMagnitude > 1e-12f) child.position = fp[2].position + offset.normalized * length;
                        }
                        notes.Add($"{side}{digit} {before * 1000f:0}->{(fp[2].position - fp[0].position).magnitude * 1000f:0} mm");
                    }
                }

                // Segment maps, per side: world (body rest) -> world (first-person prefab with the fitted fingers).
                var maps = new Dictionary<string, Matrix4x4>();
                var normalMaps = new Dictionary<string, Matrix4x4>();
                foreach (string side in new[] { "Left", "Right" })
                {
                    Vector3 bDorsal = Dorsal(BodyJoint, side), fDorsal = Dorsal(FpJoint, side);
                    // The palm: one similarity onto the first-person palm.
                    Vector3 bw = BodyJoint(side + "Hand"), fw = FpJoint(side + "Hand");
                    Vector3 bm = BodyJoint(side + "MiddleProximal"), fm = FpJoint(side + "MiddleProximal");
                    float scale = (fm - fw).magnitude / (bm - bw).magnitude;
                    Quaternion turn = Frame(fm - fw, fDorsal) * Quaternion.Inverse(Frame(bm - bw, bDorsal));
                    Matrix4x4 hand = Matrix4x4.TRS(fw, turn, Vector3.one * scale) * Matrix4x4.Translate(-bw);
                    maps[side + "Hand"] = hand;
                    normalMaps[side + "Hand"] = Matrix4x4.Rotate(turn);
                    // Forearm, upper arm and every finger segment: along its bone, stretched to the first-person length, girth kept.
                    var chain = new List<(string bone, string next, string before)> { ("UpperArm", "LowerArm", null), ("LowerArm", "Hand", null) };
                    foreach (string digit in Digits)
                    {
                        chain.Add((digit + "Proximal", digit + "Intermediate", null));
                        chain.Add((digit + "Intermediate", digit + "Distal", null));
                        chain.Add((digit + "Distal", null, digit + "Intermediate"));
                    }
                    float lastStretch = 1f;
                    foreach (var (bone, next, before) in chain)
                    {
                        Vector3 b0 = BodyJoint(side + bone), f0 = FpJoint(side + bone);
                        // The distal segment has no joint beyond it: it runs on from the middle one, turned as its bone is turned
                        // from the middle one's, and stretched as that one.
                        Vector3 bAxis = next != null ? BodyJoint(side + next) - b0
                            : BodyTurn(side + bone, side + before) * (b0 - BodyJoint(side + before));
                        Vector3 fAxis = next != null ? FpJoint(side + next) - f0
                            : FpBone(side + bone).rotation * Quaternion.Inverse(FpBone(side + before).rotation) * (f0 - FpJoint(side + before));
                        float stretch = next != null ? fAxis.magnitude / bAxis.magnitude : lastStretch;
                        lastStretch = stretch;
                        Quaternion bf = Frame(bAxis, bDorsal), ff = Frame(fAxis, fDorsal);
                        maps[side + bone] = Matrix4x4.TRS(f0, ff, Vector3.one) * Matrix4x4.Scale(new Vector3(1f, 1f, stretch))
                                            * Matrix4x4.Rotate(Quaternion.Inverse(bf)) * Matrix4x4.Translate(-b0);
                        normalMaps[side + bone] = Matrix4x4.Rotate(ff * Quaternion.Inverse(bf));
                        if (!bone.Contains("Thumb") || next == null) notes.Add($"{side}{bone} x{stretch:0.00}");
                    }
                    notes.Add($"{side}Hand x{scale:0.000}");
                }

                // Which arm segment a body bone moves with: its nearest humanoid ancestor, folded into hand / forearm / upper arm.
                string Group(string boneName)
                {
                    for (Transform t = bodyBones[boneName]; t != null; t = t.parent)
                        if (bodyHuman.TryGetValue(t.name, out string human))
                        {
                            foreach (string side in new[] { "Left", "Right" })
                            {
                                if (human.StartsWith(side) && Digits.Any(d => human.Contains(d))) return human;
                                if (human == side + "Hand") return side + "Hand";
                                if (human == side + "LowerArm") return side + "LowerArm";
                                if (human == side + "UpperArm") return side + "UpperArm";
                            }
                            return null;
                        }
                    return null;
                }
                // Which first-person bone a body bone's weight goes to: the same humanoid bone, else the nearest humanoid ancestor there.
                Transform Target(string boneName)
                {
                    for (Transform t = bodyBones[boneName]; t != null; t = t.parent)
                        if (bodyHuman.TryGetValue(t.name, out string human) && fpHuman.ContainsValue(human)) return FpBone(human);
                    return FpBone("Hips");
                }

                // Replace the template mesh with one renderer per body part that has arm triangles.
                Transform parent = template.transform.parent;
                var bones = new List<Transform>();
                var boneIndex = new Dictionary<Transform, int>();
                int IndexOf(Transform bone)
                {
                    if (!boneIndex.TryGetValue(bone, out int i)) { i = bones.Count; bones.Add(bone); boneIndex[bone] = i; }
                    return i;
                }
                var builtParts = new List<string>();
                int totalTriangles = 0;
                foreach (Part part in file.parts)
                {
                    if (SkippedParts.Any(p => part.name.StartsWith(p, StringComparison.Ordinal))) continue;
                    int count = part.v.Length / 3;
                    var groups = new string[part.bones.Length];
                    var targets = new Transform[part.bones.Length];
                    for (int b = 0; b < part.bones.Length; b++) { groups[b] = Group(part.bones[b]); targets[b] = Target(part.bones[b]); }
                    float ArmWeight(int vtx)
                    {
                        float sum = 0f;
                        for (int k = 0; k < 4; k++) if (groups[part.wi[vtx * 4 + k]] != null) sum += part.ww[vtx * 4 + k];
                        return sum;
                    }
                    var keep = new List<int>();
                    for (int tri = 0; tri < part.t.Length; tri += 3)
                        if (ArmWeight(part.t[tri]) >= KeepArmWeight && ArmWeight(part.t[tri + 1]) >= KeepArmWeight && ArmWeight(part.t[tri + 2]) >= KeepArmWeight)
                            keep.Add(tri);
                    if (keep.Count == 0) continue;

                    var go = new GameObject(part.name);
                    go.layer = template.gameObject.layer;
                    go.transform.SetParent(parent, false);
                    go.transform.SetPositionAndRotation(template.transform.position, template.transform.rotation);
                    go.transform.localScale = template.transform.localScale;
                    Matrix4x4 toLocal = go.transform.worldToLocalMatrix;

                    var remap = new Dictionary<int, int>();
                    var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var colors = new List<Color>();
                    var rest = new List<Vector3>(); var weights = new List<BoneWeight>(); var triangles = new List<int>();
                    int Vertex(int i)
                    {
                        if (remap.TryGetValue(i, out int found)) return found;
                        var world = new Vector3(part.v[i * 3], part.v[i * 3 + 1], part.v[i * 3 + 2]);
                        var normal = new Vector3(part.n[i * 3], part.n[i * 3 + 1], part.n[i * 3 + 2]);
                        // Position and normal: the vertex's arm weights over their segment maps (weight on the chest or shoulder moves with the upper arm).
                        Vector3 p = Vector3.zero, n = Vector3.zero;
                        float total = 0f;
                        var influence = new Dictionary<Transform, float>();
                        for (int k = 0; k < 4; k++)
                        {
                            float w = part.ww[i * 4 + k];
                            if (w <= 0f) continue;
                            int b = part.wi[i * 4 + k];
                            string g = groups[b];
                            if (g == null) g = (world.x < 0f ? "Left" : "Right") + "UpperArm";   // the body's left is -x
                            p += w * maps[g].MultiplyPoint3x4(world);
                            n += w * normalMaps[g].MultiplyVector(normal);
                            total += w;
                            influence[targets[b]] = (influence.TryGetValue(targets[b], out float had) ? had : 0f) + w;
                        }
                        p /= total;
                        var top = influence.OrderByDescending(e => e.Value).Take(4).ToList();
                        float sum = top.Sum(e => e.Value);
                        var bw = new BoneWeight();
                        for (int k = 0; k < top.Count; k++)
                        {
                            int index = IndexOf(top[k].Key);
                            float w = top[k].Value / sum;
                            switch (k)
                            {
                                case 0: bw.boneIndex0 = index; bw.weight0 = w; break;
                                case 1: bw.boneIndex1 = index; bw.weight1 = w; break;
                                case 2: bw.boneIndex2 = index; bw.weight2 = w; break;
                                default: bw.boneIndex3 = index; bw.weight3 = w; break;
                            }
                        }
                        vertices.Add(toLocal.MultiplyPoint3x4(p));
                        normals.Add(toLocal.MultiplyVector(n).normalized);
                        colors.Add(new Color(Mathf.LinearToGammaSpace(part.c[i * 3]), Mathf.LinearToGammaSpace(part.c[i * 3 + 1]),
                            Mathf.LinearToGammaSpace(part.c[i * 3 + 2]), part.a[i]));
                        rest.Add(world);
                        weights.Add(bw);
                        remap[i] = vertices.Count - 1;
                        return vertices.Count - 1;
                    }
                    foreach (int tri in keep) { triangles.Add(Vertex(part.t[tri])); triangles.Add(Vertex(part.t[tri + 1])); triangles.Add(Vertex(part.t[tri + 2])); }

                    var renderer = go.AddComponent<SkinnedMeshRenderer>();
                    renderer.quality = SkinQuality.Bone4;
                    renderer.updateWhenOffscreen = true;
                    renderer.shadowCastingMode = template.shadowCastingMode;
                    renderer.receiveShadows = template.receiveShadows;
                    renderer.rootBone = template.rootBone;
                    renderer.sharedMaterial = material;
                    var mesh = new Mesh { name = className + "BodyArms_" + part.name };
                    if (vertices.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
                    mesh.SetVertices(vertices);
                    mesh.SetNormals(normals);
                    mesh.SetColors(colors);
                    mesh.SetUVs(1, rest);
                    mesh.SetTriangles(triangles, 0);
                    mesh.boneWeights = weights.ToArray();
                    mesh.RecalculateBounds();
                    // bind poses once every part has registered its bones (below)
                    renderer.sharedMesh = mesh;
                    builtParts.Add(part.name + " " + triangles.Count / 3);
                    totalTriangles += triangles.Count / 3;
                }
                if (builtParts.Count == 0) throw new InvalidOperationException(className + ": no arm triangles");

                Transform[] boneArray = bones.ToArray();
                foreach (var renderer in parent.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (renderer == template) continue;
                    Mesh mesh = renderer.sharedMesh;
                    mesh.bindposes = boneArray.Select(b => b.worldToLocalMatrix * renderer.transform.localToWorldMatrix).ToArray();
                    renderer.bones = boneArray;
                    renderer.localBounds = mesh.bounds;
                    renderer.sharedMesh = Save(mesh, Folder + "/" + mesh.name + ".asset");
                }
                if (template.transform.childCount > 0) Object.DestroyImmediate(template);
                else Object.DestroyImmediate(template.gameObject);

                // An avatar of the fitted skeleton. Every humanoid evaluation (the animator, HumanPoseHandler) puts the bones back
                // where its avatar's skeleton has them: with the prefab's avatar the fingers grew back to its lengths at runtime
                // (the archer's thumb 1.8 times the body's). Only the hands' bones move: the rest of the skeleton stays the prefab's.
                animator.avatar = Save(FittedAvatar(animator, className), Folder + "/" + className + "BodyArmsAvatar.asset");
                notes.Add("avatar " + animator.avatar.name);

                // The gloves are the body's own: an equipped glove item is not drawn over them in first person (as the class glove arms).
                var driver = new SerializedObject(root.GetComponent<FirstPersonArmsDriver>());
                driver.FindProperty("drawWornGloves").boolValue = false;
                driver.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(className));
                return $"{totalTriangles} triangles ({string.Join(", ", builtParts)}); {string.Join(", ", notes)}";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
                Object.DestroyImmediate(body);
            }
        }

        static PartsFile Load(string className)
        {
            string path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, EmberdelveLowPolyClassVisuals.SourceFolder, className + "_parts.json");
            var file = JsonUtility.FromJson<PartsFile>(File.ReadAllText(path));
            if (file?.parts == null || file.parts.Length == 0) throw new InvalidOperationException("No parts in " + path);
            return file;
        }

        static Dictionary<string, Transform> ByName(GameObject root)
        {
            var map = new Dictionary<string, Transform>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (!map.ContainsKey(t.name)) map.Add(t.name, t);
            return map;
        }

        /// <summary>Skeleton bone name -> HumanBodyBones name ("Left Thumb Proximal" -> "LeftThumbProximal").</summary>
        static Dictionary<string, string> HumanMap(Avatar avatar)
        {
            if (avatar == null || !avatar.isHuman) throw new InvalidOperationException("No humanoid avatar");
            var map = new Dictionary<string, string>();
            foreach (HumanBone bone in avatar.humanDescription.human)
                if (!string.IsNullOrEmpty(bone.boneName)) map[bone.boneName] = bone.humanName.Replace(" ", "");
            return map;
        }

        /// <summary>The back of the hand of one side, from its knuckles (the same rule on both skeletons, so it agrees between them).</summary>
        static Vector3 Dorsal(Func<string, Vector3> joint, string side)
        {
            Vector3 across = joint(side + "LittleProximal") - joint(side + "IndexProximal");
            Vector3 along = joint(side + "MiddleProximal") - joint(side + "Hand");
            return Vector3.Cross(across, along).normalized;
        }

        /// <summary>A frame whose +Z runs along the bone and whose +Y is the back of the hand square to it.</summary>
        static Quaternion Frame(Vector3 along, Vector3 dorsal) => Quaternion.LookRotation(along, Vector3.ProjectOnPlane(dorsal, along));

        /// <summary>The animator's avatar with the hands' bones (fingers, their end bones) where they stand now in the hierarchy.</summary>
        static Avatar FittedAvatar(Animator animator, string className)
        {
            HumanDescription description = animator.avatar.humanDescription;
            var moved = new Dictionary<string, Transform>();
            foreach (HumanBodyBones hand in new[] { HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
                foreach (Transform t in animator.GetBoneTransform(hand).GetComponentsInChildren<Transform>(true))
                    if (t != animator.GetBoneTransform(hand)) moved[t.name] = t;
            SkeletonBone[] skeleton = description.skeleton;
            int fitted = 0;
            for (int i = 0; i < skeleton.Length; i++)
                if (moved.TryGetValue(skeleton[i].name, out Transform t)) { skeleton[i].position = t.localPosition; fitted++; }
            // The skeleton's root is the model the avatar was made from (e.g. "CryptWarriorHero(Clone)"), the parent of a bone the
            // arms have: the animator's object takes its name while the avatar is built (the builder checks every bone's parent by
            // name). Other entries the arms no longer have (the replaced template mesh's object) are left out; a missing human bone fails.
            var present = new HashSet<string>(animator.GetComponentsInChildren<Transform>(true).Select(t => t.name));
            var human = new HashSet<string>(description.human.Select(h => h.boneName));
            FieldInfo parentField = typeof(SkeletonBone).GetField("parentName", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            string ParentOf(SkeletonBone b) => parentField != null ? parentField.GetValue(b) as string : null;
            string root = skeleton.Where(b => present.Contains(b.name)).Select(ParentOf).FirstOrDefault(p => !string.IsNullOrEmpty(p) && !present.Contains(p));
            string[] lost = skeleton.Select(b => b.name).Where(n => !present.Contains(n) && n != root).Distinct().ToArray();
            if (lost.Any(human.Contains)) throw new InvalidOperationException(className + ": human bones missing from the arms: " + string.Join(", ", lost.Where(human.Contains)));
            skeleton = skeleton.Where(b => !lost.Contains(b.name)).ToArray();
            description.skeleton = skeleton;
            string name = animator.name;
            Avatar avatar;
            try
            {
                if (root != null) animator.name = root;
                avatar = AvatarBuilder.BuildHumanAvatar(animator.gameObject, description);
            }
            finally { animator.name = name; }
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
                throw new InvalidOperationException(className + ": the fitted avatar is not a valid humanoid (" + fitted + " hand bones)");
            avatar.name = className + "BodyArmsAvatar";
            return avatar;
        }

        static Avatar Save(Avatar avatar, string path)
        {
            // An avatar has no API to copy into an existing asset: the asset is replaced (the prefab saved after takes the new one).
            AssetDatabase.CreateAsset(avatar, path);
            return avatar;
        }

        static Mesh Save(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            // Through the Mesh API, never EditorUtility.CopySerialized (it once saved meshes without vertices).
            existing.Clear();
            existing.indexFormat = mesh.indexFormat;
            existing.vertices = mesh.vertices;
            existing.normals = mesh.normals;
            existing.colors = mesh.colors;
            var rest = new List<Vector3>();
            mesh.GetUVs(1, rest);
            existing.SetUVs(1, rest);
            existing.triangles = mesh.triangles;
            existing.boneWeights = mesh.boneWeights;
            existing.bindposes = mesh.bindposes;
            existing.bounds = mesh.bounds;
            existing.name = mesh.name;
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(mesh);
            return existing;
        }
    }
}
#endif
