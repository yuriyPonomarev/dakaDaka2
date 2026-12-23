using Emberdelve.Core;
using Emberdelve.Interaction;
using UnityEditor;
using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    /// <summary>
    /// Doorway fillers for the random mini-map, placed by MiniMapAssembler on the boundary point of a socket (entry
    /// plane), +Z pointing into the module that owns the piece. The doorway is the shell's round-arched opening: 2 m
    /// wide, springing at 1.7 m, crown 2.7 m, through a 0.5 m wall on each side of the boundary.
    /// - Wall half: the arch bricked up flush behind the inner face (z 0..0.5), with a collider.
    /// - Rubble half: the opening stopped with fallen masonry and a heap spilling into the room, with colliders.
    /// - Door: a plank door on an iron-strapped leaf hung in the middle of the 1 m doorway (z -0.5..0.5), an oak
    ///   lintel and boarded tympanum above it; the raid's DungeonDoorInteractable swings the leaf (Hinge) and toggles
    ///   its collider (Hinge/LeafCollider); an InteractionVolume on the interact layer makes it a target.
    /// </summary>
    public static partial class CryptDemoBuilder
    {
        public const string PlugWallPath = Root + "/MiniMapModules/Plug_Wall.prefab";
        public const string PlugRubblePath = Root + "/MiniMapModules/Plug_Rubble.prefab";
        public const string PlugDoorPath = Root + "/MiniMapModules/Plug_Door.prefab";

        private static GameObject PlugObject(string name, Geo g, Transform parent = null)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            Mesh mesh = g.ToMesh(name);
            PersistGenerated(mesh);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = stoneMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (miniRaidLook) RaidRenderer(mr);
            return go;
        }

        private static void PlugCollider(GameObject go, Vector3 min, Vector3 max, int layer)
        {
            var box = new GameObject("Collider");
            box.transform.SetParent(go.transform, false);
            box.transform.localPosition = (min + max) * 0.5f;
            box.layer = layer;
            box.AddComponent<BoxCollider>().size = max - min;
        }

        private static void BuildPlugPrefabs()
        {
            int level = LayerMask.NameToLayer(GameConfig.LevelLayerName), interact = LayerMask.NameToLayer(GameConfig.InteractLayerName);
            Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;

            // ---- bricked-up doorway: ashlar 3 cm behind the inner wall face, hidden at its edges by the reveal
            var g = new Geo();
            Skin(g, V3(-1.15f, 0f, 0.47f), X, Y, Z, 2.3f, 2.85f, 0.55f, 0.36f, Ashlar);
            var wall = PlugObject("Plug_Wall", g);
            PlugCollider(wall, V3(-1f, 0f, 0f), V3(1f, 2.7f, 0.5f), level);
            PrefabUtility.SaveAsPrefabAsset(wall, MiniPlugPath("Plug_Wall"));
            Object.DestroyImmediate(wall);

            // ---- rubble-stopped doorway: fallen blocks in the opening and a heap in the room
            g = new Geo();
            for (float y = 0.12f; y < DoorSpring + DoorHalf - 0.1f; y += R(0.3f, 0.45f))
                for (float s = -DoorHalf + 0.18f; s < DoorHalf; s += R(0.35f, 0.55f))
                {
                    float lim = y > DoorSpring ? Mathf.Sqrt(Mathf.Max(0f, DoorHalf * DoorHalf - (y - DoorSpring) * (y - DoorSpring))) - 0.15f : DoorHalf - 0.15f;
                    if (Mathf.Abs(s) > lim) continue;
                    Block(g, V3(s, y, R(0.1f, 0.4f)), new Vector3(R(0.3f, 0.5f), R(0.22f, 0.36f), R(0.3f, 0.42f)), Tumble(20f), Shade(Pick(Ashlar), R(0.75f, 0.95f)));
                }
            Rubble(g, V3(0f, 0f, 1.4f), 1.7f, 1.5f, 30, Ashlar);
            // The compacted rubble core stays inside this half of the reveal. Its edges are buried in the arch.
            // Separate faces stay back-to-back across an internal closed socket and also seal a lone boundary half.
            void CoreBand(float y0, float half0, float y1, float half1)
            {
                void Face(float z, Vector3 facing)
                {
                    g.Quad(V3(-half0, y0, z), V3(half0, y0, z), V3(half1, y1, z), V3(-half1, y1, z),
                        facing, C(62, 60, 55));
                }
                Face(0.10f, Z);
                Face(0.03f, -Z);
            }
            CoreBand(-0.04f, 1.04f, 2.01f, 1.04f);
            CoreBand(2.01f, 1.04f, 2.36f, 0.86f);
            CoreBand(2.36f, 0.86f, 2.63f, 0.53f);
            CoreBand(2.63f, 0.53f, 2.75f, 0.20f);
            if (miniRaidLook) RubbleShoulders(g);
            var rubble = PlugObject("Plug_Rubble", g);
            PlugCollider(rubble, V3(-1f, 0f, 0f), V3(1f, 2.7f, 0.5f), level);
            PlugCollider(rubble, V3(-1.4f, 0f, 0.5f), V3(1.4f, 0.9f, 2.1f), level);
            PrefabUtility.SaveAsPrefabAsset(rubble, MiniPlugPath("Plug_Rubble"));
            Object.DestroyImmediate(rubble);

            // ---- door: lintel and boarded tympanum (static), plank leaf on a hinge at its west edge
            const float leafW = 1.86f, leafH = 2.38f, hingeX = -0.93f;
            g = new Geo();
            if (miniRaidLook) GateFrame(g);
            else
            {
                Box(g, V3(-1.02f, 2.38f, -0.09f), V3(1.02f, 2.56f, 0.09f), Pick(new[] { Oak }), 0.02f);              // lintel
                for (float x = -0.9f; x < 0.9f; x += 0.3f)                                                            // tympanum boards
                {
                    float top = DoorSpring + Mathf.Sqrt(Mathf.Max(0f, DoorHalf * DoorHalf - (x + 0.15f) * (x + 0.15f))) - 0.04f;
                    if (top > 2.58f) Box(g, V3(x, 2.56f, -0.03f), V3(x + 0.28f, top, 0.03f), Shade(Oak, R(0.8f, 0.95f)), 0f);
                }
                foreach (float sx in new[] { -1f, 1f })                                                               // jamb posts
                    Box(g, V3(sx * 1.0f - 0.07f, 0f, -0.09f), V3(sx * 1.0f + 0.07f, 2.38f, 0.09f), Shade(Oak, 0.9f), 0.015f);
            }
            var door = PlugObject("Plug_Door", g);
            var hinge = new GameObject("Hinge");
            hinge.transform.SetParent(door.transform, false);
            hinge.transform.localPosition = V3(hingeX, 0f, 0f);
            var lg = new Geo();
            if (miniRaidLook) GateLeafMesh(lg);
            else
            {
                for (int i = 0; i < 5; i++)                                                                           // planks
                {
                    float x0 = i * leafW / 5f + 0.008f, x1 = (i + 1) * leafW / 5f - 0.008f;
                    Box(lg, V3(x0, 0.03f, -0.035f), V3(x1, leafH - R(0f, 0.04f), 0.035f), Shade(Oak, R(0.82f, 1.02f)), 0.012f);
                }
                foreach (float y in new[] { 0.42f, 1.2f, 1.98f })                                                     // iron straps both faces
                    foreach (float z in new[] { -0.045f, 0.045f })
                        Box(lg, V3(0.04f, y - 0.045f, z - 0.01f), V3(leafW - 0.18f, y + 0.045f, z + 0.01f), Iron, 0f);
                foreach (float z in new[] { -0.07f, 0.07f })                                                          // ring pulls
                {
                    Vector3 c = V3(leafW - 0.28f, 1.08f, z);
                    Limb(lg, c + V3(-0.07f, 0f, 0f), c + V3(0f, -0.08f, 0f), 0.012f, 0.012f, Iron, 0f);
                    Limb(lg, c + V3(0f, -0.08f, 0f), c + V3(0.07f, 0f, 0f), 0.012f, 0.012f, Iron, 0f);
                }
            }
            var leaf = PlugObject("Leaf", lg, hinge.transform);
            var blocker = new GameObject("LeafCollider");
            blocker.transform.SetParent(hinge.transform, false);
            blocker.transform.localPosition = V3(leafW * 0.5f, leafH * 0.5f, 0f);
            blocker.layer = level;
            blocker.AddComponent<BoxCollider>().size = new Vector3(leafW, leafH, 0.16f);
            var volume = new GameObject("InteractionVolume");
            volume.transform.SetParent(door.transform, false);
            volume.transform.localPosition = V3(0f, 1.2f, 0f);
            volume.layer = interact;
            var trigger = volume.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(1.9f, 2.3f, 1.6f);
            var interactable = door.AddComponent<DungeonDoorInteractable>();
            interactable.Configure("mm_door", hinge.transform, blocker.GetComponent<Collider>(), 95f);
            interactable.ForbidEnemyOpening();
            PrefabUtility.SaveAsPrefabAsset(door, MiniPlugPath("Plug_Door"));
            Object.DestroyImmediate(door);
            _ = leaf;
        }
    }
}
