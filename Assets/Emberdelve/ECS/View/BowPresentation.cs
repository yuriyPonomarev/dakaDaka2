using UnityEngine;
using Emberdelve.Data;
namespace Emberdelve.Player
{
    // Presentation only: the authority still owns launch origin, charge and collisions.
#if UNITY_EDITOR
    // Edit-mode previews also own procedural meshes. Run their teardown when
    // the preview object is destroyed without entering Play Mode.
    [ExecuteAlways]
#endif
    public sealed class BowPresentation : MonoBehaviour
    {
        const int Rings = BowSolidGeometry.Rings, Sides = BowSolidGeometry.Sides;
        Mesh _mesh, _riserMesh;
        // The procedural handle is identical for every bow. The deforming
        // limbs, all materials and the string still belong to each instance.
        static Mesh sharedRiser;
        static int riserUsers;
        bool _limbsReady;
        readonly Vector3[] _ring = new Vector3[Rings * Sides * 2];
        // Every triangle of the limbs has its own three corners, so each facet keeps its own shade (BowRiserGeometry.WoodFacet):
        // the ring vertex each corner stands on, and the corners' positions.
        int[] _cornerRing;
        Vector3[] _vertices;
        Transform _upperString, _lowerString, _arrow;
        public float Draw { get; private set; }
        // How far a full draw moves the nock in bow space: sideways and straight back. The defaults are the shape the avatars and
        // the skeleton archer's baked clip were made for; the first-person bow draws deeper and straight back (review 25 Nov 2026:
        // the default read as the string being pushed 15 cm to the side).
        public const float FirstPersonDrawSide = 0f, FirstPersonDrawDepth = .30f;
        float _drawSide = .15f, _drawDepth = .22f;
        public Vector3 Nock => new Vector3(.024f + _drawSide * Draw, .015f, -.16f - _drawDepth * Draw);
        /// <summary>
        /// Fractions of the draw by which the string hand has taken an arrow from the quiver and has set it on the string; the
        /// string is pulled over the rest. Timing after the reference recurve's 1.5 s draw section: its ammunition count drops
        /// at 0.11 s (the arrow is taken) and its second sound cue is at 0.38 s. The motion itself is ours.
        /// </summary>
        public const float ArrowTakenAt = .07f, ArrowNockedAt = .25f;
        /// <summary>How far the string is pulled at a draw progress (the first part of the draw is the nocking).</summary>
        public static float StringDraw(float progress) => Mathf.InverseLerp(ArrowNockedAt, 1f, Mathf.Clamp01(progress));
        Transform _bundle, _volley;
        // The extra shafts follow the same quiver hand, nock and string as the centre arrow.
        const float NockSpacing = .015f, FanAngle = 3f;
        public void ShowVolley(bool visible)
        {
            if (_volley && _volley.gameObject.activeSelf != visible) _volley.gameObject.SetActive(visible);
        }
        public Vector3 WingTipOffset => _volley && _volley.gameObject.activeInHierarchy
            ? _arrow.rotation * new Vector3(Mathf.Sin(FanAngle * Mathf.Deg2Rad) * Emberdelve.Combat.AmmunitionGeometry.NockedArrowLength,
                NockSpacing, 0f) : Vector3.zero;
        /// <summary>Rotation (world) of an arrow lying on the string as drawn now.</summary>
        public Quaternion ArrowOnStringRotation => transform.rotation * Quaternion.LookRotation(new Vector3(.024f, .015f, .14f) - Nock, Vector3.up);
        /// <summary>The arrow in the string hand on its way to the string: its nock end and its direction (world).</summary>
        public void PlaceArrow(Vector3 nockEnd, Quaternion rotation) { _arrow.SetPositionAndRotation(nockEnd, rotation); _arrow.gameObject.SetActive(true); }
        public void ShowArrow(bool visible) { if (_arrow.gameObject.activeSelf != visible) _arrow.gameObject.SetActive(visible); }
        /// <summary>A handful of arrows carried in the string hand (a reload): nock ends and direction (world).</summary>
        public void PlaceBundle(Vector3 nockEnds, Quaternion rotation, bool visible)
        {
            if (_bundle == null) return;
            if (visible) _bundle.SetPositionAndRotation(nockEnds, rotation);
            if (_bundle.gameObject.activeSelf != visible) _bundle.gameObject.SetActive(visible);
        }
        public void SetDrawShape(float side, float depth) { _drawSide = side; _drawDepth = depth; SetDraw(Draw); }
        public static BowPresentation Build(Transform parent, IWeaponPose weapon)
        {
            var root = new GameObject("CarvedRecurveBow");
            root.transform.SetParent(parent, false);
            var bow = root.AddComponent<BowPresentation>();
            bow._mesh = new Mesh { name = "RecurveLimbs" };
            var triangles = new int[2 * (Rings - 1) * Sides * 6];
            int k = 0;
            for (int side = 0; side < 2; side++)
                for (int r = 0; r < Rings - 1; r++)
                    for (int j = 0; j < Sides; j++)
                    {
                        int a = side * Rings * Sides + r * Sides + j;
                        int b = side * Rings * Sides + r * Sides + (j + 1) % Sides;
                        triangles[k++] = a; triangles[k++] = b; triangles[k++] = a + Sides;
                        triangles[k++] = b; triangles[k++] = b + Sides; triangles[k++] = a + Sides;
                    }
            for (int i = 0; i < triangles.Length / 2; i += 3)
            { int swap = triangles[i]; triangles[i] = triangles[i + 1]; triangles[i + 1] = swap; }
            // The limbs' wood: walnut facets on the shared low-poly material, grain and speckle keyed to the unbent limb (UV1).
            // The texture UV and UV3 rest stay for the weapon's own material, used only when the low-poly one is missing.
            int corners = triangles.Length;
            bow._cornerRing = triangles;
            bow._vertices = new Vector3[corners];
            var uv = new Vector2[corners];
            var rest = new Vector3[corners];
            var colors = new Color[corners];
            var order = new int[corners];
            var shades = new System.Random(17);
            for (int c = 0; c < corners; c++)
            {
                int i = triangles[c];
                uv[c] = new Vector2((i % Sides) / (float)Sides, (i / Sides % Rings) / (float)(Rings - 1));
                rest[c] = BowSolidGeometry.RingVertex(i / (Rings * Sides), i / Sides % Rings, i % Sides, 0f);
                if (c % 3 == 0) colors[c] = colors[c + 1] = colors[c + 2] = BowRiserGeometry.WoodFacet(shades, BowRiserGeometry.Walnut);
                order[c] = c;
            }
            bow._mesh.vertices = bow._vertices; bow._mesh.uv = uv; bow._mesh.colors = colors; bow._mesh.triangles = order;
            bow._mesh.SetUVs(1, rest);
            SpeckleSurface.SetRest(bow._mesh, rest);
            Material wood = Emberdelve.Combat.AmmunitionGeometry.Material != null ? Emberdelve.Combat.AmmunitionGeometry.Material : weapon.shaftMaterial;
            root.AddComponent<MeshFilter>().sharedMesh = bow._mesh;
            root.AddComponent<MeshRenderer>().sharedMaterial = wood;
            // Geometry only. Each renderer still applies its own cord colour and materials.
            var riser = new GameObject("Riser");
            riser.transform.SetParent(root.transform, false);
            if (!sharedRiser)
            {
                sharedRiser = BowRiserGeometry.Build();
                riserUsers = 0;
            }
            bow._riserMesh = sharedRiser;
            ++riserUsers;
            riser.AddComponent<MeshFilter>().sharedMesh = bow._riserMesh;
            var riserRenderer = riser.AddComponent<MeshRenderer>();
            riserRenderer.sharedMaterials = new[] { wood, weapon.gripMaterial, weapon.edgeMaterial, weapon.gripMaterial };
            // The cord whippings share the grip's leather material in a lighter linen colour.
            var cord = new MaterialPropertyBlock();
            cord.SetColor("_BaseColor", BowRiserGeometry.CordColor);
            riserRenderer.SetPropertyBlock(cord, BowRiserGeometry.CordSubmesh);
            bow._upperString = Part(root.transform, "UpperString", Vector3.zero, Vector3.one, weapon.gripMaterial);
            bow._lowerString = Part(root.transform, "LowerString", Vector3.zero, Vector3.one, weapon.gripMaterial);
            // The arrow on the string (nock at the transform) and the handful of a reload: the low-poly arrow (AmmunitionGeometry).
            bow._arrow = new GameObject("NockedArrow").transform; bow._arrow.SetParent(root.transform, false);
            Emberdelve.Combat.AmmunitionGeometry.CreateModel(bow._arrow, Emberdelve.Combat.AmmunitionKind.Arrow,
                Emberdelve.Combat.AmmunitionGeometry.NockedArrowLength, weapon.shaftMaterial);
            bow._volley = new GameObject("Volley").transform;
            bow._volley.SetParent(bow._arrow, false);
            for (int side = -1; side <= 1; side += 2)
            {
                var wing = new GameObject(side < 0 ? "LeftArrow" : "RightArrow").transform;
                wing.SetParent(bow._volley, false);
                wing.localPosition = Vector3.up * (NockSpacing * side);
                wing.localRotation = Quaternion.Euler(0, FanAngle * side, 0);
                Emberdelve.Combat.AmmunitionGeometry.CreateModel(wing, Emberdelve.Combat.AmmunitionKind.Arrow,
                    Emberdelve.Combat.AmmunitionGeometry.NockedArrowLength, weapon.shaftMaterial);
            }
            bow._bundle = new GameObject("ReloadArrows").transform; bow._bundle.SetParent(root.transform, false);
            for (int i = 0; i < 4; i++)
            {
                var one = new GameObject("Arrow" + i).transform; one.SetParent(bow._bundle, false);
                one.localPosition = new Vector3((i - 1.5f) * .013f, (i % 2) * .009f, 0f);
                one.localRotation = Quaternion.Euler((i - 1.5f) * 1.5f, (i - 1.5f) * 2.5f, 0f) * Quaternion.AngleAxis(i * 47f, Vector3.forward);
                Emberdelve.Combat.AmmunitionGeometry.CreateModel(one, Emberdelve.Combat.AmmunitionKind.Arrow,
                    Emberdelve.Combat.AmmunitionGeometry.NockedArrowLength, weapon.shaftMaterial);
            }
            foreach (var t in root.GetComponentsInChildren<Transform>()) t.gameObject.layer = parent.gameObject.layer;
            bow.ShowVolley(false);
            bow._bundle.gameObject.SetActive(false);
            bow.SetDraw(0); return bow;
        }
        static Transform Part(Transform root, string name, Vector3 position, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name;
            go.transform.SetParent(root, false); go.transform.localPosition = position; go.transform.localScale = size;
            var c = go.GetComponent<Collider>(); c.enabled = false;
            if (Application.isPlaying) Destroy(c); else DestroyImmediate(c);
            go.GetComponent<Renderer>().sharedMaterial = material; return go.transform;
        }
        Vector3 Curve(float t, int sign) => BowSolidGeometry.Curve(t, sign, Draw);
        public void SetDraw(float value)
        {
            float next = Mathf.Clamp01(value);
            // Limb vertices depend only on draw. The string shape and arrow can be
            // changed independently (including a hand-placed arrow), so restore both below.
            if (!_limbsReady || Draw != next)
            {
                Draw = next;
                for (int side = 0; side < 2; side++)
                    for (int r = 0; r < Rings; r++)
                    {
                        for (int j = 0; j < Sides; j++)
                            _ring[side * Rings * Sides + r * Sides + j] = BowSolidGeometry.RingVertex(side, r, j, Draw);
                    }
                for (int c = 0; c < _vertices.Length; c++) _vertices[c] = _ring[_cornerRing[c]];
                _mesh.vertices = _vertices; _mesh.RecalculateNormals(); _mesh.RecalculateBounds();
                _limbsReady = true;
            }
            Segment(_upperString, Curve(1, 1), Nock); Segment(_lowerString, Curve(1, -1), Nock);
            _arrow.localPosition = Nock;
            _arrow.localRotation = Quaternion.LookRotation(new Vector3(.024f, .015f, .14f) - Nock, Vector3.up);
            _arrow.gameObject.SetActive(Draw > .01f);
        }
        static void Segment(Transform part, Vector3 a, Vector3 b)
        {
            part.localPosition = (a + b) * .5f;
            part.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
            part.localScale = new Vector3(.003f, Vector3.Distance(a, b), .003f);
        }
        void OnDestroy()
        {
            Release(_mesh);
            if (!_riserMesh || _riserMesh != sharedRiser || --riserUsers != 0) return;
            // Destroy is deferred during play. A replacement created in the
            // same frame must never acquire a mesh scheduled for destruction.
            sharedRiser = null;
            Release(_riserMesh);
        }
        static void Release(Mesh mesh) { if (mesh != null) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); } }
    }
}
