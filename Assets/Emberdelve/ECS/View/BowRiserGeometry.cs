using System.Collections.Generic;
using UnityEngine;

namespace Emberdelve.Player
{
    /// <summary>
    /// The bow's handle (riser), presentation only. A carved wooden riser swept along a spine that runs straight through the
    /// grip and bends into each limb, its ends fading over the limbs' roots; an arrow shelf with a leather rest pad and a
    /// strike plate under a sight window cut on the arrow side; a spirally wound leather grip; cord whippings at both ends
    /// of the grip and over each fade; a carved collar above and below the grip; a steel pin through each fade. Bow space as
    /// <see cref="BowSolidGeometry"/>: y along the bow, z towards the target, the arrow on +x. Original design (owner request,
    /// 7 Dec 2026); the reference's recurve was looked at only for its layout (a long riser, the grip swelling towards the
    /// archer, bindings where the limbs leave it). The guard boxes (<see cref="BowGuardPose"/>) are unchanged.
    /// </summary>
    public static class BowRiserGeometry
    {
        public const int WoodSubmesh = 0, LeatherSubmesh = 1, MetalSubmesh = 2, CordSubmesh = 3, SubmeshCount = 4;
        /// <summary>The cord whippings' colour on the grip leather material (waxed linen).</summary>
        public static readonly Color CordColor = new Color(.46f, .37f, .25f, 1f);

        /// <summary>
        /// The bow's wood (limbs, riser body, collars) in the low-poly weapons' look, not the walnut texture (owner, 8 Dec 2026: the
        /// texture did not suit the facet speckle). The material is the shared vertex-colour one (DakaDaka/Low Poly Character, as
        /// the arrows): albedo in the vertex colour, sRGB as that shader reads it, alpha = surface kind / 10 (1, wood; its grain
        /// cells are keyed to the rest position in UV1), every facet its own shade. Tones and tint as the low-poly crossbow
        /// (Tools/Art/LowPolyWeapons parts.py WOOD_C / WOOD_DK, facet.py TINT).
        /// </summary>
        public static readonly Vector3 Walnut = new Vector3(.27f, .19f, .11f), WalnutDark = new Vector3(.15f, .10f, .065f);

        /// <summary>One facet's colour: <paramref name="tone"/> lighter or darker by up to 6% and a little warmer or cooler.</summary>
        public static Color WoodFacet(System.Random rng, Vector3 tone)
        {
            float k = 1f + (float)(rng.NextDouble() * 2.0 - 1.0) * .06f, warm = (float)(rng.NextDouble() * 2.0 - 1.0) * .012f;
            return new Color(tone.x * (k + warm), tone.y * k, tone.z * (k - warm), .1f);
        }

        /// <summary>Each end of the riser along the bow, where the limb leaves it.</summary>
        public const float End = .140f;
        /// <summary>The leather wrap, where the bow hand holds.</summary>
        public const float GripBottom = -.0705f, GripTop = .004f;
        /// <summary>Top of the wooden shelf; the rest pad on it reaches <see cref="RestTop"/>, the underside of the arrow
        /// (BowPresentation lays the arrow at y .015, x .024, 4.5 mm thick).</summary>
        public const float Shelf = .0085f, RestTop = .0105f;
        /// <summary>The sight window's flat wall beside the arrow (the arrow's side is at x .0195).</summary>
        public const float WindowWall = .0165f;
        /// <summary>
        /// Where the bow hand's index finger runs round the grip: its middle line a finger's half thickness and a millimetre under
        /// the shelf, so the arrow passes over the finger. Both views put the hand there (<see cref="BowHandFit"/>).
        /// </summary>
        public const float IndexLine = Shelf - .0095f;
        private const float WindowFullBy = .040f, WindowClosedAt = .068f;
        private const float SpineStraightTo = .075f, LimbRoot = .075f;
        private const int Sides = 16;
        private const float Squareness = 2.6f;

        // Body profile along the bow (half width in x, half depth towards the target and towards the archer). Near the ends the
        // limb enclosure takes over (EnclosureAt), so the riser always covers the limbs' roots, drawn or not.
        private static readonly float[] KeyY = { -.140f, -.128f, -.110f, -.092f, -.080f, -.071f, -.050f, -.032f, -.012f, .003f, .0085f, .030f, .055f, .075f, .092f, .110f, .128f, .140f };
        private static readonly float[] KeyA = { .0190f, .0235f, .0275f, .0282f, .0270f, .0236f, .0224f, .0222f, .0222f, .0234f, .0262f, .0254f, .0262f, .0276f, .0282f, .0275f, .0235f, .0190f };
        private static readonly float[] KeyBack = { .0190f, .0245f, .0295f, .0302f, .0288f, .0256f, .0250f, .0250f, .0252f, .0258f, .0272f, .0268f, .0280f, .0296f, .0302f, .0295f, .0245f, .0190f };
        private static readonly float[] KeyBelly = { .0190f, .0245f, .0298f, .0308f, .0298f, .0292f, .0318f, .0326f, .0296f, .0270f, .0272f, .0262f, .0276f, .0296f, .0302f, .0295f, .0245f, .0190f };

        private const float LeatherLow = .0006f, LeatherHigh = .0023f, LeatherLip = .0006f;
        private const int LeatherTurns = 7, LeatherColumnsPerTurn = 24;
        private const float CordRadius = .0011f;

        private struct Section { public Vector3 Center, Normal; public float A, Back, Belly, Cut; }

        public static Mesh Build()
        {
            var b = new Builder();
            Core(b);
            Collar(b, -.0885f, -.0815f);
            Collar(b, .0745f, .0815f);
            Leather(b);
            for (int i = 0; i < 3; i++)
            {
                Cord(b, GripBottom - .0025f + i * .0022f, CordGroupBase + i);
                Cord(b, GripTop - .002f + i * .0022f, CordGroupBase + 3 + i);
            }
            for (int end = -1; end <= 1; end += 2)
            {
                for (int i = 0; i < 4; i++) Cord(b, end * (.1195f + i * .0024f), CordGroupBase + 10 + (end + 1) * 4 + i);
                for (int side = -1; side <= 1; side += 2) Pin(b, end * .1035f, side);
            }
            RestAndPlate(b);
            return b.ToMesh("RecurveRiser");
        }

        /// <summary>
        /// How far a point (bow space) lies outside the riser, the grip's leather included; negative inside. Measured along the
        /// section's radius through the point, within a fraction of a millimetre of the nearest distance on the grip's near-round
        /// sections; past the riser's ends, at least the distance past the end. For fitting the bow hand (<see cref="BowHandFit"/>).
        /// </summary>
        public static float Clearance(Vector3 p)
        {
            float y = Mathf.Clamp(p.y, -End, End);
            Section s = Mathf.Abs(y) < LimbRoot - .002f ? SectionAt(y) : EndSectionAt(y);
            Vector3 d = p - s.Center;
            float x = d.x, z = Vector3.Dot(d, s.Normal), depth = z >= 0f ? s.Back : s.Belly;
            float r = Mathf.Sqrt(x * x + z * z), gap;
            if (r < 1e-6f) gap = -Mathf.Min(s.A, depth);
            else
            {
                // The section's curve scaled by k passes through the point; the surface lies at r / k on the same ray.
                float k = Mathf.Pow(Mathf.Pow(Mathf.Abs(x) / s.A, Squareness) + Mathf.Pow(Mathf.Abs(z) / depth, Squareness), 1f / Squareness);
                gap = r - r / k;
            }
            if (!float.IsInfinity(s.Cut)) gap = Mathf.Max(gap, x - s.Cut);
            if (y >= GripBottom && y <= GripTop) gap -= LeatherHigh;
            float past = Mathf.Abs(p.y) - End;
            return past > 0f ? Mathf.Max(gap, past) : gap;
        }

        // The sections past the grip for Clearance alone, every EndStep along the bow. The limb enclosure there is a search of its
        // own (72 points of the limb's curve): it took most of closing a hand, whose little finger reaches these sections. The mesh
        // is built from the exact ones. A step the table does not carry within EndError (the enclosure starts with a jump at each
        // draw) is left to the exact section.
        private const int EndSteps = 268;
        private const float EndFrom = LimbRoot - .002f, EndStep = (End - EndFrom) / EndSteps, EndError = 2e-6f;
        private sealed class EndTable { public readonly Section[] At = new Section[EndSteps + 1]; public readonly bool[] Exact = new bool[EndSteps]; }
        private static readonly EndTable[] EndSections = new EndTable[2];

        private static Section EndSectionAt(float y)
        {
            int side = y < 0f ? 0 : 1;
            EndTable table = EndSections[side] ??= BuildEnd(side == 0 ? -1f : 1f);
            float at = (Mathf.Abs(y) - EndFrom) / EndStep;
            int low = Mathf.Clamp((int)at, 0, EndSteps - 1);
            return table.Exact[low] ? SectionAt(y) : Between(table.At[low], table.At[low + 1], at - low, y);
        }

        private static EndTable BuildEnd(float sign)
        {
            var table = new EndTable();
            for (int i = 0; i <= EndSteps; i++) table.At[i] = SectionAt(sign * (EndFrom + i * EndStep));
            for (int i = 0; i < EndSteps; i++)
            {
                float y = sign * (EndFrom + (i + .5f) * EndStep);
                Section exact = SectionAt(y), shown = Between(table.At[i], table.At[i + 1], .5f, y);
                table.Exact[i] = Mathf.Abs(exact.A - shown.A) > EndError || Mathf.Abs(exact.Back - shown.Back) > EndError
                    || Mathf.Abs(exact.Belly - shown.Belly) > EndError || Mathf.Abs(exact.Center.z - shown.Center.z) > EndError;
            }
            return table;
        }

        private static Section Between(in Section a, in Section b, float t, float y) => new Section
        {
            Center = new Vector3(0f, y, a.Center.z + (b.Center.z - a.Center.z) * t),
            Normal = Vector3.LerpUnclamped(a.Normal, b.Normal, t),
            A = a.A + (b.A - a.A) * t, Back = a.Back + (b.Back - a.Back) * t, Belly = a.Belly + (b.Belly - a.Belly) * t,
            Cut = float.PositiveInfinity   // the sight window has closed before these sections (WindowClosedAt)
        };

        // Broad phase only. The straight grip has no limb enclosure or spine tilt.
        // Over each Hermite interval, its four Bezier controls bound the profile.
        // A superellipse of power 2.6 fits inside the corresponding power-3 curve.
        // Expanding each radius by room also covers a radial extension by room.
        private static readonly Vector3[] GripLimits = BuildGripLimits();

        private static Vector3[] BuildGripLimits()
        {
            float Upper(float[] keys, int i)
            {
                float h = KeyY[i + 1] - KeyY[i];
                float a = i > 0 ? (keys[i + 1] - keys[i - 1]) / (KeyY[i + 1] - KeyY[i - 1]) : 0f;
                float b = i + 2 < keys.Length ? (keys[i + 2] - keys[i]) / (KeyY[i + 2] - KeyY[i]) : 0f;
                return Mathf.Max(Mathf.Max(keys[i], keys[i + 1]),
                    Mathf.Max(keys[i] + a * h / 3f, keys[i + 1] - b * h / 3f));
            }

            var limits = new Vector3[KeyY.Length - 1];
            for (int i = 0; i < limits.Length; i++)
                limits[i] = new Vector3(Upper(KeyA, i), Upper(KeyBack, i), Upper(KeyBelly, i));
            return limits;
        }

        internal static bool OutsideGrip(Vector3 p, float room)
        {
            if (Mathf.Abs(p.y) >= LimbRoot - .002f) return false;
            int i = 0;
            while (p.y > KeyY[i + 1]) i++;
            Vector3 limits = GripLimits[i];
            float pad = room + 1e-5f;
            if (p.y >= GripBottom && p.y <= GripTop) pad += LeatherHigh;
            float x = Mathf.Abs(p.x) / (limits.x + pad);
            float z = Mathf.Abs(p.z) / ((p.z >= 0f ? limits.y : limits.z) + pad);
            return x * x * x + z * z * z > 1f;
        }

        // ---------------------------------------------------------------- shape

        private static float Profile(float[] keys, float y)
        {
            int n = KeyY.Length;
            if (y <= KeyY[0]) return keys[0];
            if (y >= KeyY[n - 1]) return keys[n - 1];
            int i = 0;
            while (y > KeyY[i + 1]) i++;
            float h = KeyY[i + 1] - KeyY[i], s = (y - KeyY[i]) / h;
            float m0 = i > 0 ? (keys[i + 1] - keys[i - 1]) / (KeyY[i + 1] - KeyY[i - 1]) : 0f;
            float m1 = i + 2 < n ? (keys[i + 2] - keys[i]) / (KeyY[i + 2] - KeyY[i]) : 0f;
            float s2 = s * s, s3 = s2 * s;
            return (2 * s3 - 3 * s2 + 1) * keys[i] + (s3 - 2 * s2 + s) * h * m0 + (-2 * s3 + 3 * s2) * keys[i + 1] + (s3 - s2) * h * m1;
        }

        /// <summary>Spine depth: straight through the grip, then bending smoothly into the limb's own curve at the ends.</summary>
        private static float SpineZ(float y, out float slope)
        {
            float ay = Mathf.Abs(y), sign = y < 0f ? -1f : 1f;
            if (ay <= SpineStraightTo) { slope = 0f; return 0f; }
            float end = BowSolidGeometry.Curve(LimbT(End, 0f), 1, 0f).z;
            float endSlope = LimbSlope(End);
            float h = End - SpineStraightTo, s = (ay - SpineStraightTo) / h, s2 = s * s, s3 = s2 * s;
            float z = (-2 * s3 + 3 * s2) * end + (s3 - s2) * h * endSlope;
            slope = sign * ((-6 * s2 + 6 * s) * end + (3 * s2 - 2 * s) * h * endSlope) / h;
            if (ay > End) { z = end + (ay - End) * endSlope; slope = sign * endSlope; }
            return z;
        }

        private static float LimbT(float ay, float draw) => (ay - LimbRoot) / (.48f - .035f * draw);
        private static float LimbSlope(float ay)
        {
            float t = LimbT(ay, 0f);
            return (.12f * Mathf.PI * Mathf.Cos(t * Mathf.PI) - .055f) / .48f;
        }

        private static Section SectionAt(float y)
        {
            float z = SpineZ(y, out float slope);
            var s = new Section
            {
                Center = new Vector3(0f, y, z),
                Normal = new Vector3(0f, -slope, 1f).normalized,
                A = Profile(KeyA, y), Back = Profile(KeyBack, y), Belly = Profile(KeyBelly, y),
                Cut = WindowCut(y)
            };
            EnclosureAt(ref s);
            return s;
        }

        /// <summary>Widens a section so that it covers the limb where the limb crosses its plane, at rest and at full draw.</summary>
        private static void EnclosureAt(ref Section s)
        {
            if (Mathf.Abs(s.Center.y) < LimbRoot - .002f) return;
            int sign = s.Center.y < 0f ? -1 : 1;
            Vector3 tangent = Vector3.Cross(s.Normal, Vector3.right).normalized * sign;
            for (int k = 0; k <= 2; k++)
            {
                float draw = k * .5f;
                // The limb's centre where it crosses this section's plane (the plane is tilted with the spine).
                float lo = 0f, hi = .35f;
                if (Vector3.Dot(BowSolidGeometry.Curve(lo, sign, draw) - s.Center, tangent) > 0f) continue;
                for (int it = 0; it < 24; it++)
                {
                    float mid = (lo + hi) * .5f;
                    if (Vector3.Dot(BowSolidGeometry.Curve(mid, sign, draw) - s.Center, tangent) > 0f) hi = mid; else lo = mid;
                }
                float t = (lo + hi) * .5f;
                Vector3 c = BowSolidGeometry.Curve(t, sign, draw);
                float rx = Mathf.Lerp(.025f, .008f, t), rz = Mathf.Lerp(.028f, .012f, t);
                float dz = Vector3.Dot(c - s.Center, s.Normal);
                const float margin = .0009f;
                s.A = Mathf.Max(s.A, (rx + margin) / .99f);
                s.Back = Mathf.Max(s.Back, (.87f * rz + margin + Mathf.Max(0f, dz)) / .95f);
                s.Belly = Mathf.Max(s.Belly, (.87f * rz + margin + Mathf.Max(0f, -dz)) / .95f);
            }
        }

        private static float WindowCut(float y)
        {
            if (y < Shelf) return float.PositiveInfinity;
            if (y <= WindowFullBy) return WindowWall;
            if (y >= WindowClosedAt) return float.PositiveInfinity;
            // Eases out of the flat wall and still rises where it meets the surface, so the window's top is round, not pointed.
            float t = (y - WindowFullBy) / (WindowClosedAt - WindowFullBy);
            return Mathf.Lerp(WindowWall, Profile(KeyA, y) + .0015f, t * t);
        }

        private static float Pow(float c, float e) => Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), e);

        /// <summary>Angle 0 is the back of the riser (towards the target); the seam of the wood texture runs there.</summary>
        private static float Angle(float j) => Mathf.PI * .5f + j * Mathf.PI * 2f / Sides;

        private static Vector3 Surface(in Section s, float angle, bool cut, out bool clamped)
        {
            float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle), e = 2f / Squareness;
            float x = s.A * Pow(cos, e), z = (sin >= 0f ? s.Back : s.Belly) * Pow(sin, e);
            clamped = cut && x > s.Cut;
            if (clamped) x = s.Cut;
            return s.Center + Vector3.right * x + s.Normal * z;
        }

        private static Vector3 Surface(float y, float angle) => Surface(SectionAt(y), angle, false, out _);

        private static Vector3 Outward(float y, float angle)
        {
            const float d = .0004f, da = .01f;
            Vector3 alongY = Surface(y + d, angle) - Surface(y - d, angle);
            Vector3 around = Surface(y, angle + da) - Surface(y, angle - da);
            Vector3 n = Vector3.Cross(around * 1000f, alongY * 1000f).normalized;
            Section s = SectionAt(y);
            if (Vector3.Dot(n, Surface(y, angle) - s.Center) < 0f) n = -n;
            return n;
        }

        // ---------------------------------------------------------------- parts

        private const int GroupWood = 1, GroupWindow = 2, GroupShelf = 3, GroupCap = 4, GroupCollar = 10, GroupLeather = 20, GroupLeatherLip = 21, CordGroupBase = 40, GroupPin = 70, GroupPad = 80;

        private static void Core(Builder b)
        {
            var heights = new List<float>();
            for (int k = 0; -End + k * .0045f < End - .001f; k++) heights.Add(-End + k * .0045f);
            heights.AddRange(new[] { End, GripBottom, GripTop, WindowFullBy, WindowClosedAt, -.0885f, -.0815f, .0745f, .0815f });
            // The window's rounded top narrows fastest just under its crown: denser rings there.
            float crown = WindowCrown();
            for (float y = WindowFullBy + .0025f; y < crown - .0012f; y += .0025f) heights.Add(y);
            heights.AddRange(new[] { crown - .0006f, crown });
            heights.RemoveAll(y => Mathf.Abs(y - Shelf) < .0012f);
            heights.Sort();
            // Two rings at the shelf: the full section below it and the window's cut section above it; the faces between
            // them are the shelf's top.
            var rings = new List<(float y, bool cut)>();
            bool shelfDone = false;
            foreach (float y in heights)
            {
                if (!shelfDone && y > Shelf) { rings.Add((Shelf, false)); rings.Add((Shelf, true)); shelfDone = true; }
                if (rings.Count > 0 && Mathf.Abs(rings[rings.Count - 1].y - y) < .0008f) continue;
                rings.Add((y, y > Shelf));
            }
            int rows = rings.Count, cols = Sides + 1;
            var grid = new Vector3[rows, cols];
            var u = new float[rows, cols];
            var windowRow = new bool[rows];
            var sections = new Section[rows];
            float shelfEdge = WindowEdge(SectionAt(Shelf));
            for (int r = 0; r < rows; r++)
            {
                float y = rings[r].y;
                sections[r] = SectionAt(y);
                // The window's rim always lies on the face columns' outer edges, so the cut ends on mesh edges instead of
                // stepping from vertex to vertex. Rows next to the window ease back to even columns where nothing shows.
                float edge = rings[r].cut ? WindowEdge(sections[r]) : 0f;
                windowRow[r] = edge > 0f;
                float half = windowRow[r] ? edge
                    : y >= GripTop - .0001f && y <= Shelf + .0001f ? shelfEdge
                    : y > Shelf ? Mathf.Lerp(0f, EvenHalf, (y - crown) / (.0745f - crown))
                    : EvenHalf;
                for (int j = 0; j < cols; j++)
                {
                    float angle = ColumnAngle(j, half);
                    grid[r, j] = Surface(sections[r], angle, rings[r].cut, out _);
                    // By angle, so the grain stays straight where the columns move.
                    u[r, j] = (angle - Mathf.PI * .5f) / (Mathf.PI * 2f);
                }
            }
            for (int r = 0; r < rows - 1; r++)
                for (int j = 0; j < Sides; j++)
                {
                    if (rings[r].y >= GripBottom - .0001f && rings[r + 1].y <= GripTop + .0001f) continue;
                    bool shelf = Mathf.Approximately(rings[r].y, rings[r + 1].y);
                    bool window = !shelf && j >= FaceFirst && j < FaceLast && (windowRow[r] || windowRow[r + 1]);
                    int group = shelf ? GroupShelf : window ? GroupWindow : GroupWood;
                    Vector3 outward = shelf ? Vector3.up : window ? Vector3.right
                        : (grid[r, j] + grid[r + 1, j + 1]) * .5f - sections[r].Center;
                    float v0 = rings[r].y / .48f + .5f, v1 = rings[r + 1].y / .48f + .5f;
                    b.Quad(WoodSubmesh, group, outward,
                        grid[r, j], grid[r, j + 1], grid[r + 1, j + 1], grid[r + 1, j],
                        new Vector2(u[r, j], v0), new Vector2(u[r, j + 1], v0), new Vector2(u[r + 1, j + 1], v1), new Vector2(u[r + 1, j], v1));
                }
            // The ends: an annulus from the riser's rim down onto the limb, which carries on out of it.
            for (int end = -1; end <= 1; end += 2)
            {
                Section s = SectionAt(end * End);
                Vector3 tangent = Vector3.Cross(s.Normal, Vector3.right).normalized * end;
                float t = LimbT(End, 0f);
                Vector3 c = BowSolidGeometry.Curve(t, end, 0f);
                float rx = Mathf.Lerp(.025f, .008f, t) * .8f, rz = Mathf.Lerp(.028f, .012f, t) * .8f;
                for (int j = 0; j < Sides; j++)
                {
                    float a0 = Angle(j), a1 = Angle(j + 1);
                    Vector3 o0 = Surface(s, a0, false, out _), o1 = Surface(s, a1, false, out _);
                    Vector3 i0 = c + Vector3.right * rx * Mathf.Cos(a0) + s.Normal * rz * Mathf.Sin(a0);
                    Vector3 i1 = c + Vector3.right * rx * Mathf.Cos(a1) + s.Normal * rz * Mathf.Sin(a1);
                    b.Quad(WoodSubmesh, GroupCap, tangent, o0, o1, i1, i0,
                        Uv(j, end * End), Uv(j + 1, end * End), Uv(j + 1, end * End - end * .01f), Uv(j, end * End - end * .01f));
                }
            }
        }

        private static Vector2 Uv(float j, float y) => new Vector2(j / Sides, y / .48f + .5f);

        // The columns around the arrow side (angle 0) that carry the sight window; evenly spaced they span +-EvenHalf.
        private const int FaceFirst = 10, FaceLast = 14;
        private const float EvenHalf = (FaceLast - FaceFirst) * .5f * Mathf.PI * 2f / Sides;

        /// <summary>Half the angle over which the window's cut flattens a section, 0 where it does not reach it.</summary>
        private static float WindowEdge(in Section s)
        {
            if (float.IsInfinity(s.Cut) || s.Cut >= s.A) return 0f;
            return Mathf.Acos(Mathf.Pow(s.Cut / s.A, Squareness * .5f));
        }

        /// <summary>Column j's angle, rising from pi/2 at column 0 to 5pi/2 at column Sides: the face columns span +-half, the
        /// column beside each face edge sits halfway to the side (+-pi/2), every other column keeps <see cref="Angle"/> (so
        /// the riser's outline is unchanged); half = EvenHalf gives <see cref="Angle"/> everywhere.</summary>
        private static float ColumnAngle(int j, float half)
        {
            const float turn = Mathf.PI * 2f, quarter = Mathf.PI * .5f;
            if (j >= FaceFirst && j <= FaceLast)
                return turn + (j - (FaceFirst + FaceLast) * .5f) / ((FaceLast - FaceFirst) * .5f) * half;
            if (j == FaceLast + 1) return turn + (half + quarter) * .5f;
            if (j == FaceFirst - 1) return turn - (half + quarter) * .5f;
            return Angle(j);
        }

        /// <summary>Where the window's cut leaves the riser's surface (its crown): the cut reaches the section's half width.</summary>
        private static float WindowCrown()
        {
            float lo = WindowFullBy, hi = WindowClosedAt - .0001f;
            for (int it = 0; it < 30; it++)
            {
                float mid = (lo + hi) * .5f;
                if (WindowCut(mid) < Profile(KeyA, mid)) lo = mid; else hi = mid;
            }
            return hi;
        }

        /// <summary>A carved band standing 1.5 mm proud of the riser, with bevelled edges.</summary>
        private static void Collar(Builder b, float y0, float y1)
        {
            float[] ys = { y0, y0 + .0012f, y1 - .0012f, y1 };
            float[] offs = { 0f, .0015f, .0015f, 0f };
            for (int k = 0; k < 3; k++)
                for (int j = 0; j < Sides; j++)
                {
                    Vector3 P(int kk, int jj) => Surface(ys[kk], Angle(jj)) + Outward(ys[kk], Angle(jj)) * offs[kk];
                    Vector3 outward = Outward((ys[k] + ys[k + 1]) * .5f, Angle(j + .5f));
                    b.Quad(WoodSubmesh, GroupCollar + k, outward,
                        P(k, j), P(k, j + 1), P(k + 1, j + 1), P(k + 1, j),
                        Uv(j, ys[k]), Uv(j + 1, ys[k]), Uv(j + 1, ys[k + 1]), Uv(j, ys[k + 1]));
                }
        }

        /// <summary>A leather strip wound in a spiral from the bottom of the grip to the top, each turn lapping over the last.</summary>
        private static void Leather(Builder b)
        {
            float pitch = (GripTop - GripBottom) / LeatherTurns, width = pitch + .0022f;
            int columns = Mathf.CeilToInt(LeatherColumnsPerTurn * (GripTop - GripBottom + width) / pitch);
            Vector3[] p0 = new Vector3[columns + 1], p1 = new Vector3[columns + 1], p2 = new Vector3[columns + 1];
            bool[] open = new bool[columns + 1];
            for (int c = 0; c <= columns; c++)
            {
                float angle = Angle(0) - c * Mathf.PI * 2f / LeatherColumnsPerTurn;
                float low = GripBottom - width + pitch * c / LeatherColumnsPerTurn;
                float yl = Mathf.Clamp(low, GripBottom, GripTop), yu = Mathf.Clamp(low + width, GripBottom, GripTop);
                open[c] = yu - yl > .0002f;
                float yh = Mathf.Max(yl, yu - LeatherLip);
                p0[c] = Surface(yl, angle) + Outward(yl, angle) * LeatherLow;
                p1[c] = Surface(yh, angle) + Outward(yh, angle) * Mathf.Lerp(LeatherLow, LeatherHigh, (yh - yl) / width);
                p2[c] = Surface(yu, angle) + Outward(yu, angle) * (LeatherLow + .0001f);
            }
            for (int c = 0; c < columns; c++)
            {
                if (!open[c] && !open[c + 1]) continue;
                float angle = Angle(0) - (c + .5f) * Mathf.PI * 2f / LeatherColumnsPerTurn;
                Vector3 n = Outward((p0[c].y + p1[c].y) * .5f, angle);
                float u0 = c / (float)LeatherColumnsPerTurn, u1 = (c + 1) / (float)LeatherColumnsPerTurn;
                b.Quad(LeatherSubmesh, GroupLeather, n, p0[c], p0[c + 1], p1[c + 1], p1[c],
                    new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, .9f), new Vector2(u0, .9f));
                b.Quad(LeatherSubmesh, GroupLeatherLip, Vector3.up + n * .3f, p1[c], p1[c + 1], p2[c + 1], p2[c],
                    new Vector2(u0, .9f), new Vector2(u1, .9f), new Vector2(u1, 1f), new Vector2(u0, 1f));
            }
        }

        /// <summary>One turn of cord round the riser at a height, lying on the leather where the leather is.</summary>
        private static void Cord(Builder b, float y, int group)
        {
            const int around = 14, tube = 5;
            float bed = y >= GripBottom && y <= GripTop ? LeatherHigh : 0f;
            Section s = SectionAt(y);
            Vector3 tangent = Vector3.Cross(s.Normal, Vector3.right).normalized;
            var grid = new Vector3[around + 1, tube + 1];
            var outs = new Vector3[around + 1, tube + 1];
            for (int i = 0; i <= around; i++)
            {
                float angle = Angle(i * (float)Sides / around);
                Vector3 n = Outward(y, angle);
                Vector3 centre = Surface(s, angle, false, out _) + n * (bed + CordRadius * .85f);
                for (int k = 0; k <= tube; k++)
                {
                    float a = k * Mathf.PI * 2f / tube;
                    Vector3 dir = n * Mathf.Cos(a) + tangent * Mathf.Sin(a);
                    grid[i, k] = centre + dir * CordRadius;
                    outs[i, k] = dir;
                }
            }
            for (int i = 0; i < around; i++)
                for (int k = 0; k < tube; k++)
                    b.Quad(CordSubmesh, group, outs[i, k] + outs[i + 1, k + 1],
                        grid[i, k], grid[i + 1, k], grid[i + 1, k + 1], grid[i, k + 1],
                        new Vector2(i / (float)around, k / (float)tube), new Vector2((i + 1) / (float)around, k / (float)tube),
                        new Vector2((i + 1) / (float)around, (k + 1) / (float)tube), new Vector2(i / (float)around, (k + 1) / (float)tube));
        }

        /// <summary>A domed steel pin head where the limb is pinned into the riser.</summary>
        private static void Pin(Builder b, float y, int side)
        {
            const int n = 8;
            const float radius = .0029f, rise = .0009f, dome = .0005f;
            Section s = SectionAt(y);
            Vector3 axis = Vector3.right * side;
            Vector3 tangent = Vector3.Cross(s.Normal, Vector3.right).normalized;
            Vector3 foot = s.Center + axis * (s.A - .0002f);
            Vector3 top = foot + axis * (rise + dome);
            for (int i = 0; i < n; i++)
            {
                float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
                Vector3 r0 = tangent * Mathf.Cos(a0) + s.Normal * Mathf.Sin(a0), r1 = tangent * Mathf.Cos(a1) + s.Normal * Mathf.Sin(a1);
                Vector3 b0 = foot + r0 * radius, b1 = foot + r1 * radius;
                Vector3 t0 = foot + axis * rise + r0 * radius * .85f, t1 = foot + axis * rise + r1 * radius * .85f;
                b.Quad(MetalSubmesh, GroupPin, r0 + r1, b0, b1, t1, t0, Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
                b.Tri(MetalSubmesh, GroupPin + 1, axis, t0, t1, top, Vector2.zero, Vector2.right, Vector2.one);
            }
        }

        /// <summary>The leather rest pad on the shelf and the strike plate on the window wall, both under and beside the arrow.</summary>
        private static void RestAndPlate(Builder b)
        {
            float outer = Profile(KeyA, Shelf) * .95f;
            Slab(b, new Vector3((WindowWall + outer) * .5f, (Shelf + RestTop) * .5f, 0f),
                new Vector3(outer - WindowWall, RestTop - Shelf, .024f), .0007f, GroupPad);
            Slab(b, new Vector3(WindowWall + .0007f, RestTop + .008f, 0f), new Vector3(.0014f, .016f, .020f), .0005f, GroupPad + 10);
        }

        /// <summary>A chamfered box: each face its own smoothing group, the chamfers shared.</summary>
        private static void Slab(Builder b, Vector3 centre, Vector3 size, float chamfer, int group)
        {
            Vector3 h = size * .5f;
            for (int axis = 0; axis < 3; axis++)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 n = Vector3.zero; n[axis] = sign;
                    int u = (axis + 1) % 3, v = (axis + 2) % 3;
                    Vector3 du = Vector3.zero, dv = Vector3.zero;
                    du[u] = h[u] - chamfer; dv[v] = h[v] - chamfer;
                    Vector3 c = centre + n * h[axis];
                    b.Quad(LeatherSubmesh, group + axis * 2 + (sign + 1) / 2, n, c - du - dv, c + du - dv, c + du + dv, c - du + dv,
                        Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
                    // Chamfer strip towards the +u neighbour.
                    Vector3 nu = Vector3.zero; nu[u] = 1f;
                    Vector3 cu = centre + n * (h[axis] - chamfer) + nu * h[u];
                    Vector3 ddv = Vector3.zero; ddv[v] = h[v] - chamfer;
                    b.Quad(LeatherSubmesh, group + 9, n + nu, c + du - dv, cu - ddv, cu + ddv, c + du + dv,
                        Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
                    Vector3 cuN = centre + n * (h[axis] - chamfer) - nu * h[u];
                    b.Quad(LeatherSubmesh, group + 9, n - nu, c - du - dv, c - du + dv, cuN + ddv, cuN - ddv,
                        Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
                }
        }

        // ---------------------------------------------------------------- mesh assembly

        /// <summary>Collects quads per submesh; normals are averaged over faces that share a position and a smoothing group,
        /// so groups give crisp edges and the texture seam stays smooth.</summary>
        private sealed class Builder
        {
            private readonly List<Vector3> _v = new List<Vector3>();
            private readonly List<Vector2> _uv = new List<Vector2>();
            private readonly List<int> _group = new List<int>();
            private readonly List<bool> _wood = new List<bool>();
            private readonly List<int>[] _tri = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };

            private int Add(Vector3 p, Vector2 uv, int group, bool wood) { _v.Add(p); _uv.Add(uv); _group.Add(group); _wood.Add(wood); return _v.Count - 1; }

            public void Tri(int sub, int group, Vector3 outward, Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-14f) return;
                bool wood = sub == WoodSubmesh;
                int ia = Add(a, ua, group, wood), ib = Add(b, ub, group, wood), ic = Add(c, uc, group, wood);
                if (Vector3.Dot(n, outward) >= 0f) { _tri[sub].Add(ia); _tri[sub].Add(ib); _tri[sub].Add(ic); }
                else { _tri[sub].Add(ia); _tri[sub].Add(ic); _tri[sub].Add(ib); }
            }

            public void Quad(int sub, int group, Vector3 outward, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
                Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                Tri(sub, group, outward, a, b, c, ua, ub, uc);
                Tri(sub, group, outward, a, c, d, ua, uc, ud);
            }

            public Mesh ToMesh(string name)
            {
                // Weld vertices that share a position, a smoothing group and a texture coordinate, then average normals over
                // position and group. The wood is not welded: each of its triangles keeps its own corners and its own shade.
                var weld = new Dictionary<(long, long, long, int, long, long), int>();
                var vertices = new List<Vector3>();
                var uvs = new List<Vector2>();
                var groups = new List<int>();
                var remap = new int[_v.Count];
                for (int i = 0; i < _v.Count; i++)
                {
                    var key = (Q(_v[i].x), Q(_v[i].y), Q(_v[i].z), _group[i], (long)Mathf.Round(_uv[i].x * 4096f), (long)Mathf.Round(_uv[i].y * 4096f));
                    if (_wood[i])
                    {
                        remap[i] = vertices.Count;
                        vertices.Add(_v[i]); uvs.Add(_uv[i]); groups.Add(_group[i]);
                        continue;
                    }
                    if (!weld.TryGetValue(key, out int index))
                    {
                        index = vertices.Count; weld[key] = index;
                        vertices.Add(_v[i]); uvs.Add(_uv[i]); groups.Add(_group[i]);
                    }
                    remap[i] = index;
                }
                var smooth = new Dictionary<(long, long, long, int), Vector3>();
                var triangles = new List<int>[SubmeshCount];
                for (int sub = 0; sub < SubmeshCount; sub++)
                {
                    triangles[sub] = new List<int>(_tri[sub].Count);
                    for (int t = 0; t < _tri[sub].Count; t += 3)
                    {
                        int a = remap[_tri[sub][t]], b = remap[_tri[sub][t + 1]], c = remap[_tri[sub][t + 2]];
                        triangles[sub].Add(a); triangles[sub].Add(b); triangles[sub].Add(c);
                        Vector3 n = Vector3.Cross((vertices[b] - vertices[a]) * 1000f, (vertices[c] - vertices[a]) * 1000f);
                        foreach (int v in new[] { a, b, c })
                        {
                            var key = (Q(vertices[v].x), Q(vertices[v].y), Q(vertices[v].z), groups[v]);
                            smooth.TryGetValue(key, out Vector3 sum);
                            smooth[key] = sum + n;
                        }
                    }
                }
                var normals = new Vector3[vertices.Count];
                for (int v = 0; v < vertices.Count; v++)
                    normals[v] = smooth[(Q(vertices[v].x), Q(vertices[v].y), Q(vertices[v].z), groups[v])].normalized;
                // The wood's facet shades (WoodFacet), the collars darker; the other submeshes' materials read no vertex colour.
                var colors = new Color[vertices.Count];
                var shades = new System.Random(29);
                var wood = triangles[WoodSubmesh];
                for (int t = 0; t < wood.Count; t += 3)
                {
                    bool collar = groups[wood[t]] >= GroupCollar && groups[wood[t]] < GroupLeather;
                    Color shade = WoodFacet(shades, collar ? WalnutDark : Walnut);
                    colors[wood[t]] = colors[wood[t + 1]] = colors[wood[t + 2]] = shade;
                }
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                if (vertices.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uvs);
                mesh.SetUVs(1, vertices);                 // the low-poly wood's rest position (its grain cells and speckle)
                SpeckleSurface.SetRest(mesh, vertices);   // the leather wraps the grip round, stretched: its speckle keys to the shape
                mesh.colors = colors;
                mesh.normals = normals;
                mesh.subMeshCount = SubmeshCount;
                for (int sub = 0; sub < SubmeshCount; sub++) mesh.SetTriangles(triangles[sub], sub);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                return mesh;
            }

            private static long Q(float f) => (long)Mathf.Round(f * 200000f);
        }
    }
}
