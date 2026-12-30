#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Emberdelve.AI;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Bakes a <see cref="MobClothSimulation"/> grid into a monster prefab: point bones under the anchor bone (a ring of columns
    /// around it, rows down the cloth) and copies of the cloth meshes skinned to those points. Left at their baked places, the
    /// points reproduce the modelled drape, so a monster whose cloth is not simulated looks exactly as authored. Rerunnable:
    /// it always starts from the imported meshes.
    /// </summary>
    public static class EmberdelveMobCloth
    {
        public const string GridName = "MobClothGrid";

        public sealed class Spec
        {
            public string prefabPath, folder, anchorBone, rendererPrefix;
            public string gridName = GridName;      // one grid per cloth; a monster may carry several
            public bool ringAroundAnchor;           // columns radiate from the anchor bone's axis instead of the cloth's own middle
            public bool anchorPointsDown;           // the anchor bone points down the cloth (a shin): the grid is turned over so its top is the bone's root
            public int columns = 16;
            public float rowSpacing = .12f;
            public float pinDepth = .05f;           // the pinned row sits this far below the top of the cloth
            public float clearance = .015f;
            public float gravityScale = 1f;
            public float[] followRate;              // per row, 1/s
            public (string a, string b)[] capsules; // body capsules between bone origins, radius measured from the body
            public float[] capsuleRadius;           // per capsule, > 0 fixes the radius instead of measuring it (a body whose
                                                    // other clothes are skinned to that bone would measure the clothes)
            public float capsulePercentile = .9f;
            public float minimumCapsule = .04f, defaultCapsule = .08f;
        }

        public sealed class Report
        {
            public int columns, rows, points, renderers, vertices, gridVertices;
            public float top, bottom;
            public readonly List<(string bones, float radius)> capsules = new List<(string, float)>();
            public override string ToString() =>
                $"{renderers} renderers, {vertices} vertices ({gridVertices} on the grid), grid {columns}x{rows} with {points} points, " +
                $"cloth {top:F2}..{bottom:F2} m on the anchor, capsules " + string.Join(", ", capsules.Select(c => $"{c.bones} {c.radius * 100f:F1} cm"));
        }

        /// <summary>
        /// Loose swing for a monster's hanging cloth (owner, 1 Dec 2026: the archer's and the fire mage's cloth looked static, then
        /// "do the same for every monster, the knight too"; at the old pull the hem kept within 2-3 cm of the drape while
        /// walking). From the second free row down the pull back to the drape and the gravity are both cut to a share: the sag at
        /// rest (gravity over pull) stays as modelled, while walking, turning and running swing the hem 4-8 times further
        /// (mirror probe `Tools/Art/ClothSwingProbe.cs`). A tenth for most cloth.
        /// </summary>
        public const float LooseShare = .1f;
        public const float LooseGravity = .06f;       // .6 x LooseShare
        /// <summary>The Bell Keeper's knee-long cape and stole: at a tenth the cape flew 80 cm off the drape running and stayed
        /// caught 30 cm up the body after a run.</summary>
        public const float LongCapeShare = .2f;
        public const float LongCapeGravity = .12f;    // .6 x LongCapeShare
        /// <summary>Trouser legs round a shin: at .3 and below the cuff wraps round the shin and stays there.</summary>
        public const float TrouserShare = .5f;

        /// <summary>Per-row pull with every row from the second free one down cut to <see cref="LooseShare"/>.</summary>
        public static float[] LooseRows(params float[] rates) => LooseRowsBy(LooseShare, rates);

        /// <summary>Per-row pull with every row from the second free one down cut to <paramref name="share"/>.</summary>
        public static float[] LooseRowsBy(float share, params float[] rates)
        {
            var loose = (float[])rates.Clone();
            for (int row = 2; row < loose.Length; row++) loose[row] *= share;
            return loose;
        }

        public static Spec OathbrokenTabard => new Spec
        {
            prefabPath = EmberdelveOathbrokenKnight.PrefabPath,
            folder = EmberdelveOathbrokenKnight.ModelFolder + "/Cloth",
            anchorBone = "Hips",
            rendererPrefix = "Madder tabard",
            columns = 12,
            rowSpacing = .13f,
            pinDepth = .05f,
            // Near the belt the panels keep their cut; lower down they swing freely and only drift back to the drape.
            followRate = LooseRows(0f, 18f, 8f, 5f, 4f, 4f, 4f, 4f),
            gravityScale = LooseGravity,
            capsules = new[] { ("UpperLeg_L", "LowerLeg_L"), ("LowerLeg_L", "Foot_L"), ("UpperLeg_R", "LowerLeg_R"), ("LowerLeg_R", "Foot_R") },
        };

        public const string ArcherVisualPath = "Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/EnemyVisual_Archer.prefab";
        private const string ArcherCloth = "Assets/Emberdelve/Art/Models/Original/SaltmarshArcher/Cloth";
        private static readonly (string, string)[] Legs =
            { ("UpperLeg_L", "LowerLeg_L"), ("LowerLeg_L", "Foot_L"), ("UpperLeg_R", "LowerLeg_R"), ("LowerLeg_R", "Foot_R") };

        /// <summary>Saltmarsh Archer: eight split linen panels and four hanging tongues around the hips (Blender
        /// `Cloth_Skirt`, split off the game mesh by `Tools/Art/SkeletonMotion/bake_game.py`).</summary>
        public static Spec SaltmarshSkirt => new Spec
        {
            prefabPath = ArcherVisualPath,
            folder = ArcherCloth,
            anchorBone = "Hips",
            rendererPrefix = "Cloth_Skirt",
            gridName = GridName + "_Skirt",
            columns = 12,
            rowSpacing = .1f,
            pinDepth = .05f,
            followRate = LooseRows(0f, 18f, 8f, 5f, 4f),
            gravityScale = LooseGravity,
            capsules = Legs,
        };

        /// <summary>Saltmarsh Archer: the torn one-shoulder cape down the back (Blender `Cloth_Mantle`). The shoulder
        /// part above the pinned row keeps its authored skin on the chest and the bow arm.</summary>
        public static Spec SaltmarshMantle => new Spec
        {
            prefabPath = ArcherVisualPath,
            folder = ArcherCloth,
            anchorBone = "Chest",
            rendererPrefix = "Cloth_Mantle",
            gridName = GridName + "_Mantle",
            ringAroundAnchor = true,
            columns = 12,
            rowSpacing = .11f,
            pinDepth = .12f,
            followRate = LooseRows(0f, 14f, 7f, 5f, 4f, 4f, 4f, 4f),
            gravityScale = LooseGravity,
            capsules = new[] { ("Chest", "Neck"), ("Spine", "Chest"), ("UpperArm_L", "LowerArm_L"), ("LowerArm_L", "Hand_L"),
                ("UpperLeg_L", "LowerLeg_L"), ("UpperLeg_R", "LowerLeg_R") },
        };

        public const string BellKeeperVisualPath = "Assets/Emberdelve/Resources/Emberdelve/NetEnemyVisuals/EnemyVisual_BellKeeper.prefab";
        private const string BellKeeperCloth = "Assets/Emberdelve/Art/Models/Original/BellKeeperTailored/Cloth";

        /// <summary>Bell Keeper: the torn linen shoulder cape to the knees (Blender `Cloth_Cape`). It wraps the torso, so
        /// its columns radiate from the chest bone; the shoulder part above the pinned row keeps its authored skin.</summary>
        public static Spec BellKeeperCape => new Spec
        {
            prefabPath = BellKeeperVisualPath,
            folder = BellKeeperCloth,
            anchorBone = "Chest",
            rendererPrefix = "Cloth_Cape",
            gridName = GridName + "_Cape",
            ringAroundAnchor = true,
            columns = 12,
            rowSpacing = .14f,
            pinDepth = .12f,
            followRate = LooseRowsBy(LongCapeShare, 0f, 14f, 7f, 5f, 4f, 4f, 4f, 4f),
            gravityScale = LongCapeGravity,
            capsules = new[] { ("Chest", "Neck"), ("Spine", "Chest"), ("UpperArm_L", "LowerArm_L"), ("LowerArm_L", "Hand_L"),
                ("UpperArm_R", "LowerArm_R"), ("LowerArm_R", "Hand_R"), ("UpperLeg_L", "LowerLeg_L"), ("UpperLeg_R", "LowerLeg_R") },
            // the belt linen is skinned to the thighs and would be measured as thigh
            capsuleRadius = new[] { 0f, 0f, 0f, 0f, 0f, 0f, .06f, .06f },
        };

        /// <summary>Bell Keeper: the long folded stole down the front to the shins (Blender `Cloth_Stole`), a narrow strip
        /// hanging from the chest over the left leg.</summary>
        public static Spec BellKeeperStole => new Spec
        {
            prefabPath = BellKeeperVisualPath,
            folder = BellKeeperCloth,
            anchorBone = "Chest",
            rendererPrefix = "Cloth_Stole",
            gridName = GridName + "_Stole",
            ringAroundAnchor = true,
            columns = 12,
            rowSpacing = .13f,
            pinDepth = .14f,
            followRate = LooseRowsBy(LongCapeShare, 0f, 14f, 7f, 5f, 4f, 4f, 4f, 4f, 4f, 4f),
            gravityScale = LongCapeGravity,
            capsules = new[] { ("Chest", "Neck"), ("Spine", "Chest"), ("UpperLeg_L", "LowerLeg_L"), ("LowerLeg_L", "Foot_L"),
                ("UpperLeg_R", "LowerLeg_R") },
            // thighs wide enough to keep the stole outside the belt linen that hangs over them, not as wide as the linen hangs
            capsuleRadius = new[] { 0f, 0f, .08f, 0f, .08f },
        };

        [MenuItem("Emberdelve/Art/Bake Oathbroken Knight Tabard Cloth")]
        public static void BakeOathbrokenTabard() => Debug.Log("[Mob cloth] Oathbroken Knight tabard: " + Bake(OathbrokenTabard));

        /// <summary>Skirt and cape of the Saltmarsh Archer visual (the in-game skeleton archer). The roster rebuild calls it.</summary>
        [MenuItem("Emberdelve/Art/Bake Saltmarsh Archer Cloth")]
        public static void BakeSaltmarshArcher()
        {
            BakeIfSplit(SaltmarshSkirt, "Saltmarsh Archer skirt");
            BakeIfSplit(SaltmarshMantle, "Saltmarsh Archer cape");
        }

        /// <summary>Cape and stole of the Bell Keeper visual. The roster rebuild calls it. The short belt linen stays on its
        /// authored thigh skin: simulated, it stretched more than the skin did (1 Dec 2026).</summary>
        [MenuItem("Emberdelve/Art/Bake Bell Keeper Cloth")]
        public static void BakeBellKeeper()
        {
            BakeIfSplit(BellKeeperCape, "Bell Keeper cape");
            BakeIfSplit(BellKeeperStole, "Bell Keeper stole");
        }

        /// <summary>
        /// Bakes the cloth when the imported model carries it as its own renderer. A model exported before its cloth was split
        /// off (`bake_game.py cloth=`) keeps its authored skin, so the visual still builds; the log says what to re-export.
        /// </summary>
        private static void BakeIfSplit(Spec spec, string label)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(spec.prefabPath);
            if (prefab == null || !prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(r => r.name.StartsWith(spec.rendererPrefix, StringComparison.Ordinal)))
            {
                Debug.LogWarning($"[Mob cloth] {label}: no {spec.rendererPrefix} renderer in {spec.prefabPath}; re-export the game model with bake_game.py cloth=<spec> to simulate it.");
                return;
            }
            Debug.Log($"[Mob cloth] {label}: " + Bake(spec));
        }

        public static Report Bake(Spec spec)
        {
            if (!AssetDatabase.IsValidFolder(spec.folder))
            {
                int cut = spec.folder.LastIndexOf('/');
                AssetDatabase.CreateFolder(spec.folder.Substring(0, cut), spec.folder.Substring(cut + 1));
            }
            var root = PrefabUtility.LoadPrefabContents(spec.prefabPath);
            try
            {
                var report = BakeInto(root, spec);
                PrefabUtility.SaveAsPrefabAsset(root, spec.prefabPath, out bool saved);
                if (!saved) throw new InvalidOperationException("Could not save " + spec.prefabPath);
                AssetDatabase.SaveAssets();
                return report;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private sealed class Source
        {
            public SkinnedMeshRenderer renderer;
            public Mesh mesh;
            public Transform[] bones;     // the imported bone list, resolved on this instance
            public Bounds bounds;
            public Vector3[] onAnchor;    // vertices in the anchor bone's frame at bind time
        }

        private static Report BakeInto(GameObject root, Spec spec)
        {
            // Only this cloth's earlier bake goes; other cloths on the same monster stay.
            foreach (var old in root.GetComponentsInChildren<MobClothSimulation>(true))
                if (old.Anchor == null || old.Anchor.name == spec.gridName) UnityEngine.Object.DestroyImmediate(old);
            var anchor = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == spec.anchorBone)
                         ?? throw new InvalidOperationException("No anchor bone " + spec.anchorBone);

            // Start from the imported cloth meshes and bone lists, whatever an earlier bake left on the renderers.
            var sources = new List<Source>();
            foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!renderer.name.StartsWith(spec.rendererPrefix, StringComparison.Ordinal)) continue;
                var imported = PrefabUtility.GetCorrespondingObjectFromOriginalSource(renderer);
                if (imported == null || imported == renderer || imported.sharedMesh == null)
                    throw new InvalidOperationException(renderer.name + " is not linked to its imported model; rebuild the prefab first.");
                var mesh = imported.sharedMesh;
                int boneCount = imported.bones.Length;
                if (renderer.bones.Length < boneCount) throw new InvalidOperationException(renderer.name + " lost bones.");
                var bones = renderer.bones.Take(boneCount).ToArray();
                int anchorIndex = Array.IndexOf(bones, anchor);
                if (anchorIndex < 0) throw new InvalidOperationException(renderer.name + " is not skinned to " + spec.anchorBone);
                Matrix4x4 toAnchor = mesh.bindposes[anchorIndex];
                sources.Add(new Source
                {
                    renderer = renderer, mesh = mesh, bones = bones, bounds = imported.localBounds,
                    onAnchor = mesh.vertices.Select(v => toAnchor.MultiplyPoint3x4(v)).ToArray(),
                });
            }
            if (sources.Count == 0) throw new InvalidOperationException("No renderer named " + spec.rendererPrefix + "*");
            // A bone that points down the cloth (a shin, from the knee to the ankle): the grid frame is the anchor's turned half over about
            // its forward axis, so the grid's up is the bone's root and the cloth hangs from there. Everything below is in the grid frame.
            Quaternion gridTurn = spec.anchorPointsDown ? Quaternion.AngleAxis(180f, Vector3.forward) : Quaternion.identity;
            if (spec.anchorPointsDown)
                foreach (var source in sources)
                    for (int i = 0; i < source.onAnchor.Length; i++) source.onAnchor[i] = Quaternion.Inverse(gridTurn) * source.onAnchor[i];
            var everything = sources.SelectMany(s => s.onAnchor).ToArray();

            // Grid: rows down from just below the top of the cloth, columns around the cloth's own middle at each height. Cloth
            // may lean (this tabard hangs forward over bent knees), so the middle of its outline moves with the height; a fixed axis
            // would pass close to the lower panels and scatter their vertices over every column.
            float top = everything.Max(p => p.y), bottom = everything.Min(p => p.y);
            float y0 = top - spec.pinDepth;
            int rows = Mathf.Max(2, Mathf.CeilToInt((y0 - bottom) / spec.rowSpacing - 1e-3f) + 1);
            int columns = spec.columns;
            float step = 360f / columns;
            var waist = everything.Where(p => p.y > y0 - spec.rowSpacing).ToArray();
            var middles = new Vector2[rows];
            for (int row = 0; row < rows; row++)
            {
                float height = y0 - row * spec.rowSpacing;
                var band = everything.Where(p => Mathf.Abs(p.y - height) <= spec.rowSpacing * .5f).ToArray();
                middles[row] = spec.ringAroundAnchor || band.Length == 0 ? (row > 0 && !spec.ringAroundAnchor ? middles[row - 1] : Vector2.zero)
                    : new Vector2((band.Min(p => p.x) + band.Max(p => p.x)) * .5f, (band.Min(p => p.z) + band.Max(p => p.z)) * .5f);
            }
            Vector2 MiddleAt(float height)
            {
                float g = Mathf.Clamp((y0 - height) / spec.rowSpacing, 0f, rows - 1);
                int r = Mathf.Min(Mathf.FloorToInt(g), rows - 2);
                return Vector2.Lerp(middles[r], middles[r + 1], g - r);
            }

            void Place(Vector3 q, out int c0, out int c1, out float tc, out int r0, out float tr)
            {
                Vector2 middle = MiddleAt(q.y);
                float angle = Mathf.Atan2(q.x - middle.x, q.z - middle.y) * Mathf.Rad2Deg;
                float f = (angle + 180f) / step;
                int floor = Mathf.FloorToInt(f);
                tc = f - floor;
                c0 = ((floor % columns) + columns) % columns; c1 = (c0 + 1) % columns;
                float g = Mathf.Max(0f, (y0 - q.y) / spec.rowSpacing);
                r0 = Mathf.Min(Mathf.FloorToInt(g), rows - 2);
                tr = Mathf.Clamp01(g - r0);
            }

            // A point's place in the drape is the weighted middle of the cloth around it, so it lies on the cloth as modelled.
            int count = columns * rows;
            var used = new bool[count];
            var placeSum = new Vector3[count]; var placeWeight = new float[count];
            foreach (var source in sources)
                for (int i = 0; i < source.onAnchor.Length; i++)
                {
                    Vector3 q = source.onAnchor[i];
                    Place(q, out int c0, out int c1, out float tc, out int r0, out float tr);
                    void Add(int c, int r, float w)
                    {
                        if (w <= 1e-4f) return;
                        int index = r * columns + c;
                        placeSum[index] += q * w; placeWeight[index] += w;
                        if (q.y <= y0 && r > 0) used[index] = true;
                    }
                    Add(c0, r0, (1 - tc) * (1 - tr)); Add(c1, r0, tc * (1 - tr)); Add(c0, r0 + 1, (1 - tc) * tr); Add(c1, r0 + 1, tc * tr);
                }
            // Every point needs the one above it up to the pinned row.
            for (int index = count - 1; index >= columns; index--) if (used[index]) used[index - columns] = true;

            var rest = new Vector3[count];
            for (int index = 0; index < count; index++)
            {
                if (!used[index]) continue;
                int row = index / columns, column = index % columns;
                if (placeWeight[index] > 1e-4f) { rest[index] = placeSum[index] / placeWeight[index]; continue; }
                // No cloth right here (a point kept only for the one below it): hang it under the nearest point above.
                int r = row - 1;
                while (r >= 0 && placeWeight[r * columns + column] <= 1e-4f) r--;
                Vector3 above;
                if (r >= 0) above = placeSum[r * columns + column] / placeWeight[r * columns + column];
                else
                {
                    float angle = (column * step - 180f) * Mathf.Deg2Rad;
                    float radius = waist.Average(p => new Vector2(p.x - middles[0].x, p.z - middles[0].y).magnitude);
                    above = new Vector3(middles[0].x + Mathf.Sin(angle) * radius, y0, middles[0].y + Mathf.Cos(angle) * radius);
                    r = 0;
                }
                rest[index] = above + Vector3.down * ((row - r) * spec.rowSpacing);
            }

            var oldGrid = anchor.Find(spec.gridName);
            if (oldGrid != null) UnityEngine.Object.DestroyImmediate(oldGrid.gameObject);
            var grid = new GameObject(spec.gridName).transform;
            grid.gameObject.layer = anchor.gameObject.layer;
            grid.SetParent(anchor, false);
            grid.localRotation = gridTurn;
            var points = new Transform[count];
            var gridRest = new Vector3[count];
            var activeOrder = new List<int>();
            for (int index = 0; index < count; index++)
            {
                if (!used[index]) continue;
                var point = new GameObject($"ClothPoint_c{index % columns:00}_r{index / columns}").transform;
                point.gameObject.layer = grid.gameObject.layer;
                // Points hang straight under the grid, so their local place is the grid-frame position.
                point.SetParent(grid, false);
                point.localPosition = rest[index];
                points[index] = point;
                activeOrder.Add(index);
            }
            // The grid object sits at the anchor's origin (turned over for a downward bone), so the points' rest is in the grid frame.
            for (int index = 0; index < count; index++) if (used[index]) gridRest[index] = points[index].localPosition;

            var report = new Report { columns = columns, rows = rows, points = activeOrder.Count, renderers = sources.Count, top = top, bottom = bottom };
            foreach (var source in sources) Reskin(source, spec, anchor, grid, points, gridRest, activeOrder, columns, y0, Place, report);

            var capsules = MeasureCapsules(root, spec, sources, anchor, grid, gridRest, activeOrder, columns, report);
            float[] follow = new float[rows];
            for (int row = 0; row < rows; row++) follow[row] = spec.followRate != null && spec.followRate.Length > 0 ? spec.followRate[Mathf.Min(row, spec.followRate.Length - 1)] : 0f;
            var cloth = root.AddComponent<MobClothSimulation>();
            cloth.Configure(grid, points, gridRest, columns, rows, true, follow, capsules,
                sources.Select(s => (Renderer)s.renderer).ToArray(), spec.clearance, spec.gravityScale);
            return report;
        }

        private delegate void Placer(Vector3 q, out int c0, out int c1, out float tc, out int r0, out float tr);

        /// <summary>
        /// Skins one cloth mesh to the grid. Below the pinned row a vertex follows the four points around it; between the pinned
        /// row and the next one the pinned share keeps the imported weights, so the cloth meets the belt exactly as modelled.
        /// </summary>
        private static void Reskin(Source source, Spec spec, Transform anchor, Transform grid, Transform[] points, Vector3[] gridRest,
            List<int> activeOrder, int columns, float y0, Placer place, Report report)
        {
            var mesh = source.mesh;
            int baseBones = source.bones.Length;
            var slot = new Dictionary<int, int>();
            for (int k = 0; k < activeOrder.Count; k++) slot[activeOrder[k]] = baseBones + k;
            int anchorIndex = Array.IndexOf(source.bones, anchor);
            // Grid points are children of the grid (identity under the anchor): a point's bind pose is the anchor's, moved to the point.
            Matrix4x4 anchorBind = mesh.bindposes[anchorIndex];
            Matrix4x4 gridFromAnchor = Matrix4x4.TRS(grid.localPosition, grid.localRotation, grid.localScale).inverse;
            var bindposes = mesh.bindposes.ToList();
            foreach (int index in activeOrder) bindposes.Add(Matrix4x4.Translate(-gridRest[index]) * gridFromAnchor * anchorBind);

            var weights = mesh.boneWeights;
            var q = source.onAnchor;
            for (int i = 0; i < q.Length; i++)
            {
                if (q[i].y > y0) continue;
                report.gridVertices++;
                place(q[i], out int c0, out int c1, out float tc, out int r0, out float tr);
                var influences = new List<(int bone, float weight)>(4);
                void Grid(int c, int r, float w) { if (w > 1e-4f) influences.Add((slot[r * columns + c], w)); }
                if (r0 == 0)
                {
                    // Pinned share: the imported weights (the strongest two) instead of the pinned points, which ride on the anchor.
                    float pinned = 1f - tr;
                    var original = Influences(weights[i]).OrderByDescending(x => x.weight).Take(2).ToList();
                    float sum = original.Sum(x => x.weight);
                    foreach (var (bone, weight) in original) if (sum > 0f) influences.Add((bone, pinned * weight / sum));
                }
                else
                {
                    Grid(c0, r0, (1 - tc) * (1 - tr)); Grid(c1, r0, tc * (1 - tr));
                }
                Grid(c0, r0 + 1, (1 - tc) * tr); Grid(c1, r0 + 1, tc * tr);
                weights[i] = Pack(influences);
            }

            var copy = UnityEngine.Object.Instantiate(mesh);
            copy.name = mesh.name + "_Cloth";
            copy.bindposes = bindposes.ToArray();
            copy.boneWeights = weights;
            string path = spec.folder + "/" + Sanitize(source.renderer.name) + "_Cloth.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { EditorUtility.CopySerialized(copy, existing); UnityEngine.Object.DestroyImmediate(copy); copy = existing; }
            else AssetDatabase.CreateAsset(copy, path);

            var renderer = source.renderer;
            renderer.sharedMesh = copy;
            renderer.bones = source.bones.Concat(activeOrder.Select(index => points[index])).ToArray();
            var bounds = source.bounds;
            bounds.Expand(.6f); // a panel may swing about 30 cm out of its modelled place in any direction
            renderer.localBounds = bounds;
            report.vertices += q.Length;
        }

        private static IEnumerable<(int bone, float weight)> Influences(BoneWeight w)
        {
            if (w.weight0 > 0f) yield return (w.boneIndex0, w.weight0);
            if (w.weight1 > 0f) yield return (w.boneIndex1, w.weight1);
            if (w.weight2 > 0f) yield return (w.boneIndex2, w.weight2);
            if (w.weight3 > 0f) yield return (w.boneIndex3, w.weight3);
        }

        private static BoneWeight Pack(List<(int bone, float weight)> influences)
        {
            var merged = influences.GroupBy(x => x.bone).Select(g => (bone: g.Key, weight: g.Sum(x => x.weight)))
                .OrderByDescending(x => x.weight).Take(4).ToList();
            float sum = merged.Sum(x => x.weight);
            var packed = new BoneWeight();
            for (int k = 0; k < merged.Count; k++)
            {
                float weight = sum > 0f ? merged[k].weight / sum : 0f;
                switch (k)
                {
                    case 0: packed.boneIndex0 = merged[k].bone; packed.weight0 = weight; break;
                    case 1: packed.boneIndex1 = merged[k].bone; packed.weight1 = weight; break;
                    case 2: packed.boneIndex2 = merged[k].bone; packed.weight2 = weight; break;
                    case 3: packed.boneIndex3 = merged[k].bone; packed.weight3 = weight; break;
                }
            }
            return packed;
        }

        /// <summary>
        /// Leg capsules sized from the body and armour skinned mainly to each bone (a high percentile of their distance from the
        /// bone line, in the prefab's saved pose), but never so thick that a cloth point would start inside one.
        /// </summary>
        private static MobClothSimulation.Capsule[] MeasureCapsules(GameObject root, Spec spec, List<Source> sources, Transform anchor,
            Transform grid, Vector3[] gridRest, List<int> activeOrder, int columns, Report report)
        {
            var named = new Dictionary<string, Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (!named.ContainsKey(t.name)) named.Add(t.name, t);
            // Only the body measures a capsule: every cloth (this one, and any other cloth of the monster, baked or not) is left out,
            // or a loose panel weighted to a thigh would make that thigh's capsule as wide as the panel hangs.
            var cloth = new HashSet<SkinnedMeshRenderer>(sources.Select(s => s.renderer));
            foreach (var other in root.GetComponentsInChildren<MobClothSimulation>(true))
                if (other.Renderers != null) foreach (var r in other.Renderers) if (r is SkinnedMeshRenderer s) cloth.Add(s);
            var bodies = root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(r => !cloth.Contains(r) && !r.name.StartsWith("Cloth_", StringComparison.Ordinal) && r.sharedMesh != null).ToArray();
            var baked = new Mesh();
            var distances = new Dictionary<Transform, List<float>>();
            var segments = new List<(Transform a, Transform b)>();
            foreach (var (a, b) in spec.capsules ?? Array.Empty<(string, string)>())
            {
                if (!named.TryGetValue(a, out var boneA) || !named.TryGetValue(b, out var boneB)) continue;
                segments.Add((boneA, boneB));
                distances[boneA] = new List<float>();
            }
            foreach (var body in bodies)
            {
                body.BakeMesh(baked, true);
                var vertices = baked.vertices;
                var weights = body.sharedMesh.boneWeights;
                if (weights.Length != vertices.Length) continue;
                var bones = body.bones;
                for (int i = 0; i < vertices.Length; i++)
                {
                    int dominant = weights[i].boneIndex0;
                    if (dominant < 0 || dominant >= bones.Length || bones[dominant] == null || !distances.TryGetValue(bones[dominant], out var list)) continue;
                    var segment = segments.First(s => s.a == bones[dominant]);
                    list.Add(DistanceToSegment(body.transform.TransformPoint(vertices[i]), segment.a.position, segment.b.position));
                }
            }
            UnityEngine.Object.DestroyImmediate(baked);

            var capsules = new List<MobClothSimulation.Capsule>();
            foreach (var (boneA, boneB) in segments)
            {
                var list = distances[boneA];
                list.Sort();
                float radius = list.Count > 20 ? list[Mathf.Clamp(Mathf.RoundToInt(list.Count * spec.capsulePercentile), 0, list.Count - 1)] : spec.defaultCapsule;
                int specIndex = Array.FindIndex(spec.capsules, c => c.a == boneA.name && c.b == boneB.name);
                if (spec.capsuleRadius != null && specIndex >= 0 && specIndex < spec.capsuleRadius.Length && spec.capsuleRadius[specIndex] > 0f)
                    radius = spec.capsuleRadius[specIndex];
                foreach (int index in activeOrder)
                {
                    if (index < columns) continue;
                    float room = DistanceToSegment(grid.TransformPoint(gridRest[index]), boneA.position, boneB.position) - spec.clearance - .005f;
                    radius = Mathf.Min(radius, room);
                }
                radius = Mathf.Max(spec.minimumCapsule, radius);
                capsules.Add(new MobClothSimulation.Capsule { boneA = boneA, boneB = boneB, radius = radius });
                report.capsules.Add((boneA.name + "-" + boneB.name, radius));
            }
            return capsules.ToArray();
        }

        public static float DistanceToSegment(Vector3 point, Vector3 a, Vector3 b)
        {
            Vector3 axis = b - a;
            float t = axis.sqrMagnitude > 1e-10f ? Mathf.Clamp01(Vector3.Dot(point - a, axis) / axis.sqrMagnitude) : 0f;
            return Vector3.Distance(point, a + axis * t);
        }

        private static string Sanitize(string name) => new string(name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray()).Replace("__", "_").Trim('_');
    }
}
#endif
