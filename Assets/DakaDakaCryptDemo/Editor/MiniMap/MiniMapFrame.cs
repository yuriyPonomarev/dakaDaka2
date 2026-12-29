using System.Collections.Generic;
using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    // ===================================================================================================================
    // Mini-map frame: the module contract, the perimeter shell with its doorway sockets, and the ruin helpers.
    //
    // Reference (Docs/Tasks/CRYPT_MINIMAP_REFERENCE_20261130.md, decoded): a crypt module is 32 x 32 m
    // (BP_DungeonModule BoxExtent 1600 x 1600 x 2500 cm), built on a 4 m kit grid with 6 m walls; 8 doorway sockets,
    // two per side, 8 m either side of the side's middle, on the entry plane z = 0; the door piece is a 4 m x 0.5 m x 6 m
    // wall with a 2 m x 2.7 m doorway. Each module's own wall stands in its outer 0.5 m (|x| or |z| 15.5..16), so two
    // modules meet back to back and a doorway is 1 m deep. The 3 x 2 arrangement, which sockets are open or collapsed,
    // and the round-arched doorway head are our own choices.
    //
    // MODULE CONTRACT (module files: MiniMap_<Module>.cs, one method each, `static void MM_<Module>(MiniModule m)`):
    // - Local frame: origin at the module centre on the entry plane; +X east, +Z north, Y up. Interior is |x|,|z| < 15.5.
    // - The builder builds the perimeter wall, doorway arches, reveals, thresholds, collapsed-doorway rubble and their
    //   colliders AFTER the module method, using m.wallHeight / m.ruin / m.wallCap. Never build anything at |x| or |z| > 15.5.
    // - Every OPEN socket needs walkable floor at y = 0 from the wall (15.5) at least 2.5 m inward, 3 m wide, centred on
    //   the socket (m.SocketLanding gives the rectangle). Drops and stairs start inside that.
    // - Floors, ceilings, stairs, props: all geometry goes into m.g (one mesh per module); harvested study props via m.Put.
    //   Walkable surfaces need colliders (m.Solid); stairs as stepped boxes, risers <= 0.2 m, treads >= 0.3 m.
    // - Monster navigation bakes one surface per 1 m cell, the LOWEST clear floor between y = -2 and +4.25; a cell may
    //   only step 0.25 m to its neighbour unless a real stair joins them. Monster posts (m.Post) must stand on such floor.
    //   Chests (m.Chest) spawn on y = 0 only. Player can go anywhere that has colliders.
    // - Light: m.Lamp boxes stop at the module's own walls (light does not leak through stone); m.Pool, m.Shaft for haze.
    // - Budget: <= 120k triangles per module including the shell (~35k with a paved floor). Report it from the build
    //   log. A chamfered Box/Block costs 44 triangles, an unchamfered one (bevel 0) 12: use bevel 0 for small or far bits.
    //   (1 Dec 2026: the owner has set no triangle limit; the 120k above is an agent's note. Modules are now built in the
    //   masonry rules of Docs/Art/ENVIRONMENT_STYLE.md: Skin, Box, Ring, Vault, Tile and Hexa draw coursed eased stones,
    //   about 2-3x the triangles; a box with bevel 0 stays one plain block.)
    // ===================================================================================================================
    public static partial class CryptDemoBuilder
    {
        private enum Socket { Wall, Open, Collapsed }

        private const float ModuleHalf = 16f, WallInner = 15.5f, SocketOffset = 8f, DoorHalf = 1f, DoorSpring = 1.7f;

        /// <summary>
        /// Mini-map lamp levels (owner, 1 Dec 2026: the map's light should match the masonry test crypt). Measured on
        /// Edit Mode stills of 20 module views against the test crypt's 12 stops (centre of frame): mean 0.075 -> 0.135
        /// (test crypt 0.137), warm pixels 20 % -> 49 % (54 %). Warm tint gain, warm falloff factor (below 1 reaches
        /// further), cool tint gain; big fires (tint peak >= 2.5, the braziers) keep the demo's values as in the test crypt.
        /// </summary>
        public static float MiniWarmGain = 1.2f, MiniWarmReach = 0.35f, MiniCoolGain = 1f;
        /// <summary>Hanging lanterns and chandeliers carry their room as the test crypt's corona does: their own gain and
        /// falloff factor (set while <see cref="miniHighLamp"/> is on).</summary>
        public static float MiniHighGain = 1.8f, MiniHighReach = 0.2f;
        private static bool miniHighLamp;

        private sealed class MiniModule
        {
            public string id;
            public Vector3 c;
            public Geo g = new Geo();
            public readonly VesselBatch vessels = new();
            public int solidStart;
            public readonly List<(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing)> pavingBacking = new();
            /// <summary>Every paved rectangle of the module (local x and z, height); bedded: it already lies on a bed of its own.</summary>
            public readonly List<(float x0, float z0, float x1, float z1, float y, bool bedded, bool footed)> paving = new();
            public Transform props;
            public readonly Socket[] sockets = new Socket[8];
            /// <summary>Perimeter wall height above the entry plane.</summary>
            public float wallHeight = 6f;
            /// <summary>0..1: how broken the top of the perimeter wall is and how much fallen stone lies at its foot.</summary>
            public float ruin = 0.35f;
            /// <summary>Lay a cap course along the wall top (seen from galleries or where there is no ceiling).</summary>
            public bool wallCap = true;
            /// <summary>Lowest floor of the module (for the wall to reach down into pits): the wall runs from here up.</summary>
            public float wallBottom = 0f;
            /// <summary>Plinth course along the wall foot on the entry plane (turn off where a pit or gallery meets the wall).</summary>
            public bool plinth = true;
            /// <summary>Fallen stones heaped at the wall foot on the entry plane (turn off where the floor there is not at y = 0).</summary>
            public bool footRubble = true;
            public readonly List<CryptLightingData.Lamp> lamps = new List<CryptLightingData.Lamp>();
            /// <summary>Per lamp: the fitting's light in the raid's palette (DungeonLightPalette.Kind), -1 by tint (raid look).</summary>
            public readonly List<int> lampKinds = new List<int>();
            /// <summary>Lamps (by index) the raid look never merges with a neighbour: a wall or a floor stands between them.</summary>
            public readonly HashSet<int> ownLamps = new HashSet<int>();
            /// <summary>Brightness of single lamps (by index) in the raid look, 1 when absent: a fitting in a narrow passage.</summary>
            public readonly Dictionary<int, float> lampGain = new Dictionary<int, float>();
            public readonly List<CryptLightingData.Pool> pools = new List<CryptLightingData.Pool>();
            public readonly List<CryptLightingData.Shaft> shafts = new List<CryptLightingData.Shaft>();
            public readonly List<CryptLightingData.Fog> fogs = new List<CryptLightingData.Fog>();
            public readonly List<(Vector3 p, float yaw, string n, bool boss)> posts = new List<(Vector3, float, string, bool)>();
            public readonly List<Vector3> chests = new List<Vector3>();
            /// <summary>Vault only: world foot of the exit portal (set with m.W) and the yaw its face looks along.</summary>
            public Vector3 exit = new Vector3(float.NaN, 0, 0);
            public float exitYaw;
            /// <summary>Cemetery only: world player start (set with m.W, y = floor + 0.1).</summary>
            public Vector3 start = new Vector3(float.NaN, 0, 0);

            public Vector3 W(float x, float y, float z) { return c + new Vector3(x, y, z); }
            public Vector3 W(Vector3 local) { return c + local; }
            // a dry run (MDryRun: a removed piece still uses up its random numbers) adds no colliders, lights or props
            public void Solid(string name, Vector3 localA, Vector3 localB) { if (mDry) return; AddSolid(id + "_" + name, W(localA), W(localB)); }

            public void Lamp(Vector3 local, Vector3 tint, float falloff, float flicker, Vector3 boxMin, Vector3 boxMax)
            {
                if (mDry) return;
                // light levels of the environment style (Docs/Art/ENVIRONMENT_STYLE.md): warm fire reaches further and
                // burns brighter than first authored, so the map's rooms come to the test crypt's levels
                bool warm = tint.x > tint.z;
                // braziers and other big fires (tint peak 2.5 and up) keep the demo's own values, as in the test crypt
                bool bigFire = warm && Mathf.Max(tint.x, Mathf.Max(tint.y, tint.z)) >= 2.5f;
                if (miniHighLamp && warm) { tint *= MiniHighGain; falloff *= MiniHighReach; }
                else if (!bigFire)
                {
                    tint *= warm ? MiniWarmGain : MiniCoolGain;
                    if (warm) falloff *= MiniWarmReach;
                }
                lamps.Add(new CryptLightingData.Lamp { position = W(local), tint = tint, falloff = falloff, flicker = flicker, boxMin = W(boxMin), boxMax = W(boxMax) });
                lampKinds.Add(raidLampKind);
            }
            public void Pool(Vector3 local, Vector3 radii, float strength, float flicker = 0f)
            {
                if (mDry) return;
                pools.Add(new CryptLightingData.Pool { centre = W(local), radii = radii, strength = strength, flicker = flicker });
            }
            public void Shaft(Vector3 local, Vector3 radii, Vector2 slope, float strength)
            {
                if (mDry) return;
                shafts.Add(new CryptLightingData.Shaft { centre = W(local), radii = radii, slope = slope, strength = strength });
            }
            /// <summary>
            /// A dense bank of cool bluish fog: an ellipsoid (local centre, radii in metres) whose density peaks at its
            /// centre. Put the centre at the floor for ground fog (half the bank lies under the floor). Through the
            /// middle the optical depth is about density x 4/3 x radius, so 0.1 over a 6 m radius already hides half.
            /// </summary>
            public void Fog(Vector3 local, Vector3 radii, float density, float drift = 1f)
            {
                if (mDry) return;
                fogs.Add(new CryptLightingData.Fog { centre = W(local), radii = radii, density = density, drift = drift });
            }
            /// <summary>A monster post. <paramref name="boss"/>: the Oathbroken Knight instead of a Hollow Servitor.</summary>
            public void Post(Vector3 local, float yaw, string name, bool boss = false) { posts.Add((W(local), yaw, id + "_" + name, boss)); }
            public void Chest(Vector3 local) { chests.Add(W(new Vector3(local.x, 0f, local.z))); }
            /// <summary>Places a harvested study prop (castMat for the Warrior/Archer casts, stone otherwise).</summary>
            public GameObject Put(string name, Mesh mesh, Vector3 local, float yaw, float scale = 1f, bool cast = false)
            {
                if (mDry) return null;
                if (mesh == null) { Debug.LogWarning("[MiniMap] missing prop mesh for " + name); return null; }
                return Prop(props, name, mesh, cast ? castMat : stoneMat, W(local), Quaternion.Euler(0, yaw, 0), scale);
            }

            public Socket At(int side, int k) { return sockets[side * 2 + k]; }
            public bool IsOpen(int side, int k) { return sockets[side * 2 + k] == Socket.Open; }

            /// <summary>Local centre of a socket on the boundary plane: side 0 S (-Z), 1 E (+X), 2 N (+Z), 3 W (-X); k 0 = -8 m along, 1 = +8 m.</summary>
            public static Vector3 SocketLocal(int side, int k) { return SideOut(side) * ModuleHalf + SideAlong(side) * (k == 0 ? -SocketOffset : SocketOffset); }

            /// <summary>Floor rectangle (local min x/z, max x/z) that must be walkable at y = 0 inside an open socket.</summary>
            public static Rect SocketLanding(int side, int k)
            {
                Vector3 a = SocketLocal(side, k) - SideOut(side) * 0.5f, b = a - SideOut(side) * 2.5f;
                Vector3 h = SideAlong(side) * 1.5f;
                Vector3 p = a + h, q = b - h;
                return Rect.MinMaxRect(Mathf.Min(p.x, q.x), Mathf.Min(p.z, q.z), Mathf.Max(p.x, q.x), Mathf.Max(p.z, q.z));
            }
        }

        private static Vector3 SideOut(int side)
        {
            switch (side) { case 0: return Vector3.back; case 1: return Vector3.right; case 2: return Vector3.forward; default: return Vector3.left; }
        }

        private static Vector3 SideAlong(int side) { return (side == 0 || side == 2) ? Vector3.right : Vector3.forward; }

        // ------------------------------------------------------------------ floors and ceilings for modules

        /// <summary>
        /// Paved floor over a local rectangle at height <paramref name="y"/> with its collider below. <paramref name="crack"/>
        /// 0..1: share of slabs that are sunk, tilted or broken into chips (ruin).
        /// </summary>
        private static void MiniFloor(MiniModule m, float x0, float z0, float x1, float z1, float y, Color32[] pal, float crack = 0.15f, float tile = 1.0f, bool collider = true, bool bedded = false, bool footed = false)
        {
            if (!mDry) m.paving.Add((x0, z0, x1, z1, y, bedded, footed));
            int nx = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / tile)), nz = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / tile));
            float sx = (x1 - x0) / nx, sz = (z1 - z0) / nz;
            for (int j = 0; j < nz; j++)
            {
                float off = (j % 2 == 1) ? sx * 0.5f : 0f;
                for (int i = 0; i < nx; i++)
                {
                    float a0 = x0 + i * sx + (i == 0 ? 0f : off), a1 = Mathf.Min(x1, x0 + (i + 1) * sx + off);
                    if (i == nx - 1) a1 = x1;
                    float b0 = z0 + j * sz, b1 = b0 + sz;
                    if (a1 - a0 < 0.05f) continue;
                    bool broken = rng.NextDouble() < crack;
                    float sink = broken ? R(0.015f, 0.06f) : 0f;
                    float t0 = broken ? R(-0.03f, 0.03f) : 0f, t1 = broken ? R(-0.03f, 0.03f) : 0f;
                    // Preserve the module's random sequence for chips, colours and subsequent props.
                    // In the raid every slab meets its own walk plane, including lowered pits and galleries.
                    if (miniRaidLook) sink = t0 = t1 = 0f;
                    Color32 col = Pick(pal);
                    if (broken) col = Shade(col, 0.82f);
                    Vector3 P(float x, float z, float dy) { return m.W(x, y + dy, z); }
                    Tile(m.g, P(a0, b0, -sink + t0), P(a1, b0, -sink + t1), P(a1, b1, -sink - t0), P(a0, b1, -sink - t1), Vector3.up, col,
                        Mathf.Min(0.035f, 0.2f * Mathf.Min(a1 - a0, sz)), R(0.008f, 0.03f));
                    if (broken && rng.NextDouble() < 0.25)
                        Chips(m.g, m.W(a0, y, b0), m.W(a1, y, b1), 2, pal);
                }
            }
            if (collider) m.Solid("Floor", new Vector3(x0, y - 0.4f, z0), new Vector3(x1, y, z1));
        }

        // Store the backing separately so it can be appended without changing existing render geometry or physics.
        private static void MiniPavingBacking(MiniModule m, float x0, float z0, float x1, float z1, float y, bool includeBed, bool includeFooting = true)
        {
            if (mDry) return;
            Vector3 a = m.W(x0, y - 0.1f, z0), b = m.W(x0, y - 0.1f, z1);
            Vector3 c = m.W(x1, y - 0.1f, z1), d = m.W(x1, y - 0.1f, z0);
            if (includeBed) m.pavingBacking.Add((a, b, c, d, Vector3.up));
            if (!includeFooting || y != 0f) return;

            // At the inner shell face, the wall foot or the end of the threshold meets the uneven pavement.
            Vector3 rise = Vector3.up * 0.1f;
            void Edge(Vector3 start, Vector3 end, Vector3 inward)
                => m.pavingBacking.Add((start, end, end + rise, start + rise, inward));
            if (x0 == -WallInner) Edge(a, b, Vector3.right);
            if (x1 == WallInner) Edge(c, d, Vector3.left);
            if (z0 == -WallInner) Edge(d, a, Vector3.forward);
            if (z1 == WallInner) Edge(b, c, Vector3.back);
        }

        /// <summary>
        /// Closes the paving of the whole module once it is laid (owner, 24 Dec 2026: "holes in the floor"). A sunk or
        /// tilted slab lies up to 9 cm below its neighbours; without a bed one sees past its edge out of the map. Paving
        /// without a bed gets one, and an edge that does not meet other paving of the same level gets a skirt from the bed
        /// up to the paving. The skirt leans 5 mm outwards, so it never shares a plane with a wall or a riser there.
        /// </summary>
        private static void BedPaving(MiniModule m)
        {
            const float bed = 0.1f, lean = 0.005f;
            float foot = Mathf.Min(0f, m.wallBottom);
            foreach (var p in m.paving)
            {
                if (!p.bedded)
                    m.pavingBacking.Add((m.W(p.x0, p.y - bed, p.z0), m.W(p.x0, p.y - bed, p.z1), m.W(p.x1, p.y - bed, p.z1), m.W(p.x1, p.y - bed, p.z0), Vector3.up));
                for (int side = 0; side < 4; side++)
                {
                    bool alongX = side == 0 || side == 2;
                    float at = side == 0 ? p.z0 : side == 1 ? p.x1 : side == 2 ? p.z1 : p.x0;
                    // the shell's wall goes on below the paving there, or the bed already has its footing
                    if (Mathf.Abs(Mathf.Abs(at) - WallInner) < 0.01f && (p.y > foot + 0.01f || (p.footed && p.y == 0f))) continue;
                    var open = new List<Vector2> { alongX ? new Vector2(p.x0, p.x1) : new Vector2(p.z0, p.z1) };
                    foreach (var q in m.paving)
                    {
                        if (Mathf.Abs(q.y - p.y) > 0.02f) continue;
                        float near = side == 0 ? q.z1 : side == 1 ? q.x0 : side == 2 ? q.z0 : q.x1;
                        float lo = alongX ? q.x0 : q.z0, hi = alongX ? q.x1 : q.z1;
                        if (Mathf.Abs(near - at) > 0.01f) continue;
                        var left = new List<Vector2>();
                        foreach (Vector2 s in open)
                        {
                            if (hi <= s.x || lo >= s.y) { left.Add(s); continue; }
                            if (lo - s.x > 0.01f) left.Add(new Vector2(s.x, lo));
                            if (s.y - hi > 0.01f) left.Add(new Vector2(hi, s.y));
                        }
                        open = left;
                    }
                    Vector3 n = SideOut(side);
                    foreach (Vector2 s in open)
                    {
                        Vector3 a = alongX ? m.W(s.x, p.y - bed, at) : m.W(at, p.y - bed, s.x), b = alongX ? m.W(s.y, p.y - bed, at) : m.W(at, p.y - bed, s.y);
                        Vector3 rise = Vector3.up * bed + n * lean;
                        m.pavingBacking.Add((a, b, b + rise, a + rise, -n));
                    }
                }
            }
        }

        /// <summary>Closes the bevel between a floor edge and the first tread under it: a strip 2 cm behind the riser, seen only through the joint. a..b runs along the edge at tread height.</summary>
        private static void StepJoint(MiniModule m, Vector3 a, Vector3 b, Vector3 facing)
        {
            if (mDry) return;
            Vector3 lo = -facing * 0.02f - Vector3.up * 0.1f, hi = -facing * 0.02f + Vector3.up * 0.05f;
            m.pavingBacking.Add((m.W(a + lo), m.W(b + lo), m.W(b + hi), m.W(a + hi), facing));
        }

        private static void MiniBeddedFloor(MiniModule m, float x0, float z0, float x1, float z1, float y,
            Color32[] pal, float crack, float tile = 1f, bool includeFooting = true)
        {
            MiniFloor(m, x0, z0, x1, z1, y, pal, crack, tile, bedded: true, footed: includeFooting);
            MiniPavingBacking(m, x0, z0, x1, z1, y, includeBed: true, includeFooting: includeFooting);
        }

        // The four runs of paving and their compacted bed use the same footprint and leave the centre open.
        // Keep the module's original lay order: the subsequent dressed stones draw from the same random sequence.
        private static void MiniBeddedHall(MiniModule m, float inner, bool longRunsAlongZ, float crack, float tile, bool collider)
        {
            (float x0, float z0, float x1, float z1) Run(float x0, float z0, float x1, float z1)
                => longRunsAlongZ ? (x0, z0, x1, z1) : (z0, x0, z1, x1);
            var runs = new[]
            {
                Run(-WallInner, -WallInner, -inner, WallInner), Run(inner, -WallInner, WallInner, WallInner),
                Run(-inner, -WallInner, inner, -inner), Run(-inner, inner, inner, WallInner)
            };
            const float bed = -0.10f; // the deepest tilted slab can reach -0.09 m
            foreach (var r in runs)
                m.g.Quad(m.W(r.x0, bed, r.z0), m.W(r.x0, bed, r.z1), m.W(r.x1, bed, r.z1),
                    m.W(r.x1, bed, r.z0), Vector3.up, C(62, 60, 55));
            foreach (var r in runs)
            {
                MiniFloor(m, r.x0, r.z0, r.x1, r.z1, 0f, Floor, crack, tile, collider, bedded: true, footed: true);
                MiniPavingBacking(m, r.x0, r.z0, r.x1, r.z1, 0f, includeBed: false);
            }
        }

        /// <summary>Flat ceiling of dressed stone facing down at height <paramref name="y"/>.</summary>
        private static void MiniCeiling(MiniModule m, float x0, float z0, float x1, float z1, float y, float tile = 1.3f)
        {
            Skin(m.g, m.W(x0, y, z1), Vector3.right, Vector3.back, Vector3.down, x1 - x0, z1 - z0, tile, tile * 0.8f, Web);
        }

        // ------------------------------------------------------------------ ruin helpers

        /// <summary>A rotated chamfered block (rubble, fallen ashlar, broken slab).</summary>
        private static void Block(Geo g, Vector3 centre, Vector3 size, Quaternion q, Color32 col, float bevel = 0.03f)
        {
            Vector3 h = size * 0.5f;
            Vector3 P(float x, float y, float z) { return centre + q * new Vector3(x * h.x, y * h.y, z * h.z); }
            Hexa(g, new[] { P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1) }, col, bevel);
        }

        /// <summary>Builds pieces added after the module's first design with their own random numbers, so the builder's
        /// generator, and every module built after this one, keeps its old sequence.</summary>
        private static void MiniOwnRandom(int seed, System.Action build)
        {
            System.Random saved = rng;
            rng = new System.Random(seed);
            try { build(); }
            finally { rng = saved; }
        }

        private static Quaternion Tumble(float maxTilt) { return Quaternion.Euler(R(-maxTilt, maxTilt), R(0f, 360f), R(-maxTilt, maxTilt)); }

        /// <summary>
        /// A heap of fallen stone on the floor at <paramref name="c"/> (world): a cone of tumbled blocks, larger at the
        /// bottom. Visual only; add a collider for heaps taller than 0.25 m where they should block.
        /// </summary>
        private static void Rubble(Geo g, Vector3 c, float radius, float height, int stones, Color32[] pal)
        {
            for (int i = 0; i < stones; i++)
            {
                float t = (float)i / Mathf.Max(1, stones - 1);
                float r = radius * Mathf.Sqrt((float)rng.NextDouble()) * (1f - 0.55f * t);
                float ang = R(0f, Mathf.PI * 2f);
                float s = Mathf.Lerp(0.55f, 0.2f, t) * R(0.7f, 1.25f) * Mathf.Clamp(radius / 1.2f, 0.5f, 1.4f);
                float y = Mathf.Max(0f, height * (1f - r / Mathf.Max(0.01f, radius)) * Mathf.Lerp(0.2f, 1f, t)) - s * 0.15f;
                Vector3 p = c + new Vector3(Mathf.Cos(ang) * r, y + s * 0.3f, Mathf.Sin(ang) * r);
                Block(g, p, new Vector3(s * R(0.9f, 1.7f), s * R(0.5f, 0.9f), s * R(0.8f, 1.3f)), Tumble(28f), Shade(Pick(pal), R(0.82f, 1.05f)), 0.03f);
            }
        }

        /// <summary>Small flat stone chips scattered over a world box at its min y. Visual only.</summary>
        private static void Chips(Geo g, Vector3 min, Vector3 max, int count, Color32[] pal)
        {
            for (int i = 0; i < count; i++)
            {
                float s = R(0.07f, 0.2f);
                Vector3 p = new Vector3(R(min.x, max.x), min.y + s * 0.2f, R(min.z, max.z));
                Block(g, p, new Vector3(s * R(1f, 1.8f), s * 0.45f, s), Tumble(12f), Shade(Pick(pal), R(0.78f, 1f)), 0f); // unchamfered: 12 triangles
            }
        }

        /// <summary>Column drums lying on the floor from <paramref name="start"/> along <paramref name="dir"/> (world), scattered a little.</summary>
        private static void FallenDrums(Geo g, Vector3 start, Vector3 dir, float radius, float drumLength, int drums, Color32[] pal)
        {
            dir.y = 0f; dir.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            Vector3 p = start;
            for (int i = 0; i < drums; i++)
            {
                Vector3 d = Quaternion.Euler(0, R(-14f, 14f), 0) * dir;
                Vector3 a = p + side * R(-0.12f, 0.12f) + Vector3.up * radius, b = a + d * drumLength * R(0.85f, 1.05f);
                Limb(g, a, b, radius, radius * R(0.95f, 1f), Pick(pal), 0.03f);
                p += dir * (drumLength + R(0.05f, 0.35f));
            }
        }

        /// <summary>Broken column stump (square-section shaft) with chips on its top and drums at its foot.</summary>
        private static void BrokenShaft(Geo g, Vector3 baseWorld, float radius, float height, Color32[] pal)
        {
            Limb(g, baseWorld, baseWorld + Vector3.up * height, radius, radius * 0.94f, Pick(pal), 0.03f);
            Block(g, baseWorld + Vector3.up * (height + 0.06f), new Vector3(radius * 1.4f, 0.14f, radius * 1.2f), Tumble(18f), Shade(Pick(pal), 0.9f));
            Chips(g, baseWorld + new Vector3(-radius * 2.5f, 0, -radius * 2.5f), baseWorld + new Vector3(radius * 2.5f, 0, radius * 2.5f), 5, pal);
        }

        // ------------------------------------------------------------------ the perimeter shell

        // Raised, room-facing relief on the crown, clear of the leaf and both landing lanes.
        private static void PortalBadge(MiniModule m, Vector3 origin, Vector3 into)
        {
            Quaternion turn=Quaternion.LookRotation(into);
            void Bar(float x,float y,float w,float h,float roll,Color32 col,float depth=.179f) =>
                Block(m.g, origin+turn*V3(x,2.88f+y,depth),V3(w,h,.026f),
                    turn*Quaternion.Euler(0,0,roll),col,.004f);
            var brass=C(192,139,68);
            Bar(0,0,.49f,.42f,0,C(76,51,36),.145f);
            Block(m.g,origin+turn*V3(0,2.88f,.055f),V3(.41f,.34f,.18f),turn,Ashlar[0],.014f);
            switch (m.id)
            {
                case "Chapel":
                    Bar(0,0,.06f,.34f,0,brass);
                    Bar(0,.045f,.27f,.05f,0,brass,.197f);
                    break;
                case "Library":
                    for (int i=-1;i<=1;i++) Bar(i*.103f,-.02f,.072f,.24f+i*.054f,i==1?12:0,C(199,159,99));
                    break;
                case "Prison":
                    for (int i=-2;i<=2;i++) Bar(i*.077f,0,.027f,.32f,0,brass);
                    Bar(0,.06f,.38f,.04f,0,brass,.2f);
                    break;
                case "Vault":
                    for (int i=-1;i<=1;i++) Bar(i*.116f,0,.072f,i==0 ? .30f : .205f,-i*14,brass);
                    Bar(0,-.116f,.39f,.045f,0,brass,.201f);
                    break;
                case "PitHall":
                    Bar(0,0,.36f,.044f,42,brass);
                    Bar(0,0,.36f,.044f,-42,brass,.198f);
                    break;
                case "Cemetery":
                    Bar(0,0,.21f,.27f,0,C(155,146,122));
                    Bar(0,.133f,.145f,.145f,45,C(155,146,122),.185f);
                    break;
                default:
                    Bar(0,0,.22f,.22f,45,brass);
                    Bar(0,0,.118f,.118f,45,C(96,42,30),.202f);
                    break;
            }
        }

        private static void Shell(MiniModule m)
        {
            Geo g = m.g;
            float bottom = Mathf.Min(0f, m.wallBottom);
            for (int side = 0; side < 4; side++)
            {
                Vector3 n = SideOut(side), a = SideAlong(side), up = Vector3.up;
                // o: inner wall face, start corner, on the entry plane. A pit below the entry plane gets a plain band.
                Vector3 o = m.c + n * WallInner - a * WallInner;
                if (bottom < -0.01f) Skin(g, o + up * bottom, a, up, -n, WallInner * 2f, -bottom, 1.1f, 0.55f, Ashlar);
                var arches = new List<Arch>();
                for (int k = 0; k < 2; k++)
                    if (m.At(side, k) != Socket.Wall)
                        arches.Add(new Arch(WallInner + (k == 0 ? -SocketOffset : SocketOffset), DoorHalf, DoorSpring));
                void WallCourses() => Skin(g, o, a, up, -n, WallInner * 2f, m.wallHeight, 1.1f, .55f, Ashlar, arches.ToArray());
                if (miniRaidLook && arches.Count > 0 && !mDry)
                {
                    MDryRun(WallCourses);
                    GateWall(m,side,o,a,-n);
                }
                else WallCourses();

                // plinth course along the foot of the wall (on the entry plane), interrupted at doorways; it stops
                // 0.14 m short of the corners so the plinths of two sides never overlap
                if (m.plinth)
                {
                    float u = 0.14f, full = WallInner * 2f - 0.14f;
                    var gaps = new List<Vector2>();
                    foreach (Arch ar in arches) gaps.Add(new Vector2(ar.uc - DoorHalf - 0.05f, ar.uc + DoorHalf + 0.05f));
                    gaps.Add(new Vector2(full, full));
                    foreach (Vector2 gap in gaps)
                    {
                        float end = Mathf.Min(gap.x, full);
                        if (end - u > 0.2f)
                        {
                            Vector3 A = o + a * u, B = o + a * end - n * 0.14f;
                            Box(g, Vector3.Min(A, B), Vector3.Max(A, B) + up * 0.3f, Pick(Trim), 0.03f);
                        }
                        u = Mathf.Max(u, gap.y);
                    }
                }

                // colliders: wall spans between open doorways, the full wall where a doorway is collapsed
                float s0 = -WallInner - 0.5f;
                var cuts = new List<float>();
                for (int k = 0; k < 2; k++) if (m.At(side, k) == Socket.Open) cuts.Add(k == 0 ? -SocketOffset : SocketOffset);
                cuts.Add(WallInner + 0.5f + DoorHalf);
                foreach (float cut in cuts)
                {
                    float s1 = cut - DoorHalf;
                    if (s1 - s0 > 0.01f) AddSolid(m.id + "_Wall", m.c + n * WallInner + a * s0 + up * bottom, m.c + n * ModuleHalf + a * s1 + up * m.wallHeight);
                    if (cut < WallInner)
                    {
                        // over the doorway: the wall above the arch head, and the threshold floor in the doorway
                        AddSolid(m.id + "_Lintel", m.c + n * WallInner + a * (cut - DoorHalf) + up * (DoorSpring + DoorHalf), m.c + n * ModuleHalf + a * (cut + DoorHalf) + up * m.wallHeight);
                        AddSolid(m.id + "_Threshold", m.c + n * WallInner + a * (cut - DoorHalf) + up * -0.4f, m.c + n * ModuleHalf + a * (cut + DoorHalf));
                    }
                    s0 = cut + DoorHalf;
                }

                for (int k = 0; k < 2; k++)
                {
                    Socket st = m.At(side, k);
                    if (st == Socket.Wall) continue;
                    float along = k == 0 ? -SocketOffset : SocketOffset;
                    var arch = new Arch(WallInner + along, DoorHalf, DoorSpring);
                    void OriginalArch()
                    {
                        Ring(g, o, a, up, -n, arch, Trim, .34f, .06f, 9);
                        Reveal(g, o, a, up, -n, arch, ModuleHalf - WallInner, Trim, true, 9);
                    }
                    Vector3 sc = m.c + a * along;
                    if (miniRaidLook && st == Socket.Open && !mDry)
                    {
                        MDryRun(OriginalArch);
                        GateSurround(m,sc+n*WallInner,a,-n);
                    }
                    else OriginalArch();
                    if (st == Socket.Open)
                    {
                        if (miniRaidLook) PortalBadge(m, sc+n*(WallInner-.095f)+up*.044f, -n);
                        // (the dim warm doorway fill is added by MiniMapAssembler, only where the doorway stays passable)
                        // threshold slab through the wall: 2 m x 0.5 m at the entry plane
                        float mouth = miniRaidLook ? GateMouth : DoorHalf;
                        float seam = miniRaidLook ? 1.022f : DoorHalf;
                        Vector3 t0 = sc + n * WallInner - a * mouth, t1 = sc + n * ModuleHalf + a * seam;
                        Tile(g, t0, t0 + a * mouth * 2f, t1, t1 - a * seam * 2f, up, Pick(Trim), .03f, .015f);
                    }
                    else
                    {
                        // collapsed: the doorway is stopped with fallen masonry and a heap spills into the room
                        for (float y = 0.12f; y < DoorSpring + DoorHalf - 0.1f; y += R(0.3f, 0.45f))
                            for (float s = -DoorHalf + 0.18f; s < DoorHalf; s += R(0.35f, 0.55f))
                            {
                                float lim = y > DoorSpring ? Mathf.Sqrt(Mathf.Max(0f, DoorHalf * DoorHalf - (y - DoorSpring) * (y - DoorSpring))) - 0.15f : DoorHalf - 0.15f;
                                if (Mathf.Abs(s) > lim) continue;
                                Block(g, sc + n * R(15.62f, 15.85f) + a * s + up * y, new Vector3(R(0.3f, 0.5f), R(0.22f, 0.36f), R(0.3f, 0.42f)), Tumble(20f), Shade(Pick(Ashlar), R(0.75f, 0.95f)));
                            }
                        Rubble(g, sc + n * (WallInner - 0.9f), 1.7f, 1.5f, 30, Ashlar);
                        AddSolid(m.id + "_Rubble", sc + n * (WallInner - 1.6f) - a * 1.4f, sc + n * WallInner + a * 1.4f + up * 0.9f);
                    }
                }

                // wall top: a cap course, broken by the module's ruin share, and stones fallen at the foot
                if (m.wallCap)
                {
                    // the south and north caps run over the corner squares, the east and west caps stop at them
                    float top = m.wallHeight, reach = (side == 0 || side == 2) ? ModuleHalf : WallInner;
                    for (float s = -reach; s < reach - 0.05f;)
                    {
                        float len = Mathf.Min(R(0.7f, 1.3f), reach - s);
                        bool gone = rng.NextDouble() < m.ruin * 0.6f;
                        if (!gone)
                        {
                            float h = 0.22f + (rng.NextDouble() < m.ruin ? R(0f, 0.5f) : 0f);
                            Vector3 lo = m.c + n * WallInner + a * s + up * top, hi = m.c + n * ModuleHalf + a * (s + len) + up * (top + h);
                            Box(g, Vector3.Min(lo, hi), Vector3.Max(lo, hi), Pick(Trim), 0.025f);
                        }
                        s += len;
                    }
                }
                int fallen = m.footRubble ? Mathf.RoundToInt(m.ruin * 6f) : 0;
                for (int i = 0; i < fallen; i++)
                {
                    float s = R(-WallInner + 1.5f, WallInner - 1.5f);
                    bool nearDoor = false;
                    for (int k = 0; k < 2; k++) if (Mathf.Abs(s - (k == 0 ? -SocketOffset : SocketOffset)) < 2.6f) nearDoor = true;
                    if (nearDoor) continue;
                    Rubble(g, m.c + n * (WallInner - R(0.5f, 1.1f)) + a * s, R(0.6f, 1.1f), R(0.25f, 0.55f), 12, Ashlar);
                }
            }
            BedPaving(m);
            foreach (var face in m.pavingBacking)
                g.Quad(face.a, face.b, face.c, face.d, face.facing, C(62, 60, 55));
        }
    }
}
