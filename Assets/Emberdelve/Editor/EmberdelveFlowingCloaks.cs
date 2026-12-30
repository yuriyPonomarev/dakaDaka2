#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Emberdelve.Items;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// The two cloaks as flowing cloth: one skinned mesh per cloak whose sheet follows a grid of simulated points
    /// (<see cref="Emberdelve.Player.WornClothSimulation"/>), while the capelet and clasp stay rigid on the upper spine.
    /// Body capsules for the simulation are fitted here from the Human mesh. Only the two cloak entries of the visual
    /// catalog, their meshes and their display prefabs are written.
    /// </summary>
    public static class EmberdelveFlowingCloaks
    {
        public const int Revision = 8;
        public const int Columns = 8, Rows = 10;
        const string Art = "Assets/Emberdelve/Art/Models/Equipment";
        const string Prefabs = "Assets/Emberdelve/Prefabs/Visual/Equipment";
        const string CatalogPath = "Assets/Emberdelve/Resources/Emberdelve/ItemVisualCatalog.asset";
        const int MeshRows = 30, MeshColumns = 40;
        const int TriangleBudget = 18000;
        /// <summary>Thickness of worn armour over the bare body that the capsules must also clear.</summary>
        const float ArmourAllowance = .022f;

        [MenuItem("Emberdelve/Art/Rebuild Flowing Cloaks")]
        public static void CreateCloakAssets()
        {
            Material Load(string name) => AssetDatabase.LoadAssetAtPath<Material>(Art + "/" + name + ".mat")
                ?? throw new InvalidOperationException("Missing cloak material " + name + "; run the item armor builder first");
            Material ash = Load("AshWool"), ember = Load("EmberWool"), edge = Load("DarkSeamLeather"), metal = Load("OxidisedBrass");
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(EmberdelveUnifiedHuman.ModelPath);
            if (source == null) throw new InvalidOperationException("Existing Human rig is missing");
            var catalog = AssetDatabase.LoadAssetAtPath<ItemVisualCatalog>(CatalogPath);
            if (catalog == null) throw new InvalidOperationException("Missing item visual catalog");
            var mannequin = Object.Instantiate(source);
            mannequin.hideFlags = HideFlags.HideAndDontSave;
            mannequin.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            try
            {
                var rig = mannequin.GetComponentInChildren<Animator>();
                if (rig == null) rig = mannequin.AddComponent<Animator>();
                rig.avatar = AssetDatabase.LoadAllAssetsAtPath(EmberdelveUnifiedHuman.ModelPath).OfType<Avatar>().First(a => a.isHuman);
                rig.Rebind();
                var body = new Body(rig);
                var entries = new List<ItemVisualCatalog.Entry>(catalog.entries ?? Array.Empty<ItemVisualCatalog.Entry>());
                Build("ashen_cloak", false, body, new[] { ash, edge, metal }, entries);
                Build("emberthread_mantle", true, body, new[] { ember, edge, metal }, entries);
                catalog.entries = entries.ToArray();
                EditorUtility.SetDirty(catalog);
                AssetDatabase.SaveAssets();
            }
            finally { Object.DestroyImmediate(mannequin); }
        }

        static void Build(string id, bool ornate, Body body, Material[] materials, List<ItemVisualCatalog.Entry> entries)
        {
            float top = body.Neck.position.y - .025f;
            float length = ornate ? 1.02f : 1.14f;
            // The pinned edge lies on the upper back and shoulders (clear of worn armour); below it the sheet eases a hand's breadth off the body.
            float backZ = body.RearmostTorso(top - .35f, top - .08f) - .04f;
            Vector3 Cloth(float u, float t, bool folds)
            {
                float width = Mathf.Lerp(.22f, ornate ? .43f : .38f, t);
                float hem = .028f * Mathf.Sin(u * 15f) + .009f * Mathf.Sin(u * 31f);
                // Uneven gathers that open toward the hem and vanish at the pinned edge (a regular wave reads as corrugated sheet).
                float open = Mathf.SmoothStep(0f, 1f, t / .18f);
                float fold = folds ? open * (.006f + .024f * t) * (Mathf.Sin(u * 12.5f + 1.1f * Mathf.Sin(t * 3.7f) + .6f) * (.75f + .25f * Mathf.Sin(u * 3.1f + 1f))
                    + .5f * Mathf.Sin(u * 27f - 1.9f * t + 2f) * (.5f + .5f * Mathf.Sin(u * 5.3f))) : 0f;
                float shoulder = u * u * (1f - Mathf.SmoothStep(0f, 1f, t / .35f));
                return new Vector3(u * width, top - .045f * u * u * (1f - t) - length * t + (folds ? hem * Mathf.Pow(t, 8) : 0f),
                    backZ - .03f * Mathf.SmoothStep(0f, 1f, t / .2f) - .05f * t + .05f * shoulder + fold);
            }

            var g = new Sheet();
            g.Grid(MeshRows, MeshColumns, (r, c) =>
            {
                float u = c / (float)MeshColumns * 2 - 1, t = r / (float)MeshRows;
                return (Cloth(u, t, true), new Vector2(u, t));
            }, 0);
            foreach (float side in new[] { -1f, 1f })
            {
                var hem = new List<Vector3>(); var tags = new List<Vector2>();
                for (int i = 0; i <= MeshRows; i++) { float t = i / (float)MeshRows; hem.Add(Cloth(side, t, true)); tags.Add(new Vector2(side, t)); }
                g.Tube(hem, tags, .004f, 1, 6);
                if (ornate) for (int i = 1; i < 22; i++)
                {
                    float ta = (i - .2f) / 22f, tb = (i + .2f) / 22f;
                    g.Tube(new[] { Cloth(side * .93f, ta, true), Cloth(side * .88f, tb, true) },
                        new[] { new Vector2(side * .93f, ta), new Vector2(side * .88f, tb) }, .0017f, 2, 5);
                }
            }
            {
                var bottom = new List<Vector3>(); var tags = new List<Vector2>();
                for (int i = 0; i <= MeshColumns; i++) { float u = i / (float)MeshColumns * 2 - 1; bottom.Add(Cloth(u, 1, true)); tags.Add(new Vector2(u, 1)); }
                g.Tube(bottom, tags, .004f, 1, 6);
            }
            // Shoulder capelet wraps toward a circular clasp at the sternum, leaving the front body open. Rigid on the upper spine.
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 corner = Cloth(side * .9f, .015f, false);
                var controls = new[] { corner, new Vector3(side * .205f, top - .025f, corner.z + .09f), new Vector3(side * .16f, top - .045f, .045f), new Vector3(side * .025f, top - .075f, .15f) };
                var line = new List<Vector3>();
                for (int i = 0; i <= 24; i++)
                {
                    float t = i / 24f;
                    line.Add(Mathf.Pow(1 - t, 3) * controls[0] + 3 * (1 - t) * (1 - t) * t * controls[1] + 3 * (1 - t) * t * t * controls[2] + t * t * t * controls[3]);
                }
                g.SoftRibbon(line, Vector3.right, .038f, 0);
                var outer = new List<Vector3>();
                for (int i = 0; i < line.Count; i++) outer.Add(line[i] + Vector3.right * (side * .034f * Mathf.Sin(Mathf.PI * (.1f + .8f * i / (line.Count - 1f)))));
                g.Tube(outer, null, .0028f, 1, 6);
            }
            g.Ellipsoid(new Vector3(0, top - .075f, .157f), new Vector3(.032f, .027f, .008f), 2, 16, 8);
            g.Ellipsoid(new Vector3(0, top - .075f, .165f), new Vector3(.014f, .014f, .005f), 1, 12, 6);

            Transform anchor = body.Anchor;
            var rest = new Vector3[Columns * Rows];
            var clearance = new float[Rows];
            for (int r = 0; r < Rows; r++)
            {
                float t = r / (float)(Rows - 1);
                clearance[r] = .012f + .012f * Mathf.SmoothStep(0f, 1f, t / .2f) + .034f * t;
                for (int c = 0; c < Columns; c++) rest[r * Columns + c] = anchor.InverseTransformPoint(Cloth(c / (float)(Columns - 1) * 2 - 1, t, false));
            }
            var skinned = SaveMesh(g.Skinned(anchor.worldToLocalMatrix, rest), id + "_FlowingCloth_Skin");
            var shown = SaveMesh(g.Static(), id + "_DrapedCloth_Display");
            int triangles = skinned.triangles.Length / 3;
            if (triangles > TriangleBudget) throw new InvalidOperationException("Item mesh budget exceeded: " + id + " triangles=" + triangles);

            var display = new GameObject("IV_" + id);
            GameObject prefab;
            try
            {
                var obj = new GameObject("DrapedCloth", typeof(MeshFilter), typeof(MeshRenderer));
                obj.transform.SetParent(display.transform, false);
                obj.GetComponent<MeshFilter>().sharedMesh = shown;
                obj.GetComponent<MeshRenderer>().sharedMaterials = materials;
                // A shared centred pivot gives drops and thumbnail cameras predictable framing.
                obj.transform.localPosition = -shown.bounds.center;
                prefab = PrefabUtility.SaveAsPrefabAsset(display, Prefabs + "/IV_" + id + ".prefab");
            }
            finally { Object.DestroyImmediate(display); }

            var entry = entries.FirstOrDefault(e => e != null && e.itemId == id);
            if (entry == null) { entry = new ItemVisualCatalog.Entry { itemId = id }; entries.Add(entry); }
            entry.worldPrefab = prefab;
            entry.worn = Array.Empty<ItemVisualCatalog.WearPart>();
            entry.skin = null;
            entry.cloth = new ItemVisualCatalog.WearCloth
            {
                anchorBone = anchor.name, mesh = skinned, materials = materials, columns = Columns, rows = Rows, rest = rest,
                back = anchor.InverseTransformDirection(Vector3.back).normalized, rowClearance = clearance, colliders = body.Capsules(),
            };
            // The rigid shell this replaces is no longer referenced by anything.
            string old = Art + "/" + id + "_DrapedCloth_Worn.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(old) != null) AssetDatabase.DeleteAsset(old);
            Debug.Log("[FlowingCloaks] " + id + " triangles=" + triangles + " vertices=" + skinned.vertexCount + " points=" + rest.Length +
                " capsules=" + entry.cloth.colliders.Length + " anchor=" + anchor.name + " submeshes=" + skinned.subMeshCount);
        }

        static Mesh SaveMesh(Mesh mesh, string name)
        {
            mesh.name = name; string path = Art + "/" + name + ".asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            // Rewrite through the Mesh API and upload: CopySerialized leaves the GPU copy of an existing asset stale.
            old.Clear(); old.indexFormat = mesh.indexFormat;
            old.vertices = mesh.vertices; old.normals = mesh.normals; old.tangents = mesh.tangents; old.uv = mesh.uv;
            old.boneWeights = mesh.boneWeights; old.bindposes = mesh.bindposes;
            old.subMeshCount = mesh.subMeshCount;
            for (int i = 0; i < mesh.subMeshCount; i++) old.SetTriangles(mesh.GetTriangles(i), i);
            old.bounds = mesh.bounds; old.name = name;
            old.UploadMeshData(false);
            EditorUtility.SetDirty(old); Object.DestroyImmediate(mesh); return old;
        }

        /// <summary>The Human in its bind pose: the bones the cloak hangs from and the capsules that stand in for the body.</summary>
        sealed class Body
        {
            public readonly Transform Neck, Anchor;
            readonly Animator rig;
            readonly Transform[] bones;
            readonly Vector3[] vertices;
            readonly string[] owner;

            public Body(Animator rig)
            {
                this.rig = rig;
                Neck = rig.GetBoneTransform(HumanBodyBones.Neck) ?? throw new InvalidOperationException("Missing humanoid bone: Neck");
                // The spine segment that carries the shoulders (this rig has no humanoid UpperChest).
                Anchor = Neck.parent;
                var skin = rig.GetComponentInChildren<SkinnedMeshRenderer>(true);
                bones = skin.bones;
                var mesh = skin.sharedMesh;
                var local = mesh.vertices; var weights = mesh.boneWeights;
                var matrix = skin.transform.localToWorldMatrix;
                vertices = new Vector3[local.Length]; owner = new string[local.Length];
                for (int i = 0; i < local.Length; i++)
                {
                    vertices[i] = matrix.MultiplyPoint3x4(local[i]);
                    owner[i] = bones[EmberdelveFirstPersonArms.DominantBone(weights[i])].name;
                }
            }

            static bool IsArm(string name) => name.Contains("arm") || name.Contains("wrist") || name.Contains("finger") || name.Contains("metacarpal") || name.Contains("clavicle") || name.Contains("shoulder");

            public float RearmostTorso(float from, float to)
            {
                float z = float.MaxValue;
                for (int i = 0; i < vertices.Length; i++)
                    if (!IsArm(owner[i]) && vertices[i].y >= from && vertices[i].y <= to) z = Mathf.Min(z, vertices[i].z);
                if (z == float.MaxValue) throw new InvalidOperationException("No torso vertices between " + from + " and " + to);
                return z;
            }

            Transform Named(string name) => bones.FirstOrDefault(b => b != null && b.name == name) ?? throw new InvalidOperationException("Missing rig bone " + name);
            Transform Human(HumanBodyBones bone) => rig.GetBoneTransform(bone) ?? throw new InvalidOperationException("Missing humanoid bone: " + bone);

            public ItemVisualCatalog.ClothCapsule[] Capsules()
            {
                var list = new List<ItemVisualCatalog.ClothCapsule>();
                // Torso: stacked bars across the body, each as deep as the body is at that height.
                var spine = new List<Transform> { Human(HumanBodyBones.Hips) };
                for (var bone = Anchor; bone != null && bone != spine[0] && bone != rig.transform; bone = bone.parent) spine.Insert(1, bone);
                float shoulders = Anchor.position.y + .10f;
                for (float y = Human(HumanBodyBones.LeftUpperLeg).position.y - .08f; y <= shoulders; y += .09f)
                {
                    float zMin = float.MaxValue, zMax = float.MinValue, xMin = float.MaxValue, xMax = float.MinValue;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        if (IsArm(owner[i]) || Mathf.Abs(vertices[i].y - y) > .035f) continue;
                        zMin = Mathf.Min(zMin, vertices[i].z); zMax = Mathf.Max(zMax, vertices[i].z);
                        xMin = Mathf.Min(xMin, vertices[i].x); xMax = Mathf.Max(xMax, vertices[i].x);
                    }
                    if (zMin == float.MaxValue) continue;
                    float radius = (zMax - zMin) * .5f, z = (zMax + zMin) * .5f;
                    float left = Mathf.Min(xMin + radius, 0f), right = Mathf.Max(xMax - radius, 0f);
                    Transform bone = spine[0];
                    foreach (var candidate in spine) if (candidate.position.y <= y + .02f) bone = candidate;
                    list.Add(Capsule(bone, bone, new Vector3(left, y, z), new Vector3(right, y, z), radius + ArmourAllowance));
                }
                foreach (bool leftSide in new[] { true, false })
                {
                    string s = leftSide ? ".L" : ".R";
                    Limb(list, Human(leftSide ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg), Human(leftSide ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg), n => n.StartsWith("upperleg") && n.EndsWith(s));
                    Limb(list, Human(leftSide ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg), Human(leftSide ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot), n => n.StartsWith("lowerleg") && n.EndsWith(s));
                    Limb(list, Human(leftSide ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot), Human(leftSide ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes), n => (n.StartsWith("foot") || n.StartsWith("toe")) && n.EndsWith(s));
                    Limb(list, Human(leftSide ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm), Human(leftSide ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm), n => n.StartsWith("upperarm") && n.EndsWith(s));
                    Limb(list, Human(leftSide ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm), Human(leftSide ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand), n => n.StartsWith("lowerarm") && n.EndsWith(s));
                }
                // Head and neck as one capsule, so a sheet thrown upward by a fall does not cross the head.
                Transform head = Human(HumanBodyBones.Head);
                list.Add(Capsule(Neck, head, Neck.position, head.position + Vector3.up * .08f, .105f));
                return list.ToArray();
            }

            void Limb(List<ItemVisualCatalog.ClothCapsule> list, Transform from, Transform to, Func<string, bool> owns)
            {
                Vector3 a = from.position, b = to.position, axis = (b - a).normalized;
                float length = (b - a).magnitude;
                var offsets = new List<Vector3>();
                for (int i = 0; i < vertices.Length; i++)
                {
                    if (!owns(owner[i])) continue;
                    float along = Vector3.Dot(vertices[i] - a, axis);
                    if (along < 0f || along > length) continue;
                    offsets.Add(vertices[i] - a - axis * along);
                }
                if (offsets.Count < 8) throw new InvalidOperationException("Too few body vertices between " + from.name + " and " + to.name);
                // The bone line runs off-centre through the limb; shift the capsule to the middle of the flesh around it.
                Vector3 centre = Vector3.zero;
                foreach (var offset in offsets) centre += offset;
                centre /= offsets.Count;
                var distances = offsets.Select(o => (o - centre).magnitude).OrderBy(d => d).ToArray();
                float radius = Mathf.Clamp(distances[(int)(distances.Length * .85f)], .035f, .13f);
                list.Add(Capsule(from, to, a + centre, b + centre, radius + ArmourAllowance));
            }

            static ItemVisualCatalog.ClothCapsule Capsule(Transform boneA, Transform boneB, Vector3 a, Vector3 b, float radius) => new ItemVisualCatalog.ClothCapsule
            { boneA = boneA.name, boneB = boneB.name, localA = boneA.InverseTransformPoint(a), localB = boneB.InverseTransformPoint(b), radius = radius };
        }

        /// <summary>Mesh builder whose vertices remember where on the sheet (u across -1..1, t down 0..1) they belong; untagged vertices are rigid.</summary>
        sealed class Sheet
        {
            static readonly Vector2 Rigid = new Vector2(float.NaN, float.NaN);
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<Vector2> tags = new List<Vector2>();
            readonly List<int>[] faces = { new List<int>(), new List<int>(), new List<int>() };
            int Add(Vector3 p, Vector2 tex, Vector2 tag) { vertices.Add(p); uv.Add(tex); tags.Add(tag); return vertices.Count - 1; }
            void Tri(int a, int b, int c, int mat) { faces[mat].Add(a); faces[mat].Add(b); faces[mat].Add(c); }

            public void Grid(int rows, int cols, Func<int, int, (Vector3, Vector2)> point, int mat)
            {
                int start = vertices.Count;
                for (int r = 0; r <= rows; r++) for (int c = 0; c <= cols; c++)
                {
                    var (p, tag) = point(r, c);
                    Add(p, new Vector2(c / (float)cols * 2, r / (float)rows * 3), tag);
                }
                // The cloth materials render both sides; duplicate reverse faces would cancel the smooth normals.
                for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++)
                { int a = start + r * (cols + 1) + c, b = a + cols + 1; Tri(a, a + 1, b, mat); Tri(a + 1, b + 1, b, mat); }
            }
            public void Tube(IReadOnlyList<Vector3> line, IReadOnlyList<Vector2> lineTags, float radius, int mat, int sides)
            {
                int start = vertices.Count;
                for (int i = 0; i < line.Count; i++)
                {
                    Vector3 tangent = (line[Mathf.Min(i + 1, line.Count - 1)] - line[Mathf.Max(i - 1, 0)]).normalized;
                    Vector3 u = Vector3.Cross(tangent, Mathf.Abs(tangent.y) > .9f ? Vector3.right : Vector3.up).normalized;
                    Vector3 v = Vector3.Cross(tangent, u);
                    for (int c = 0; c <= sides; c++)
                    {
                        float a = c * 2 * Mathf.PI / sides;
                        Add(line[i] + radius * (u * Mathf.Cos(a) + v * Mathf.Sin(a)), new Vector2(c / (float)sides, i * .1f), lineTags != null ? lineTags[i] : Rigid);
                    }
                }
                for (int i = 0; i < line.Count - 1; i++) for (int c = 0; c < sides; c++)
                { int a = start + i * (sides + 1) + c, b = a + sides + 1; Tri(a, b, a + 1, mat); Tri(a + 1, b, b + 1, mat); }
            }
            public void SoftRibbon(IReadOnlyList<Vector3> line, Vector3 widthAxis, float width, int mat)
            {
                int start = vertices.Count;
                for (int i = 0; i < line.Count; i++)
                {
                    float t = i / (line.Count - 1f);
                    float half = width * Mathf.Sin(Mathf.PI * (.1f + .8f * t));
                    Add(line[i] - widthAxis * half, new Vector2(0, t), Rigid);
                    Add(line[i] + widthAxis * half, new Vector2(1, t), Rigid);
                }
                for (int i = 0; i < line.Count - 1; i++) { int a = start + i * 2; Tri(a, a + 1, a + 2, mat); Tri(a + 1, a + 3, a + 2, mat); }
            }
            public void Ellipsoid(Vector3 center, Vector3 size, int mat, int sides, int rings)
            {
                Grid(rings, sides, (r, c) =>
                {
                    float a = c * 2 * Mathf.PI / sides, b = r * Mathf.PI / rings;
                    return (center + Vector3.Scale(size, new Vector3(Mathf.Sin(b) * Mathf.Sin(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Cos(a))), Rigid);
                }, mat);
            }

            Mesh Make(Matrix4x4 matrix)
            {
                var mesh = new Mesh();
                mesh.SetVertices(vertices.Select(matrix.MultiplyPoint3x4).ToList()); mesh.SetUVs(0, uv);
                mesh.subMeshCount = faces.Length;
                for (int i = 0; i < faces.Length; i++) mesh.SetTriangles(faces[i], i);
                mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
                return mesh;
            }
            public Mesh Static() => Make(Matrix4x4.identity);

            /// <summary>Mesh in the anchor's space: bone 0 is the anchor, bones 1.. the grid points; a sheet vertex blends its four surrounding points.</summary>
            public Mesh Skinned(Matrix4x4 toAnchor, Vector3[] rest)
            {
                var mesh = Make(toAnchor);
                var weights = new BoneWeight[vertices.Count];
                var slot = new (int bone, float weight)[4];
                for (int i = 0; i < weights.Length; i++)
                {
                    Vector2 tag = tags[i];
                    if (float.IsNaN(tag.x)) { weights[i] = new BoneWeight { boneIndex0 = 0, weight0 = 1 }; continue; }
                    float gc = Mathf.Clamp01((tag.x + 1) * .5f) * (Columns - 1), gr = Mathf.Clamp01(tag.y) * (Rows - 1);
                    int c0 = Mathf.Min((int)gc, Columns - 2), r0 = Mathf.Min((int)gr, Rows - 2);
                    float fc = gc - c0, fr = gr - r0;
                    slot[0] = (1 + r0 * Columns + c0, (1 - fc) * (1 - fr));
                    slot[1] = (1 + r0 * Columns + c0 + 1, fc * (1 - fr));
                    slot[2] = (1 + (r0 + 1) * Columns + c0, (1 - fc) * fr);
                    slot[3] = (1 + (r0 + 1) * Columns + c0 + 1, fc * fr);
                    Array.Sort(slot, (x, y) => y.weight.CompareTo(x.weight));
                    weights[i] = new BoneWeight
                    {
                        boneIndex0 = slot[0].bone, weight0 = slot[0].weight, boneIndex1 = slot[1].bone, weight1 = slot[1].weight,
                        boneIndex2 = slot[2].bone, weight2 = slot[2].weight, boneIndex3 = slot[3].bone, weight3 = slot[3].weight,
                    };
                }
                var bind = new Matrix4x4[rest.Length + 1];
                bind[0] = Matrix4x4.identity;
                for (int i = 0; i < rest.Length; i++) bind[i + 1] = Matrix4x4.Translate(-rest[i]);
                mesh.boneWeights = weights; mesh.bindposes = bind;
                return mesh;
            }
        }
    }
}
#endif
