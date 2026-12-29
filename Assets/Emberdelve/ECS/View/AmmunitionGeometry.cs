using System.Collections.Generic;
using UnityEngine;
using Emberdelve.Data;

namespace Emberdelve.Combat
{
    public enum AmmunitionKind { Arrow, Bolt }

    /// <summary>
    /// Low-poly arrow and crossbow bolt, in the look of the low-poly class bodies and the arrows in the Archer's back quiver
    /// (Tools/Art/LowPolyPlayers/archer.py): vertex-colour albedo (sRGB) with alpha = surface kind / 10, flat facets, one material
    /// (Resources/Emberdelve/AmmunitionLowPoly, shader DakaDaka/Low Poly Character). Every mesh points along +Z with its nock (arrow)
    /// or butt (bolt) at z = 0 and its point at z = length; the shaft takes whatever length the head, fletching and nock leave.
    ///
    /// Proportions follow the reference's own ammunition meshes (decoded psk, see Tasks/AMMUNITION_MODELS_20261207.md): an arrow of
    /// about 0.70 m with a shaft of about 1 cm, a 4.7-11 cm head, 13 cm fletching standing 1.7-2.4 cm off the shaft, and a slotted nock;
    /// a crossbow bolt of 0.33 m with a 7 cm square bodkin and two vanes in one plane. The designs (leaf broadhead on a socket, three
    /// shield-cut vanes with a dyed cock feather, thread bindings and painted cresting; a square bodkin bolt with two parchment vanes)
    /// are our own. Presentation only: nothing here touches the authority's projectile.
    /// </summary>
    public static class AmmunitionGeometry
    {
        /// <summary>The arrow on the string and in the draw hand (BowPresentation); the hip quiver's arrows are cut shorter.</summary>
        public const float NockedArrowLength = .69f;
        /// <summary>The ground and inventory models (the items' world size).</summary>
        public const float ArrowLength = .70f, BoltLength = .42f;
        public const string MaterialResource = "Emberdelve/AmmunitionLowPoly";

        // Palette of the low-poly players (outfits.py / archer.py), linear.
        static readonly Vector3 Wood = new Vector3(.27f, .19f, .11f), Feather = new Vector3(.40f, .38f, .33f),
            Oxblood = new Vector3(.16f, .055f, .04f), Linen = new Vector3(.16f, .17f, .145f), Black = new Vector3(.045f, .037f, .03f),
            Steel = new Vector3(.29f, .31f, .33f), Leather = new Vector3(.24f, .17f, .105f), Cord = new Vector3(.275f, .245f, .195f);
        const float Metal = 2f, Cloth = 5f;   // surface kinds of the low-poly character shader

        static readonly Dictionary<int, Mesh> Cache = new Dictionary<int, Mesh>();
        static Material _material;
        static bool _materialLooked;

        /// <summary>A crossbow shoots bolts, anything else arrows.</summary>
        public static AmmunitionKind KindOf(IWeaponPose weapon) =>
            weapon != null && (weapon.rangedGuardShape == RangedGuardShape.Crossbow || (weapon.weaponId != null && weapon.weaponId.Contains("crossbow")))
                ? AmmunitionKind.Bolt : AmmunitionKind.Arrow;

        /// <summary>The shared vertex-colour material, or null when it is missing (callers then fall back to a weapon material).</summary>
        public static Material Material
        {
            get
            {
                if (!_materialLooked) { _material = Resources.Load<Material>(MaterialResource); _materialLooked = true; }
                return _material;
            }
        }

        /// <summary>The shared mesh for a kind and length (built once; do not modify it).</summary>
        public static Mesh Get(AmmunitionKind kind, float length)
        {
            int key = (int)kind * 100000 + Mathf.RoundToInt(Mathf.Clamp(length, .05f, 5f) * 1000f);
            if (Cache.TryGetValue(key, out Mesh mesh) && mesh != null) return mesh;
            mesh = Build(kind, length);
            mesh.hideFlags = HideFlags.DontSave;
            Cache[key] = mesh;
            return mesh;
        }

        /// <summary>A new mesh (the caller owns it, e.g. to save it as an asset).</summary>
        public static Mesh Build(AmmunitionKind kind, float length)
        {
            var b = new Builder(kind == AmmunitionKind.Arrow ? 7 : 11);
            if (kind == AmmunitionKind.Arrow) Arrow(b, length); else Bolt(b, length);
            return b.Make((kind == AmmunitionKind.Arrow ? "Arrow_" : "Bolt_") + length.ToString("0.000"));
        }

        /// <summary>
        /// A child named "Arrow" or "Bolt" under <paramref name="parent"/> drawing the shared mesh, nock or butt at the child's origin.
        /// <paramref name="fallback"/> is used only when the shared material is missing.
        /// </summary>
        public static GameObject CreateModel(Transform parent, AmmunitionKind kind, float length, Material fallback)
        {
            var model = new GameObject(kind == AmmunitionKind.Arrow ? "Arrow" : "Bolt");
            if (parent != null) { model.transform.SetParent(parent, false); model.layer = parent.gameObject.layer; }
            model.AddComponent<MeshFilter>().sharedMesh = Get(kind, length);
            var renderer = model.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Material != null ? Material : fallback;
            return model;
        }

        /// <summary>Triangles of a mesh (all submeshes).</summary>
        public static int TriangleCount(Mesh mesh)
        {
            int triangles = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) triangles += (int)mesh.GetIndexCount(i) / 3;
            return triangles;
        }

        // ------------------------------------------------------------------------------------------------------------ arrow
        static void Arrow(Builder b, float length)
        {
            float L = Mathf.Max(.40f, length);   // the cresting and the socket need this much
            const int Sides = 6;
            const float Phase = 0f;
            Vector3 horn = Feather * .55f;
            // Self nock of horn: two prongs round a 3.2 mm slot that stands upright (the string is upright on a held bow).
            foreach (float side in new[] { -1f, 1f })
                b.Box(new Vector3(side * .0033f, 0f, .0031f), new Vector3(.0017f, .0048f, .0031f), b.Paint(horn, Cloth), skipBack: false, skipFront: true);
            b.Cap(b.Ring(.0062f, .0051f, Sides, Phase), b.Paint(horn * .55f, Cloth), -1f);
            Color thread = b.Paint(Oxblood * 1.5f, Cloth, .05f);
            Color woodUnder = b.Paint(Wood * .9f, Cloth);
            b.Stations(Sides, Phase, new[]
            {
                (.0062f, .0051f, b.Paint(horn, Cloth)), (.0140f, .0056f, b.Paint(horn, Cloth)), (.0195f, .0044f, thread),
                (.0205f, .0050f, thread), (.0290f, .0050f, thread), (.0300f, .0043f, woodUnder),
                (.1500f, .0044f, thread), (.1510f, .0050f, thread), (.1570f, .0050f, thread), (.1580f, .0044f, b.Paint(Wood, Cloth)),
                (.1720f, .0044f, b.Paint(Oxblood * 1.6f, Cloth, .04f)), (.1860f, .0044f, b.Paint(Wood, Cloth)),
                (.1900f, .0044f, b.Paint(Black * 1.4f, Cloth, .04f)), (.1950f, .0044f, b.Paint(Wood, Cloth)),
                (L * .55f, .0046f, b.Paint(Wood * 1.04f, Cloth)), (L - .0760f, .0045f, b.Paint(Steel * .62f, Metal)),
            }, endRadius: .0058f, endZ: L - .0750f);
            // Socket of the head: a forged ferrule narrowing towards the blade.
            float s0 = L - .0750f, b0 = L - .0560f;
            b.Stations(Sides, Phase, new[] { (s0, .0058f, b.Paint(Steel * .62f, Metal)), (s0 + .0120f, .0055f, b.Paint(Steel * .7f, Metal)) },
                endRadius: .0045f, endZ: b0 + .0020f);
            b.Cap(b.Ring(b0 + .0020f, .0045f, Sides, Phase), b.Paint(Steel * .6f, Metal), +1f);
            // Leaf broadhead, lozenge section with a midrib, its flat upright like the nock slot.
            b.Lozenge(new[]
            {
                (b0 - .0030f, .0040f, .0030f), (b0 + .0060f, .0105f, .0025f), (b0 + .0200f, .0128f, .0020f),
                (b0 + .0360f, .0095f, .0015f), (L, 0f, 0f),
            }, () => b.Paint(Steel, Metal, .07f), wideAlongY: true);
            // Three shield-cut vanes. The dyed cock feather points away from the bow: BowPresentation lays the arrow on the bow's +X
            // side (the left of a right-handed archer's bow), so it points +X and the other two straddle the bow.
            float r = .0044f;
            for (int i = 0; i < 3; i++)
            {
                float angle = i * Mathf.PI * 2f / 3f;
                Vector3 outward = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                Color vane = i == 0 ? b.Paint(Oxblood * 1.6f, Cloth, .08f) : b.Paint(Feather, Cloth, .08f);
                b.Face(vane, Vector3.zero,
                    outward * r + Vector3.forward * .0300f, outward * (r + .0150f) + Vector3.forward * .0340f,
                    outward * (r + .0160f) + Vector3.forward * .0700f, outward * (r + .0095f) + Vector3.forward * .1180f,
                    outward * r + Vector3.forward * .1500f);
            }
        }

        // ------------------------------------------------------------------------------------------------------------- bolt
        static void Bolt(Builder b, float length)
        {
            float L = Mathf.Max(.30f, length);
            const int Sides = 6;
            const float Phase = Mathf.PI / 6f;
            Color dark = b.Paint(Wood * .82f, Cloth);
            b.Cap(b.Ring(0f, .0048f, Sides, Phase), b.Paint(Wood * .7f, Cloth), -1f);
            float s0 = L - .0680f;
            b.Stations(Sides, Phase, new[]
            {
                (0f, .0048f, dark), (.0040f, .0058f, dark), (.0920f, .0060f, b.Paint(Linen * 1.4f, Cloth, .05f)),
                (.0930f, .0065f, b.Paint(Linen * 1.4f, Cloth, .05f)), (.0990f, .0065f, b.Paint(Linen * 1.3f, Cloth, .05f)),
                (.1000f, .0061f, b.Paint(Wood, Cloth)), (.1100f, .0061f, b.Paint(Black * 1.3f, Cloth, .04f)),
                (.1170f, .0061f, b.Paint(Wood, Cloth)), (L * .58f, .0066f, b.Paint(Wood * 1.05f, Cloth)),
                (s0 - .0010f, .0063f, b.Paint(Steel * .55f, Metal)),
            }, endRadius: .0076f, endZ: s0);
            // Iron socket and a long square bodkin, an edge on top.
            b.Stations(Sides, Phase, new[] { (s0, .0076f, b.Paint(Steel * .55f, Metal)), (s0 + .0060f, .0074f, b.Paint(Steel * .62f, Metal)) },
                endRadius: .0064f, endZ: s0 + .0220f);
            b.Cap(b.Ring(s0 + .0220f, .0064f, Sides, Phase), b.Paint(Steel * .5f, Metal), +1f);
            b.Lozenge(new[]
            {
                (s0 + .0180f, .0058f, .0058f), (s0 + .0250f, .0066f, .0066f), (s0 + .0420f, .0052f, .0052f), (L - .0080f, .0022f, .0022f), (L, 0f, 0f),
            }, () => b.Paint(Steel * .9f, Metal, .07f), wideAlongY: true);
            // Two parchment vanes in one plane (level), so the bolt lies in the groove; set into the flat faces of the shaft.
            float r = .0049f;
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 outward = new Vector3(side, 0f, 0f);
                b.Face(b.Paint(Cord * 1.12f, Cloth, .07f), Vector3.zero,
                    outward * r + Vector3.forward * .0120f, outward * (r + .0135f) + Vector3.forward * .0160f,
                    outward * (r + .0128f) + Vector3.forward * .0600f, outward * r + Vector3.forward * .0920f);
            }
        }

        // ---------------------------------------------------------------------------------------------------------- builder
        sealed class Builder
        {
            readonly List<Vector3> _v = new List<Vector3>();
            readonly List<Vector3> _n = new List<Vector3>();
            readonly List<Color> _c = new List<Color>();
            readonly List<int> _t = new List<int>();
            readonly System.Random _rng;

            public Builder(int seed) { _rng = new System.Random(seed); }

            float Uniform(float a) => (float)(_rng.NextDouble() * 2.0 - 1.0) * a;

            /// <summary>A face colour: the linear palette colour jittered (as lpmesh.jitter), sRGB-encoded, alpha = kind / 10.</summary>
            public Color Paint(Vector3 linear, float kind, float amount = .08f)
            {
                float k = 1f + Uniform(amount), w = Uniform(.02f);
                return new Color(Mathf.LinearToGammaSpace(Mathf.Max(0f, linear.x * (k + w))), Mathf.LinearToGammaSpace(Mathf.Max(0f, linear.y * k)),
                    Mathf.LinearToGammaSpace(Mathf.Max(0f, linear.z * (k - w))), kind / 10f);
            }

            Color Vary(Color c) { float k = 1f + Uniform(.05f); return new Color(c.r * k, c.g * k, c.b * k, c.a); }

            public Vector3[] Ring(float z, float radius, int sides, float phase)
            {
                var ring = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float a = phase + i * Mathf.PI * 2f / sides;
                    ring[i] = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, z);
                }
                return ring;
            }

            /// <summary>A flat convex polygon; its front faces <paramref name="outward"/> (zero: as listed).</summary>
            public void Face(Color color, Vector3 outward, params Vector3[] p)
            {
                Vector3 normal = Vector3.Cross(p[1] - p[0], p[2] - p[0]);
                if (normal.sqrMagnitude < 1e-16f && p.Length > 3) normal = Vector3.Cross(p[2] - p[0], p[3] - p[0]);
                if (outward != Vector3.zero && Vector3.Dot(normal, outward) < 0f) { System.Array.Reverse(p); normal = -normal; }
                normal.Normalize();
                int start = _v.Count;
                for (int i = 0; i < p.Length; i++) { _v.Add(p[i]); _n.Add(normal); _c.Add(color); }
                for (int i = 1; i < p.Length - 1; i++) { _t.Add(start); _t.Add(start + i); _t.Add(start + i + 1); }
            }

            static Vector3 Centre(params Vector3[] p) { Vector3 s = Vector3.zero; foreach (var q in p) s += q; return s / p.Length; }

            /// <summary>The sides between two rings (same count), each side its own shade of <paramref name="color"/>.</summary>
            public void Loft(Vector3[] a, Vector3[] b, Color color)
            {
                int n = a.Length;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    bool aPoint = (a[i] - a[j]).sqrMagnitude < 1e-14f, bPoint = (b[i] - b[j]).sqrMagnitude < 1e-14f;
                    Vector3 c = Centre(a[i], a[j], b[i], b[j]);
                    Vector3 outward = new Vector3(c.x, c.y, 0f);
                    if (bPoint) Face(Vary(color), outward, a[i], a[j], b[i]);
                    else if (aPoint) Face(Vary(color), outward, a[i], b[j], b[i]);
                    else Face(Vary(color), outward, a[i], a[j], b[j], b[i]);
                }
            }

            public void Cap(Vector3[] ring, Color color, float facing) => Face(color, new Vector3(0f, 0f, facing), (Vector3[])ring.Clone());

            /// <summary>
            /// A round shaft through stations (z, radius, colour of the stretch that starts there), ending at <paramref name="endZ"/>
            /// with <paramref name="endRadius"/>.
            /// </summary>
            public void Stations(int sides, float phase, (float z, float r, Color c)[] stations, float endRadius, float endZ)
            {
                for (int i = 0; i < stations.Length; i++)
                {
                    float z1 = i + 1 < stations.Length ? stations[i + 1].z : endZ;
                    float r1 = i + 1 < stations.Length ? stations[i + 1].r : endRadius;
                    if (z1 <= stations[i].z) continue;
                    Loft(Ring(stations[i].z, stations[i].r, sides, phase), Ring(z1, r1, sides, phase), stations[i].c);
                }
            }

            /// <summary>A blade of lozenge section through stations (z, half-width, half-thickness); the last station may be a point.</summary>
            public void Lozenge((float z, float w, float t)[] stations, System.Func<Color> color, bool wideAlongY)
            {
                Vector3[] Section((float z, float w, float t) s) => wideAlongY
                    ? new[] { new Vector3(s.t, 0f, s.z), new Vector3(0f, s.w, s.z), new Vector3(-s.t, 0f, s.z), new Vector3(0f, -s.w, s.z) }
                    : new[] { new Vector3(s.w, 0f, s.z), new Vector3(0f, s.t, s.z), new Vector3(-s.w, 0f, s.z), new Vector3(0f, -s.t, s.z) };
                for (int i = 0; i + 1 < stations.Length; i++)
                {
                    var a = Section(stations[i]); var b = Section(stations[i + 1]);
                    for (int k = 0; k < 4; k++)
                    {
                        int j = (k + 1) % 4;
                        Vector3 c = Centre(a[k], a[j], b[k], b[j]);
                        Vector3 outward = new Vector3(c.x, c.y, 0f);
                        if ((b[k] - b[j]).sqrMagnitude < 1e-14f) Face(color(), outward, a[k], a[j], b[k]);
                        else Face(color(), outward, a[k], a[j], b[j], b[k]);
                    }
                }
            }

            /// <summary>An axis-aligned box (half sizes); the back (-Z) and front (+Z) faces can be left out where they touch something.</summary>
            public void Box(Vector3 centre, Vector3 half, Color color, bool skipBack = false, bool skipFront = false)
            {
                Vector3 P(float x, float y, float z) => centre + Vector3.Scale(half, new Vector3(x, y, z));
                Face(Vary(color), Vector3.right, P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1));
                Face(Vary(color), Vector3.left, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1));
                Face(Vary(color), Vector3.up, P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1));
                Face(Vary(color), Vector3.down, P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1));
                if (!skipFront) Face(Vary(color), Vector3.forward, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1));
                if (!skipBack) Face(Vary(color), Vector3.back, P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1));
            }

            public Mesh Make(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_v);
                mesh.SetNormals(_n);
                mesh.SetColors(_c);
                mesh.SetUVs(1, _v);   // rest position: the character shader keys its grain to it
                mesh.SetTriangles(_t, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
