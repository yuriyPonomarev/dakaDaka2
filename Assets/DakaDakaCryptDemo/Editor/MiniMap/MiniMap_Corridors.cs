using System.Collections.Generic;
using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // ===================================================================================================================
        // Corridors module: ruined crossroads (reference CorridorCrypt door walls and stair plinths, FourWayConnect bridge over
        // a sunk centre, CrossRoad ruined columns).
        //
        // Plan (local metres, centre 0,0):
        //  - Central chamber x,z in [-10,10], floor sunk to y = -1.6, flat ribbed ceiling at 5.9 with a crack along z at x = 0.
        //  - Four vaulted corridors 4 m wide at y = 0 run from the chamber walls (|x| or |z| = 10) to the shell (15.5):
        //    W z-8, E z-8, E z+8, N x+8. Their outer walls are flush with the chamber walls, so each mouth is a corner.
        //  - Landings (y = 0 plinths): W x[-10,-7] z[-10,-6], SE x[7,10] z[-10,-6], NE x[6,10] z[6,10]; 7 steps of 0.2 / 0.3 m
        //    lead down from each to the chamber floor (an 8th riser to the floor).
        //  - Bridge at y = 0 along the south wall, x[-7,7] z[-10,-7], on three piers (the east one broken).
        //  - Collapsed sockets (W z+8, N x-8): the chamber arches are stopped with fallen masonry and one heap in the NW corner.
        //  - Everything else is solid masonry (coarse colliders CorMass).
        // ===================================================================================================================
        private const float CorHalf = 10f, CorFloor = -1.6f, CorCeil = 7.5f, CorSpring = 2.5f, CorRise = 2f;

        /// <summary>Corridors module: sunk crossing chamber, four vaulted corridors, bridge, ruined columns and collapses.</summary>
        private static void MM_Corridors(MiniModule m)
        {
            m.wallHeight = 7.5f;
            m.ruin = 0.5f;
            m.wallCap = false;
            m.footRubble = false;

            CorMass(m);
            CorChamber(m);
            CorLandings(m);
            CorBridge(m);
            CorLower(m);
            CorUpper(m);
            CorChamberRuin(m);
            MiniOwnRandom(8435,()=>KitStatue(m,V3(-9.24f,-1.6f,2.7f),90,.93f));

            CorCorridor(m, 3, 0, 2.3f, 4.1f, false, false);   // W z-8: vault collapsed over a heap on the south side
            CorCorridor(m, 1, 0, 3.0f, 4.8f, true, false);    // E z-8: vault collapsed, heap on the north side
            CorCorridor(m, 1, 1, 0f, 0f, false, true);        // E z+8: intact vault, treasure alcove in its north wall
            CorCorridor(m, 2, 1, 1.9f, 3.7f, false, false);   // N x+8: vault collapsed, heap on the west side

            m.Post(V3(-2.4f, CorFloor, 3.4f), 180f, "ChamberA");
            m.Post(V3(3.4f, CorFloor, -0.9f), 90f, "ChamberB");
            m.Post(V3(-11.5f, 0f, -7.4f), 270f, "Corridor");
            m.Chest(V3(13f, 0f, 11f));

            CorDetails(m);
        }

        // ------------------------------------------------------------------ helpers

        private static void CorSk(MiniModule m, Vector3 o, Vector3 U, Vector3 V, Vector3 N, float w, float h, float tw, float th, Color32[] pal, Arch[] arches = null)
        {
            Skin(m.g, m.W(o), U, V, N, w, h, tw, th, pal, arches);
        }

        // The north passage's blind niche uses two independent courses. Give both sides of their
        // crease the same endpoints while keeping the wall and seat normals and stone colours separate.
        private static void CorJoinNicheSeat(Geo g, Vector3 rim, int wallStart, int seatStart)
        {
            var edges = new List<(List<int> indices, int at, int a, int b, int c)>();
            var knots = new SortedSet<float>();
            bool OnRim(Vector3 p) => p.x == rim.x && p.y == rim.y;

            void Collect(List<int> indices, int start)
            {
                for (int i = start; i < indices.Count; i += 3)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        int a = indices[i + j], b = indices[i + (j + 1) % 3];
                        if (!OnRim(g.v[a]) || !OnRim(g.v[b])) continue;
                        edges.Add((indices, i, a, b, indices[i + (j + 2) % 3]));
                        knots.Add(g.v[a].z);
                        knots.Add(g.v[b].z);
                        break;
                    }
                }
            }

            Collect(g.tm[RaidWall], wallStart);
            Collect(g.tm[RaidFloor], seatStart);
            foreach (var edge in edges)
            {
                float za = g.v[edge.a].z, zb = g.v[edge.b].z;
                int a = edge.a;
                int next = edge.at;
                foreach (float z in za < zb ? (IEnumerable<float>)knots : knots.Reverse())
                {
                    if (z <= Mathf.Min(za, zb) || z >= Mathf.Max(za, zb)) continue;
                    int cut = g.v.Count;
                    g.v.Add(new Vector3(rim.x, rim.y, z));
                    // Geo.Tri emits a flat colour, a constant UV mark and one normal across this tile.
                    g.n.Add(g.n[edge.a]);
                    g.c.Add(g.c[edge.a]);
                    g.uv.Add(g.uv[edge.a]);
                    edge.indices[next] = a;
                    edge.indices[next + 1] = cut;
                    edge.indices[next + 2] = edge.c;
                    next = edge.indices.Count;
                    edge.indices.Add(cut);
                    edge.indices.Add(edge.b);
                    edge.indices.Add(edge.c);
                    a = cut;
                }
            }
        }

        // The leak under the broken north vault wets the existing pavers in the raid and masonry study.
        private static bool CorDampPaving(int side, int k) => side == 2 && k == 1 && (miniRaidLook || masonryWallsOnly);

        private static void CorMarkDampStone(Geo g, int first, Vector3 centre)
        {
            const float radiusX = 0.6f, radiusZ = 0.5f;
            for (int i = first; i < g.v.Count; i += 3)
            {
                if (g.n[i].y < 0.8f) continue;
                Vector3 lo = Vector3.Min(g.v[i], Vector3.Min(g.v[i + 1], g.v[i + 2]));
                Vector3 hi = Vector3.Max(g.v[i], Vector3.Max(g.v[i + 1], g.v[i + 2]));
                if (lo.x > centre.x + radiusX || hi.x < centre.x - radiusX ||
                    lo.z > centre.z + radiusZ || hi.z < centre.z - radiusZ) continue;
                for (int j = i; j < i + 3; j++)
                {
                    Vector3 delta = g.v[j] - centre;
                    // Alpha byte 1 still rounds to the study's stone kind (0). UV0 locates the damp footprint.
                    Color32 tint = g.c[j];
                    tint.a = 1;
                    g.c[j] = tint;
                    g.uv[j] = new Vector2(16f + delta.x / radiusX, 16f + delta.z / radiusZ);
                }
            }
        }

        /// <summary>Solid masonry everywhere that is not chamber, corridor or alcove (coarse colliders, local coordinates).</summary>
        private static void CorMass(MiniModule m)
        {
            float lo = -5.2f, hi = 8.5f, e = WallInner;
            m.Solid("MassS", V3(-e, lo, -e), V3(e, hi, -CorHalf));
            m.Solid("MassW", V3(-e, lo, -6f), V3(-CorHalf, hi, e));
            m.Solid("MassN", V3(-CorHalf, lo, CorHalf), V3(6f, hi, e));
            m.Solid("MassE", V3(CorHalf, lo, -6f), V3(e, hi, 6f));
            m.Solid("MassNE1", V3(CorHalf, lo, CorHalf), V3(11.7f, hi, e));
            m.Solid("MassNE2", V3(14.3f, lo, CorHalf), V3(e, hi, e));
            m.Solid("MassNE3", V3(11.7f, lo, 12f), V3(14.3f, hi, e));
        }

        /// <summary>Tall wall pilaster: base, shaft, capital. Absolute y from <paramref name="y0"/> to <paramref name="top"/>.</summary>
        private static void CorPilaster(MiniModule m, Vector3 ow, Vector3 U, Vector3 N, float u, float y0, float top, float hw, float depth)
        {
            void Seg(float ya, float yb, float grow, Color32 col)
            {
                Vector3 p0 = ow + U * (u - hw - grow) - N * 0.05f, p1 = ow + U * (u + hw + grow) + N * (depth + grow);
                Vector3 mn = Vector3.Min(p0, p1), mx = Vector3.Max(p0, p1);
                mn.y = ya; mx.y = yb;
                Box(m.g, m.W(mn), m.W(mx), col, 0.02f);
            }
            Seg(y0, y0 + 0.3f, 0.06f, Pick(Trim));
            Seg(y0 + 0.3f, top - 0.3f, 0f, Pick(Ashlar));
            Seg(top - 0.3f, top, 0.06f, Pick(Trim));
        }

        // ------------------------------------------------------------------ the chamber

        private static void CorChamber(MiniModule m)
        {
            Vector3 up = Vector3.up;
            MiniBeddedFloor(m, -7f, -10f, 7f, -6f, CorFloor, Floor, 0.35f);
            // Return the west end paver's bed into the solid south wall behind its lowest stone course.
            if (!mDry)
            {
                Vector3 a = m.W(-7f, CorFloor - 0.1f, -CorHalf), b = m.W(-6f, CorFloor - 0.1f, -CorHalf);
                Vector3 returnToWall = new Vector3(0f, 0.2f, -0.2f);
                m.pavingBacking.Add((a, b, b + returnToWall, a + returnToWall, Vector3.up + Vector3.forward));
            }
            MiniBeddedFloor(m, -10f, -6f, -0.9f, 6f, CorFloor, Floor, 0.35f);
            MiniBeddedFloor(m, 1.1f, -6f, 10f, 6f, CorFloor, Floor, 0.35f);
            MiniBeddedFloor(m, -0.9f, -1.875f, 1.1f, 6f, CorFloor, Floor, 0.35f);
            MiniBeddedFloor(m, -0.9f, -6f, 1.1f, -5.625f, CorFloor, Floor, 0.35f);   // the opening to the undercroft stair lies between
            MiniBeddedFloor(m, -10f, 6f, 6f, 10f, CorFloor, Floor, 0.35f);

            // walls: a plain band below the entry plane, then the wall with a round-arched mouth for every open or collapsed socket
            for (int side = 0; side < 4; side++)
            {
                Vector3 n = SideOut(side), a = SideAlong(side);
                Vector3 o = n * CorHalf - a * CorHalf;
                var arches = new List<Arch>();
                for (int k = 0; k < 2; k++)
                    if (m.At(side, k) != Socket.Wall)
                        arches.Add(new Arch(CorHalf + (k == 0 ? -SocketOffset : SocketOffset), 2f, CorSpring));
                CorSk(m, o + up * CorFloor, a, up, -n, 20f, -CorFloor, 1.1f, 0.55f, Ashlar);
                CorSk(m, o, a, up, -n, 20f, CorCeil, 1.1f, 0.55f, Ashlar, arches.ToArray());
                foreach (Arch ar in arches)
                    Ring(m.g, m.W(o), a, up, -n, ar, Trim, 0.34f, 0.06f, 9);

                // pilasters between the mouths (the south wall carries the bridge instead)
                if (side != 0 && side != 2)
                    foreach (float u in new[] { 7.5f, 12.5f })
                    {
                        bool broken = rng.NextDouble() < 0.4;
                        float top = broken ? R(3.2f, 6.2f) : CorCeil - 0.4f;
                        CorPilaster(m, o + a * 0f, a, -n, u, CorFloor, top, 0.35f, 0.4f);
                        Vector3 c = o + a * u;
                        Vector3 mn = V3(Mathf.Min(c.x, c.x - n.x * 0.5f) - 0.4f * Mathf.Abs(a.x), CorFloor, Mathf.Min(c.z, c.z - n.z * 0.5f) - 0.4f * Mathf.Abs(a.z));
                        Vector3 mx = V3(Mathf.Max(c.x, c.x - n.x * 0.5f) + 0.4f * Mathf.Abs(a.x), top, Mathf.Max(c.z, c.z - n.z * 0.5f) + 0.4f * Mathf.Abs(a.z));
                        m.Solid("Pilaster", mn, mx);
                        if (broken) Chips(m.g, m.W(c.x - 0.8f, CorFloor, c.z - 0.8f), m.W(c.x + 0.8f, CorFloor, c.z + 0.8f), 4, Ashlar);
                    }
            }

            // flat ceiling with a crack along z at x = 0 (the cool light comes down it), and ribs across
            MiniCeiling(m, -10f, -10f, -0.4f, 10f, CorCeil);
            MiniCeiling(m, 0.4f, -10f, 10f, 10f, CorCeil);
            MiniCeiling(m, -0.4f, -10f, 0.4f, -3f, CorCeil);
            MiniCeiling(m, -0.4f, 3f, 0.4f, 10f, CorCeil);
            for (int dir = 0; dir < 2; dir++)
                foreach (float c in new[] { -5f, 5f })
                    for (int j = 0; j < 5; j++)
                    {
                        if (rng.NextDouble() < 0.2) continue;
                        float t0 = -10f + 4f * j + 0.03f, t1 = t0 + 3.94f;
                        float w = dir == 0 ? 0.25f : 0.3f, y0 = dir == 0 ? CorCeil - 0.42f : CorCeil - 0.58f;
                        Vector3 mn = dir == 0 ? V3(t0, y0, c - w) : V3(c - w, y0, t0);
                        Vector3 mx = dir == 0 ? V3(t1, CorCeil + 0.02f, c + w) : V3(c + w, CorCeil + 0.02f, t1);
                        Box(m.g, m.W(mn), m.W(mx), Pick(Trim), 0.02f);
                    }
        }

        /// <summary>The three entry landings (y = 0 plinths in the chamber corners), their faces and the stairs down.</summary>
        private static void CorLandings(MiniModule m)
        {
            Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
            CorPlinth(m, -10f, -10f, -7f, -5.875f);
            CorPlinth(m, 7f, -10f, 10f, -5.875f);
            CorPlinth(m, 5.875f, 6f, 10f, 10f);

            CorSk(m, V3(-7f, CorFloor, -10f), Z, Y, X, 4.125f, -CorFloor, 1.1f, 0.53f, Ashlar);
            CorSk(m, V3(-10f, -0.2f, -5.875f), X, Y, Z, 3f, 0.2f, 1.1f, 0.2f, Trim);
            CorSk(m, V3(7f, CorFloor, -10f), Z, Y, -X, 4.125f, -CorFloor, 1.1f, 0.53f, Ashlar);
            CorSk(m, V3(7f, -0.2f, -5.875f), X, Y, Z, 3f, 0.2f, 1.1f, 0.2f, Trim);
            CorSk(m, V3(5.875f, CorFloor, 6f), X, Y, -Z, 4.125f, -CorFloor, 1.1f, 0.53f, Ashlar);
            CorSk(m, V3(5.875f, -0.2f, 6f), Z, Y, -X, 4f, 0.2f, 1.1f, 0.2f, Trim);

            StepJoint(m, V3(-10f, -0.2f, -5.875f), V3(-7f, -0.2f, -5.875f), Z);
            StepJoint(m, V3(7f, -0.2f, -5.875f), V3(10f, -0.2f, -5.875f), Z);
            StepJoint(m, V3(5.875f, -0.2f, 6f), V3(5.875f, -0.2f, 10f), -X);
            CorStairs(m, V3(-8.5f, 0f, -5.875f), Z, 3f);
            CorStairs(m, V3(8.5f, 0f, -5.875f), Z, 3f);
            CorStairs(m, V3(5.875f, 0f, 8f), -X, 4f);
        }

        private static void CorPlinth(MiniModule m, float x0, float z0, float x1, float z1)
        {
            MiniFloor(m, x0, z0, x1, z1, 0f, Floor, 0.25f, 1f, false);
            m.Solid("Landing", V3(x0, CorFloor, z0), V3(x1, 0f, z1));
        }

        /// <summary>Seven steps (rise 0.2, tread 0.25, edges at .125/.375/.625/.875) from the front edge of a landing at y = 0; the chamber floor is the eighth riser.</summary>
        private static void CorStairs(MiniModule m, Vector3 edge, Vector3 dir, float width)
        {
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            for (int i = 1; i <= 7; i++)
            {
                float top = -0.2f * i;
                Vector3 p0 = edge + dir * (0.25f * (i - 1)) - side * (width * 0.5f);
                Vector3 p1 = edge + dir * (0.25f * i) + side * (width * 0.5f);
                Vector3 mn = Vector3.Min(p0, p1), mx = Vector3.Max(p0, p1);
                mn.y = CorFloor; mx.y = top;
                MasonStep(m.g, m.W(mn), m.W(mx), Pick(i % 2 == 0 ? Trim : Ashlar), 0.015f);
                m.Solid("Step", mn, mx);
            }
        }

        // ------------------------------------------------------------------ the bridge

        private static void CorBridge(MiniModule m)
        {
            // deck: five slabs, paving on top, along the south wall (the wall is its south edge)
            for (int i = 0; i < 5; i++)
            {
                float x0 = -7f + i * 2.8f;
                Box(m.g, m.W(x0 + 0.02f, -0.55f, -9.98f), m.W(x0 + 2.78f, -0.02f, -7f), Pick(Ashlar), 0.03f);
            }
            MiniFloor(m, -7f, -10f, 7f, -7f, 0f, Floor, 0.3f, 1f, false);
            m.Solid("Bridge", V3(-7f, -0.55f, -10f), V3(7f, 0f, -7f));

            // piers down to the chamber floor; the east one is broken off low
            float[] px = { -3.5f, 0f, 3.5f };
            for (int i = 0; i < 3; i++)
            {
                float cx = px[i];
                bool broken = i == 2;
                float top = broken ? CorFloor + 0.9f : -0.57f;
                int courses = Mathf.Max(1, Mathf.RoundToInt((top - CorFloor) / 0.5f));
                float ch = (top - CorFloor) / courses;
                for (int c = 0; c < courses; c++)
                {
                    float y0 = CorFloor + c * ch, y1 = y0 + ch;
                    bool cap = !broken && c == courses - 1;
                    float g = cap ? 0.06f : 0f;
                    Box(m.g, m.W(cx - 0.62f - g + R(-0.02f, 0.02f), y0, -9.9f - g), m.W(cx + 0.62f + g + R(-0.02f, 0.02f), y1, -7.1f + g), cap ? Pick(Trim) : Pick(Ashlar), 0.025f);
                }
                m.Solid("Pier", V3(cx - 0.62f, CorFloor, -9.9f), V3(cx + 0.62f, top, -7.1f));
                if (broken)
                {
                    Block(m.g, m.W(cx + 0.1f, top + 0.12f, -8.5f), V3(1.0f, 0.25f, 1.7f), Tumble(14f), Pick(Ashlar), 0.02f);
                    Chips(m.g, m.W(cx - 1f, CorFloor, -9.8f), m.W(cx + 1f, CorFloor, -6.5f), 6, Ashlar);
                }
            }

            // north parapet with gaps and low broken stretches
            float x = -7f;
            while (x < 6.9f)
            {
                float x1 = Mathf.Min(7f, x + R(1.0f, 1.8f));
                float roll = (float)rng.NextDouble();
                if (roll < 0.22f) { x = x1 + R(0.6f, 1.0f); continue; }
                float h = roll < 0.5f ? R(0.3f, 0.6f) : 0.9f;
                Box(m.g, m.W(x, 0f, -7.3f), m.W(x1, h, -7.0f), Pick(Trim), 0.02f);
                if (h > 0.8f) m.Solid("Parapet", V3(x, 0f, -7.3f), V3(x1, h, -7.0f));
                x = x1 + 0.02f;
            }
        }

        // ------------------------------------------------------------------ ruin in the chamber

        private static void CorPillar(MiniModule m, float x, float z, float h, bool intact)
        {
            float r = 0.42f;
            if (miniRaidLook && intact)
            {
                var trim = Pick(Trim);
                var stone = Pick(Ashlar);
                for (int i = 0; i < 5; i++) Pick(Trim); // four original bands and cap
                StonePier(m.g, m.W(x, CorFloor, z), CorCeil - CorFloor, .62f, .62f, stone, trim, false);
                m.Solid("Pillar", V3(x - .5f, CorFloor, z - .5f), V3(x + .5f, CorCeil, z + .5f));
                return;
            }
            Box(m.g, m.W(x - 0.62f, CorFloor, z - 0.62f), m.W(x + 0.62f, CorFloor + 0.4f, z + 0.62f), Pick(Trim), 0.03f);
            if (intact)
            {
                float yTop = CorCeil - 0.35f;
                Limb(m.g, m.W(x, CorFloor + 0.4f, z), m.W(x, yTop, z), r, r * 0.95f, Pick(Ashlar), 0.03f);
                foreach (float by in new[] { 1.4f, 3.2f, 5.0f, 6.6f })
                    Box(m.g, m.W(x - r - 0.06f, CorFloor + by, z - r - 0.06f), m.W(x + r + 0.06f, CorFloor + by + 0.16f, z + r + 0.06f), Pick(Trim), 0.02f);
                Box(m.g, m.W(x - 0.62f, yTop, z - 0.62f), m.W(x + 0.62f, CorCeil, z + 0.62f), Pick(Trim), 0.03f);
                m.Solid("Pillar", V3(x - 0.5f, CorFloor, z - 0.5f), V3(x + 0.5f, CorCeil, z + 0.5f));
            }
            else
            {
                BrokenShaft(m.g, m.W(x, CorFloor + 0.4f, z), r, h, Ashlar);
                m.Solid("Stump", V3(x - 0.5f, CorFloor, z - 0.5f), V3(x + 0.5f, CorFloor + 0.4f + h, z + 0.5f));
            }
        }

        private static void CorChamberRuin(MiniModule m)
        {
            Vector3 up = Vector3.up;

            // columns: two still standing, the rest broken off at every height
            CorPillar(m, -5.5f, 3.2f, 0f, true);
            CorPillar(m, 5.5f, -0.8f, 0f, true);
            float[,] stumps =
            {
                { -5.5f, -0.8f, 1.7f }, { 5.5f, 3.2f, 0.9f }, { 0f, 8.2f, 2.6f }, { -8.6f, 0.6f, 2.2f }, { 8.6f, 1.0f, 1.1f },
                { 2.0f, -4.8f, 0.7f }, { 8.7f, 4.6f, 1.7f }, { -8.9f, -2.5f, 0.6f }
            };
            for (int i = 0; i < stumps.GetLength(0); i++)
                CorPillar(m, stumps[i, 0], stumps[i, 1], stumps[i, 2], false);

            // a fallen pier segment and drums lying on the floor
            Block(m.g, m.W(4.9f, CorFloor + 0.32f, -4.6f), V3(1.2f, 0.64f, 2.6f), Quaternion.Euler(0f, 28f, 6f), Pick(Ashlar), 0.03f);
            m.Solid("FallenPier", V3(3.8f, CorFloor, -6.0f), V3(6.0f, CorFloor + 0.7f, -3.2f));
            FallenDrums(m.g, m.W(-5.0f, CorFloor, -4.2f), V3(1f, 0f, 0.3f), 0.5f, 1.0f, 3, Ashlar);
            m.Solid("Drums", V3(-5.1f, CorFloor, -4.7f), V3(-1.5f, CorFloor + 0.7f, -3.2f));
            FallenDrums(m.g, m.W(6.8f, CorFloor, 1.2f), V3(0.2f, 0f, 1f), 0.4f, 0.9f, 2, Ashlar);
            m.Solid("Drums", V3(6.4f, CorFloor, 0.8f), V3(7.4f, CorFloor + 0.6f, 3.1f));

            // the cracked vault drops stone under the crack
            Rubble(m.g, m.W(0.2f, CorFloor, 0.8f), 1.5f, 0.5f, 14, Ashlar);
            Rubble(m.g, m.W(7.8f, CorFloor, 1.8f), 1.0f, 0.35f, 8, Ashlar);
            Rubble(m.g, m.W(-7.8f, CorFloor, -1.2f), 1.1f, 0.4f, 9, Ashlar);
            Chips(m.g, m.W(-9f, CorFloor, -6f), m.W(9f, CorFloor, 9f), 18, Ashlar);

            // collapsed mouths: masonry in the arch and one heap spilling into the NW corner
            for (int side = 0; side < 4; side++)
                for (int k = 0; k < 2; k++)
                    if (m.At(side, k) == Socket.Collapsed) CorPlug(m, side, k);
            Rubble(m.g, m.W(-8.2f, CorFloor, 8.2f), 2.9f, 3.0f, 50, Ashlar);
            Rubble(m.g, m.W(-6.3f, CorFloor, 4.9f), 1.0f, 0.8f, 10, Ashlar);
            m.Solid("Heap", V3(-CorHalf, CorFloor, 5.4f), V3(-5.65f, 0.4f, CorHalf));

            // braziers, the cool fill and its shaft
            Vector3 cMin = V3(-10f, -2.0f, -10f), cMax = V3(10f, CorCeil, 10f);
            Vector3 fire = V3(2.86f, 1.48f, 0.59f);
            float[,] braziers = { { -6.2f, -3.2f }, { 6.2f, -3.2f }, { 2.9f, 5.0f }, { -3.0f, 4.9f } };
            for (int i = 0; i < 4; i++)
                KitBrazier(m, V3(braziers[i, 0], CorFloor, braziers[i, 1]), cMin, cMax);
            // the cool fill: a glow crystal standing on the rubble under the ceiling crack
            KitGlowCrystal(m, V3(0.2f, CorFloor + 0.3f, 0.8f), 0.7f, cMin, cMax);
            // hanging lights and chains
            KitChandelier(m, V3(-2.5f, 5.2f, -2.5f), 0.6f, 6, V3(-2.5f, CorCeil, -2.5f), cMin, cMax);
            KitHangingLantern(m, V3(0f, 2.3f, -8.5f), V3(0f, CorCeil - 0.1f, -8.5f), cMin, cMax);
            KitHangingLantern(m, V3(6.5f, 3.4f, 7.8f), V3(6.5f, CorCeil - 0.1f, 7.8f), cMin, cMax);
            KitChain(m, V3(-7.5f, CorCeil - 0.1f, -0.5f), V3(-7.5f, 4.6f, -0.5f));
            KitChain(m, V3(7.5f, CorCeil - 0.1f, 2.0f), V3(7.5f, 4.8f, 2.0f));
            KitChain(m, V3(-1.5f, CorCeil - 0.1f, 6.0f), V3(-1.5f, 4.4f, 6.0f));
            KitChain(m, V3(2.2f, CorCeil - 0.1f, -1.5f), V3(2.2f, 5.0f, -1.5f));

            // storage and a guard's corner
            float fy = CorFloor;
            KitBarrel(m, V3(-1.8f, fy, 9.3f), 0f);
            KitCrate(m, V3(1.4f, fy, 9.3f), 10f);
            KitCrate(m, V3(2.5f, fy, 9.3f), -20f, 1f, true);
            KitBarrel(m, V3(9.3f, fy, 0.2f), 0f);
            KitBarrel(m, V3(9.2f, fy, -0.5f), 90f, true, false);
            KitSack(m, V3(9.3f, fy, 1.3f), 30f);
            KitWeaponRack(m, V3(9.6f, fy, -1.3f), 270f);
            KitCart(m, V3(-2.0f, fy, -5.9f), 20f);
            KitUrnCluster(m, V3(-9.0f, fy, -4.6f), 0.5f, 2);
            KitTable(m, V3(-4.8f, fy, 9.2f), 0f, 1.2f, 0.7f);
            KitStool(m, V3(-4.8f, fy, 8.2f), 30f);
            KitCandles(m, V3(-5.2f, fy + 0.8f, 9.2f), 0.1f, 3, cMin, cMax);
            KitOilLamp(m, V3(-4.4f, fy + 0.8f, 9.2f), cMin, cMax);
            KitScroll(m, V3(-4.8f, fy + 0.8f, 9.1f), 40f);
            KitBonePile(m, V3(-6.9f, fy, -0.2f), 0.5f);
            KitBonePile(m, V3(1.4f, fy, 1.1f), 0.35f);
            KitSkull(m, V3(-6.3f, fy + 0.15f, 6.6f), 120f);
            KitSkull(m, V3(7.4f, fy, 2.7f), 250f, 1f);
            m.Shaft(V3(0f, 2.9f, 0f), V3(0.9f, 4.6f, 3.2f), Vector2.zero, 0.16f);
        }

        /// <summary>Fallen masonry packed into a collapsed round-arched mouth of the chamber wall.</summary>
        private static void CorPlug(MiniModule m, int side, int k)
        {
            Vector3 n = SideOut(side), a = SideAlong(side);
            Vector3 c = n * CorHalf + a * (k == 0 ? -SocketOffset : SocketOffset);
            for (float y = 0.15f; y < CorSpring + 1.8f; y += R(0.35f, 0.5f))
                for (float s = -1.8f; s < 1.8f; s += R(0.4f, 0.6f))
                {
                    float dy = y - CorSpring;
                    float lim = y > CorSpring ? Mathf.Sqrt(Mathf.Max(0f, 4f - dy * dy)) - 0.15f : 1.85f;
                    if (Mathf.Abs(s) > lim) continue;
                    Vector3 p = c - n * R(0.15f, 0.6f) + a * s + Vector3.up * y;
                    Block(m.g, m.W(p), V3(R(0.45f, 0.8f), R(0.3f, 0.5f), R(0.4f, 0.7f)), Tumble(25f), Shade(Pick(Ashlar), R(0.75f, 0.95f)), 0f);
                }
        }

        // ------------------------------------------------------------------ corridors

        /// <summary>
        /// One vaulted corridor from the chamber wall (u = 0) to the shell (u = 5.5): floor, ashlar side walls with a blind niche,
        /// pilasters, barrel vault with ribs, sconces and a lamp. <paramref name="h0"/>..<paramref name="h1"/> (if h1 &gt; h0) is a
        /// stretch of vault that has fallen in over a heap on one side; <paramref name="alcove"/> cuts a treasure niche into the north wall.
        /// </summary>
        private static void CorCorridor(MiniModule m, int side, int k, float h0, float h1, bool heapFar, bool alcove)
        {
            float ac = k == 0 ? -SocketOffset : SocketOffset;
            Vector3 U = SideOut(side), A = SideAlong(side), up = Vector3.up;
            Vector3 o = U * CorHalf + A * (ac - 2f);
            float len = WallInner - CorHalf;
            bool hole = h1 > h0;

            Vector3 f0 = o, f1 = o + U * len + A * 4f;
            Vector3 fMin = Vector3.Min(f0, f1), fMax = Vector3.Max(f0, f1);
            int pavingStart = m.g.v.Count;
            MiniBeddedFloor(m, fMin.x, fMin.z, fMax.x, fMax.z, 0f, Floor, 0.3f);
            // The east and north passages expose the side of their stone bed at the hall.
            if (!mDry && k == 1 && (side == 1 || side == 2))
            {
                Vector3 a = m.W(o), b = m.W(o + U * len);
                Vector3 drop = Vector3.down * 0.1f;
                m.pavingBacking.Add((a + drop, b + drop, b, a, A));
            }
            if (CorDampPaving(side, k))
                CorMarkDampStone(m.g, pavingStart, m.W(o + U * ((h0 + h1) * 0.5f) + A * 2.8f));

            float[] pil = alcove ? new[] { 0.9f, 5.0f } : new[] { 0.9f, 4.2f };
            for (int w = 0; w < 2; w++)
            {
                Vector3 ow = o + (w == 0 ? Vector3.zero : A * 4f);
                Vector3 N = w == 0 ? A : -A;
                bool alc = alcove && w == 1;
                Arch arch = alc ? new Arch(3f, 1.3f, 1f) : new Arch(2.65f, 0.85f, 1f);
                CorSk(m, ow, U, up, N, len, CorSpring, 1.1f, 0.55f, Ashlar, new[] { arch });
                Ring(m.g, m.W(ow), U, up, N, arch, Trim, 0.28f, 0.06f, 7);
                if (alc)
                {
                    Reveal(m.g, m.W(ow), U, up, N, arch, 2f, Niche, true, 7);
                    CorSk(m, ow + U * (arch.uc - arch.hw) - N * 2f, U, up, N, arch.hw * 2f, 2.4f, 0.9f, 0.45f, Niche);
                }
                else
                {
                    Reveal(m.g, m.W(ow), U, up, N, arch, 0.4f, Trim, true, 7);
                    int wallIndices = m.g.tm[RaidWall].Count, seatIndices = m.g.tm[RaidFloor].Count;
                    CorSk(m, ow + U * (arch.uc - arch.hw) - N * 0.4f, U, up, N, arch.hw * 2f, 1.9f, 0.85f, 0.45f, Niche);
                    Skin(m.g, m.W(ow + U * (arch.uc - arch.hw) - N * 0.4f), U, N, up, arch.hw * 2f, 0.4f, 0.85f, 0.4f, Trim);
                    if (miniRaidLook && !mDry && side == 2 && k == 1 && w == 1)
                        CorJoinNicheSeat(m.g, m.W(ow - N * 0.4f), wallIndices, seatIndices);
                    Vector3 into = -N;
                    KitWallTorch(m, ow + U * arch.uc + up * 2.3f, Mathf.Atan2(into.x, into.z) * Mathf.Rad2Deg, V3(fMin.x, -0.4f, fMin.z), V3(fMax.x, 4.6f, fMax.z));
                }
                foreach (float u in pil)
                    CorPilaster(m, ow, U, N, u, 0f, CorSpring, 0.25f, 0.22f);
            }

            // barrel vault, in two pieces round a fallen-in stretch
            var segs = hole ? new[] { new Vector2(0f, h0), new Vector2(h1, len) } : new[] { new Vector2(0f, len) };
            foreach (Vector2 sg in segs)
            {
                var ribs = new List<float>();
                foreach (float r in pil)
                    if (r > sg.x + 0.25f && r < sg.y - 0.25f) ribs.Add(r - sg.x);
                Vault(m.g, m.W(o + U * sg.x + up * CorSpring), U, sg.y - sg.x, A, 4f, CorRise, 8, Web, Trim, ribs.ToArray());
            }

            if (hole)
            {
                // the break: side walls run up to a rough ceiling slab, the vault ends are closed above the curve
                CorSk(m, o + U * h0 + up * CorSpring, U, up, A, h1 - h0, 2.5f, 1.1f, 0.55f, Ashlar);
                CorSk(m, o + A * 4f + U * h0 + up * CorSpring, U, up, -A, h1 - h0, 2.5f, 1.1f, 0.55f, Ashlar);
                Skin(m.g, m.W(o + U * h0 + up * 5f), U, A, Vector3.down, h1 - h0, 4f, 1.3f, 1.0f, Web);
                CorHoleEnd(m, o, U, A, h0, U);
                CorHoleEnd(m, o, U, A, h1, -U);

                float sc = heapFar ? 3.45f : 0.55f;
                Vector3 hc = o + U * ((h0 + h1) * 0.5f) + A * sc;
                Rubble(m.g, m.W(hc), 0.95f, 0.9f, 20, Ashlar);
                Chips(m.g, m.W(o + U * (h0 - 0.4f) + A * 0.3f), m.W(o + U * (h1 + 0.4f) + A * 3.7f), 6, Ashlar);
                Vector3 q0 = o + U * (h0 - 0.15f) + A * (heapFar ? 2.4f : 0f), q1 = o + U * (h1 + 0.15f) + A * (heapFar ? 4f : 1.6f);
                Vector3 qa = Vector3.Min(q0, q1), qb = Vector3.Max(q0, q1);
                m.Solid("Heap", V3(qa.x, 0f, qa.z), V3(qb.x, 0.9f, qb.z));
            }

            Vector3 bxMin = V3(fMin.x, -0.4f, fMin.z), bxMax = V3(fMax.x, 4.6f, fMax.z);
            CorCorridorProps(m, side, k, o, U, A, hole, heapFar, alcove, bxMin, bxMax);

            if (alcove)
            {
                Vector3 ow = o + A * 4f, N = -A;
                Vector3 b0 = ow + U * 1.7f, b1 = ow + U * 4.3f - N * 2f;
                Vector3 bMin = Vector3.Min(b0, b1), bMax = Vector3.Max(b0, b1);
                MiniFloor(m, bMin.x, bMin.z, bMax.x, bMax.z, 0f, Floor, 0.1f);
                Vector3 chest = ow + U * 3f - N * 1f;
                Vector3 aMin = V3(bMin.x, -0.4f, bMin.z), aMax = V3(bMax.x, 2.5f, bMax.z);
                // coordinator: two sacks here filled the alcove's nav cells and cut the chest off; none now
                Vector3 cd = ow + U * 3.9f - N * 0.55f;
                KitCandles(m, V3(cd.x, 0f, cd.z), 0.2f, 3, aMin, aMax);
            }
        }

        // ------------------------------------------------------------------ detail pass

        private static void CorDetails(MiniModule m)
        {
            Vector3 up = Vector3.up;
            Vector3 cMin = V3(-10f, -2.0f, -10f), cMax = V3(10f, CorCeil, 10f);
            const float fy = CorFloor, dy = 3.6f;
            Vector3 nW = V3(1f, 0f, 0f), nE = V3(-1f, 0f, 0f), nN = V3(0f, 0f, -1f), nS = V3(0f, 0f, 1f);

            // ---- light first: the NW corner by the collapsed mouths was a black void
            KitWallTorch(m, V3(-10f, 2.4f, 4.3f), 270f, cMin, cMax);
            KitWallTorch(m, V3(-10f, 2.4f, -0.3f), 270f, cMin, cMax);
            KitHangingLantern(m, V3(-3.6f, 2.3f, 8.7f), V3(-3.6f, 3.15f, 8.7f), cMin, cMax);

            // ---- chamber walls: wear, friezes, runes, empty sconces, a shrine
            DetWallCracks(m, V3(-10f, fy + 1.8f, 1.0f), nW, 2.0f, 3.5f, 2);
            DetWallCracks(m, V3(-10f, fy, 3.0f), nW, 1.0f, 3.0f, 1);
            DetMissingBricks(m, V3(-10f, fy, -3.5f), nW, 1.2f, 3.0f, 1);
            DetSaltStain(m, V3(-10f, fy + 1.0f, 3.1f), nW, 0.7f, 3.0f);
            DetMossWall(m, V3(-10f, fy, 3.9f), nW, 1.6f, 1.2f);
            DetEmptySconce(m, V3(-10f, 2.4f, 1.8f), nW);
            DetOfferingShrine(m, V3(-10f, fy, 0.9f), 90f, cMin, cMax);
            DetWallCracks(m, V3(10f, fy + 1.5f, 0.5f), nE, 3.0f, 3.5f, 3);
            DetMissingBricks(m, V3(10f, fy, 4.4f), nE, 1.2f, 3.0f, 1);
            DetSaltStain(m, V3(10f, fy + 0.5f, 5.2f), nE, 0.8f, 3.0f);
            DetEmptySconce(m, V3(10f, 2.4f, 3.3f), nE);
            DetEmptySconce(m, V3(10f, 2.4f, -3.6f), nE);
            DetWallCracks(m, V3(-4.2f, dy + 0.5f, 10f), nN, 2.2f, 3.0f, 3);
            DetSaltStain(m, V3(0.9f, dy, 10f), nN, 1.4f, 3.0f);
            DetWallCracks(m, V3(-1.2f, fy, 10f), nN, 2.4f, 3.0f, 2);
            DetFrieze(m, V3(0f, 0f, 10f), nN, 11f, 6.2f);
            DetFrieze(m, V3(0f, 0f, -10f), nS, 16f, 6.4f, true);
            DetCarvedRunes(m, V3(3.8f, 1.1f, -10f), nS, 1.6f, 1.8f);
            DetCarvedRunes(m, V3(-3.8f, 1.1f, -10f), nS, 1.6f, 1.8f);
            DetWallCracks(m, V3(0f, 3.0f, -10f), nS, 3.0f, 3.0f, 2);
            DetEmptySconce(m, V3(7.4f, 2.4f, -10f), nS);
            DetWebStrands(m, V3(10f, CorCeil, 10f), nE, Vector3.down, 1.2f);
            DetWebStrands(m, V3(-10f, CorCeil, -10f), nW, Vector3.down, 1.2f);
            DetWebStrands(m, V3(10f, CorCeil, -10f), nE, Vector3.down, 1.2f);

            // ---- chamber floor
            DetWallBaseDebris(m, V3(-10f, fy, 1.0f), nW, 5f);
            DetWallBaseDebris(m, V3(10f, fy, 3.0f), nE, 5f);
            DetWallBaseDebris(m, V3(0f, dy, 10f), nN, 9f);
            DetFloorDebris(m, V3(-9f, fy, 0.8f), V3(-7f, fy, 3.5f), 2f);
            DetFloorDebris(m, V3(7f, fy, 2f), V3(9.4f, fy, 5.5f), 2f);
            DetFloorDebris(m, V3(-4.5f, fy, -2f), V3(-1.5f, fy, 1.5f), 1.5f);
            DetPuddle(m, V3(-7.4f, fy, 2.6f), 1.6f, 1.1f);
            DetPuddle(m, V3(-0.2f, fy, 2.7f), 1.2f, 1.6f);
            DetIronGrate(m, V3(4.6f, fy, 2.8f), 1f, 1.2f);
            DetIronGrate(m, V3(-4.2f, fy, 0.6f), 1f, 1.2f);
            DetMossFloor(m, V3(-9.0f, fy, 3.9f), 0.8f);

            // ---- chamber ceiling: roots through the crack, dripstone under the old vault
            DetRoots(m, V3(0.1f, CorCeil - 0.02f, 1.5f), 6.0f, 5);
            DetStalactites(m, V3(6f, CorCeil - 0.02f, -6.5f), 1.5f, 3);
            DetStalactites(m, V3(-6.5f, CorCeil - 0.02f, -6.5f), 1.5f, 3);

            // ---- mezzanine
            DetRatNest(m, V3(5.1f, dy, 9.4f));
            DetFloorDebris(m, V3(-5.4f, dy, 9.0f), V3(-3.0f, dy, 9.9f), 2f);

            // ---- undercroft
            const float tfy = -4.5f, z0 = -9.625f, z1 = -5.625f;
            DetDeadCamp(m, V3(-4.1f, tfy, -7.6f), 0f);
            DetWallShackles(m, V3(-1.0f, tfy + 1.7f, z0), nS);
            DetWallCracks(m, V3(3.6f, tfy + 0.8f, z0), nS, 2.4f, 1.6f, 2);
            DetMissingBricks(m, V3(4.0f, tfy, z1), nN, 2.0f, 2.0f, 1);
            DetSaltStain(m, V3(2.5f, tfy, z1), nN, 1.2f, 1.6f);
            DetMossWall(m, V3(2.5f, tfy, z1), nN, 1.6f, 0.9f);
            DetMossFloor(m, V3(3.2f, tfy, -6.3f), 0.6f);
            DetPuddle(m, V3(3.0f, tfy, -6.6f), 1.5f, 0.9f);
            DetIronGrate(m, V3(5.2f, tfy, -7.7f), 1f, 1f);
            DetWallBaseDebris(m, V3(4.5f, tfy, z1), nN, 5f);
            DetStalactites(m, V3(5.5f, -2.05f, -7.7f), 1.2f, 3);
            DetWallCracks(m, V3(1.1f, -3.0f, -4.0f), nE, 1.6f, 1.3f, 2);

            // ---- corridors
            var cfg = new[] { new Vector4(3, 0, 2.3f, 4.1f), new Vector4(1, 0, 3.0f, 4.8f), new Vector4(1, 1, 0f, 0f), new Vector4(2, 1, 1.9f, 3.7f) };
            foreach (Vector4 c in cfg)
            {
                int side = (int)c.x, k = (int)c.y;
                float h0 = c.z, h1 = c.w;
                bool alcove = side == 1 && k == 1;
                Vector3 U = SideOut(side), A = SideAlong(side);
                float ac = k == 0 ? -SocketOffset : SocketOffset;
                Vector3 o = U * CorHalf + A * (ac - 2f);
                for (int w = 0; w < 2; w++)
                {
                    Vector3 ow = o + (w == 0 ? Vector3.zero : A * 4f);
                    Vector3 N = w == 0 ? A : -A;
                    DetWallBaseDebris(m, ow + U * 2.75f, N, 4.6f);
                    if (alcove) continue;
                    Vector3 p = ow + U * 4.98f;
                    if (w == 0) { DetWallCracks(m, p, N, 0.9f, 2.2f, 1); DetMissingBricks(m, p, N, 0.9f, 2.0f, 1); }
                    else { DetSaltStain(m, p, N, 0.9f, 2.4f); DetMossWall(m, p, N, 0.9f, 1.0f); }
                }
                if (h1 > h0)
                {
                    float mid = (h0 + h1) * 0.5f;
                    DetRoots(m, o + U * mid + A * 2f + up * 4.98f, 2.6f, 3);
                    void Puddle() => DetPuddle(m, o + U * mid + A * (k == 0 && side == 1 ? 1.2f : 2.8f), 1.2f, 1.0f);
                    if (CorDampPaving(side, k)) MDryRun(Puddle); // retain dressing RNG after replacing these three raised fans
                    else Puddle();
                }
                else
                {
                    DetStalactites(m, o + U * 2.75f + A * 2f + up * 4.5f, 0.8f, 3);
                }
            }

            // ---- barricade across the east z+8 corridor, the 1.2 m gap at its south end keeps the route open
            DetBarricade(m, V3(11.25f, 0f, 8f), 90f, 4f);
        }

        // ------------------------------------------------------------------ lower level: the undercroft

        /// <summary>
        /// Undercroft tunnel at y = -4.5 under the south half: x[-8,8] z[-9.625,-5.625], shallow barrel vault (crown -2.0, the
        /// underside of the chamber floor). Stair down from the chamber floor: opening x[-0.9,1.1] z[-5.625,-1.875], 15 steps
        /// (16 risers of 0.18125, tread 0.25, edges at z = -1.875 - 0.25 i), running south to the tunnel floor.
        /// </summary>
        private static void CorLower(MiniModule m)
        {
            Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
            const float fy = -4.5f, sp = -2.6f, z0 = -9.625f, z1 = -5.625f;
            MiniFloor(m, -8f, z0, 8f, z1, fy, Floor, 0.35f);
            CorSk(m, V3(-8f, fy, z0), X, Y, Z, 16f, sp - fy, 1.1f, 0.55f, Ashlar);
            CorSk(m, V3(-8f, fy, z1), X, Y, -Z, 7.1f, sp - fy, 1.1f, 0.55f, Ashlar);
            CorSk(m, V3(1.1f, fy, z1), X, Y, -Z, 6.9f, sp - fy, 1.1f, 0.55f, Ashlar);
            CorSk(m, V3(-8f, fy, z0), Z, Y, X, 4f, -2f - fy, 1.1f, 0.55f, Ashlar);
            CorSk(m, V3(8f, fy, z0), Z, Y, -X, 4f, -2f - fy, 1.1f, 0.55f, Ashlar);
            Vault(m.g, m.W(-8f, sp, z0), X, 16f, Z, 4f, 0.6f, 6, Web, Trim, new[] { 3f, 8f, 13f });

            // the stair trench: walls and 15 steps
            CorSk(m, V3(-0.9f, fy, z1), Z, Y, X, 3.75f, -1.6f - fy, 1.1f, 0.55f, Ashlar);
            int rightJambStart = m.g.v.Count;
            CorSk(m, V3(1.1f, fy, z1), Z, Y, -X, 3.75f, -1.6f - fy, 1.1f, 0.55f, Ashlar);
            CorStairBedEnd(m, rightJambStart, sp, z1);
            for (int i = 1; i <= 15; i++)
            {
                float top = CorFloor - 0.18125f * i;
                float za = -1.875f - 0.25f * i, zb = za + 0.25f;
                MasonStep(m.g, m.W(-0.9f, fy, za), m.W(1.1f, top, zb), Pick(i % 2 == 0 ? Trim : Ashlar), 0.012f);
                m.Solid("DeepStep", V3(-0.9f, fy, za), V3(1.1f, top, zb));
            }
            // the edge of the chamber floor above the first step, open to the dark before
            MiniOwnRandom(241227, () => CorSk(m, V3(-0.9f, CorFloor - 0.18125f, -1.875f), X, Y, -Z, 2f, 0.18125f, 1.1f, 0.18125f, Trim));
            StepJoint(m, V3(-0.9f, CorFloor - 0.18125f, -1.875f), V3(1.1f, CorFloor - 0.18125f, -1.875f), -Z);
            // kerbs round the opening
            Box(m.g, m.W(-1.15f, CorFloor, -5.85f), m.W(-0.9f, CorFloor + 0.8f, -1.875f), Pick(Trim), 0.02f);
            Box(m.g, m.W(1.1f, CorFloor, -5.85f), m.W(1.35f, CorFloor + 0.8f, -1.875f), Pick(Trim), 0.02f);
            Box(m.g, m.W(-0.9f, CorFloor, -5.85f), m.W(1.1f, CorFloor + 0.8f, -5.625f), Pick(Trim), 0.02f);
            m.Solid("Kerb", V3(-1.15f, CorFloor, -5.85f), V3(-0.9f, CorFloor + 0.8f, -1.875f));
            m.Solid("Kerb", V3(1.1f, CorFloor, -5.85f), V3(1.35f, CorFloor + 0.8f, -1.875f));
            m.Solid("Kerb", V3(-0.9f, CorFloor, -5.85f), V3(1.1f, CorFloor + 0.8f, -5.625f));

            // colliders: tunnel walls and ends, trench walls
            m.Solid("UnderWall", V3(-8.5f, -5.2f, -10f), V3(8.5f, -2f, z0));
            m.Solid("UnderWall", V3(-8.5f, -5.2f, z1), V3(-0.9f, -2f, -5f));
            m.Solid("UnderWall", V3(1.1f, -5.2f, z1), V3(8.5f, -2f, -5f));
            m.Solid("UnderWall", V3(-8.5f, -5.2f, -10f), V3(-8f, -2f, -5f));
            m.Solid("UnderWall", V3(8f, -5.2f, -10f), V3(8.5f, -2f, -5f));
            m.Solid("TrenchWall", V3(-1.2f, -5.2f, z1), V3(-0.9f, CorFloor, -1.875f));
            m.Solid("TrenchWall", V3(1.1f, -5.2f, z1), V3(1.4f, CorFloor, -1.875f));

            // collapsed west end
            Rubble(m.g, m.W(-7.0f, fy, -7.6f), 1.6f, 1.4f, 28, Ashlar);
            m.Solid("UnderHeap", V3(-8f, fy, z0), V3(-6.1f, -3.2f, z1));

            // dressing and light
            Vector3 tMin = V3(-8f, -4.7f, z0), tMax = V3(8f, -2f, z1);
            KitWallTorch(m, V3(-4.8f, -3.0f, z0), 180f, tMin, tMax);
            KitWallTorch(m, V3(0.1f, -3.0f, z0), 180f, tMin, tMax);
            KitWallTorch(m, V3(5.6f, -3.0f, z0), 180f, tMin, tMax);
            KitBrazier(m, V3(7.2f, fy, -6.4f), tMin, tMax);
            KitHangingLantern(m, V3(-2.6f, -3.2f, -7.6f), V3(-2.6f, -2.05f, -7.6f), tMin, tMax);
            KitCoffin(m, V3(3.6f, fy, -9.0f), 90f, false);
            KitBonePile(m, V3(5.0f, fy, -6.3f), 0.45f);
            KitSkull(m, V3(2.9f, fy, -6.1f), 200f);
            KitUrnCluster(m, V3(6.6f, fy, -9.0f), 0.5f, 2);
            KitCandles(m, V3(1.3f, CorFloor + 0.8f, -3.0f), 0.1f, 3, V3(-10f, -2f, -10f), V3(10f, CorCeil, 10f));
        }

        // Fit the exposed bed to the tunnel spring and the actual stones at the right jamb.
        // The narrow bevel clears the end rib while retaining its visible silhouette.
        private static void CorStairBedEnd(MiniModule m, int rightJambStart, float spring, float mouthZ)
        {
            if (mDry) return;
            Vector3 left = m.W(-0.9f, 0f, mouthZ);
            float right = m.W(1.1f, 0f, mouthZ).x;
            float springY = m.W(0f, spring, 0f).y;
            float bedY = m.W(0f, CorFloor - 0.1f, 0f).y;
            Vector2 foot = new Vector2(springY, left.z);
            Vector2 bevel = foot + new Vector2(0.03f, 0.001f);
            var strips = new List<(Vector3 a, Vector3 b, Vector3 c, Vector3 d)>();
            AddStrip(foot, bevel);
            AddStrip(bevel, new Vector2(bedY, left.z));

            for (int i = 0; i < strips.Count; i++)
            {
                var p = strips[i];
                float before = i == 0 ? p.b.x : strips[i-1].c.x;
                float after = i+1 == strips.Count ? p.c.x : strips[i+1].b.x;
                if (Mathf.Abs(before - p.b.x) < 0.000001f) p.b.x = Mathf.Min(before, p.b.x);
                if (Mathf.Abs(after - p.c.x) < 0.000001f) p.c.x = Mathf.Min(after, p.c.x);
                Vector3 lowerCut = p.b, upperCut = p.c;
                lowerCut.x = Mathf.Min(before, p.b.x);
                upperCut.x = Mathf.Min(after, p.c.x);
                // Split horizontal edges where adjacent stones cause a change in exposed width.
                m.pavingBacking.Add((p.a, lowerCut, p.c, p.c, Vector3.forward));
                if (lowerCut.x < p.b.x) m.pavingBacking.Add((lowerCut, p.b, p.c, p.c, Vector3.forward));
                if (upperCut.x < p.c.x) m.pavingBacking.Add((p.a, p.c, upperCut, upperCut, Vector3.forward));
                m.pavingBacking.Add((p.a, upperCut, p.d, p.d, Vector3.forward));
            }

            void AddStrip(Vector2 lower, Vector2 upper)
            {
                float Z(float y) => Mathf.LerpUnclamped(lower.y, upper.y, (y - lower.x) / (upper.x - lower.x));
                var edges = new List<(Vector2 a, Vector2 b)>();
                var levels = new SortedSet<float> { lower.x, upper.x };
                for (int i = rightJambStart; i < m.g.v.Count; i += 3)
                {
                    Vector2? first = null;
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 a = m.g.v[i + k], b = m.g.v[i + (k + 1) % 3];
                        float da = a.z - Z(a.y), db = b.z - Z(b.y);
                        if (Mathf.Abs(da) < 0.000001f) Point(a);
                        if (da * db < 0f) Point(Vector3.LerpUnclamped(a, b, da / (da - db)));
                    }

                    void Point(Vector3 p)
                    {
                        Vector2 next = new Vector2(p.x, p.y);
                        if (first == null) { first = next; return; }
                        Vector2 v = first.Value;
                        if (Mathf.Abs(next.y - v.y) < 0.000001f) return;
                        if (Mathf.Min(v.x, next.x) >= right || Mathf.Min(v.y, next.y) >= upper.x ||
                            Mathf.Max(v.y, next.y) <= lower.x) return;
                        if (v.y > next.y) (v, next) = (next, v);
                        edges.Add((v, next));
                        levels.Add(Mathf.Clamp(v.y, lower.x, upper.x));
                        levels.Add(Mathf.Clamp(next.y, lower.x, upper.x));
                        if ((v.x - right) * (next.x - right) < 0f)
                            levels.Add(Mathf.Clamp(Mathf.LerpUnclamped(v.y, next.y, (right-v.x)/(next.x-v.x)), lower.x, upper.x));
                    }
                }
                float X((Vector2 a, Vector2 b) edge, float y) =>
                    Mathf.LerpUnclamped(edge.a.x, edge.b.x, (y - edge.a.y) / (edge.b.y - edge.a.y));
                float last = lower.x;
                foreach (float y in levels)
                {
                    if (y-last < 0.000001f) continue;
                    float mid = (y + last) * 0.5f, rightMid = right;
                    float x0 = right, x1 = right;
                    foreach (var e in edges)
                    {
                        if (mid < e.a.y || mid > e.b.y || X(e, mid) >= rightMid) continue;
                        rightMid = X(e, mid); x0 = Mathf.Min(right, X(e, last)); x1 = Mathf.Min(right, X(e, y));
                    }
                    Vector3 a = new Vector3(left.x, last, Z(last)), b = new Vector3(x0, last, Z(last));
                    Vector3 c = new Vector3(x1, y, Z(y)), d = new Vector3(left.x, y, Z(y));
                    strips.Add((a, b, c, d));
                    last = y;
                }
            }
        }

        // ------------------------------------------------------------------ upper level: the mezzanine walkway

        /// <summary>
        /// Walkway at y = +3.6 along the north wall: deck x[-5.55,5.6] z[7.5,10], with a landing x[0.625,3] z[6,7.5]. Stair up from
        /// the chamber floor along z[6,7.5]: 25 steps (26 risers of 0.2, tread 0.25, edges at x = -5.625 + 0.25 i) to the landing.
        /// </summary>
        private static void CorUpper(MiniModule m)
        {
            const float dy = 3.6f;
            for (int i = 1; i <= 25; i++)
            {
                float xa = -5.625f + 0.25f * (i - 1), top = CorFloor + 0.2f * i;
                MasonStep(m.g, m.W(xa, CorFloor, 6f), m.W(xa + 0.25f, top, 7.5f), Pick(i % 2 == 0 ? Trim : Ashlar), 0.012f);
                m.Solid("UpStep", V3(xa, CorFloor, 6f), V3(xa + 0.25f, top, 7.5f));
            }
            // deck slabs and paving
            for (int i = 0; i < 4; i++)
            {
                float x0 = -5.55f + i * 2.7875f;
                Box(m.g, m.W(x0 + 0.02f, dy - 0.4f, 7.5f), m.W(x0 + 2.7675f, dy - 0.02f, 9.98f), Pick(Ashlar), 0.03f);
            }
            Box(m.g, m.W(0.645f, dy - 0.4f, 6f), m.W(3f, dy - 0.02f, 7.48f), Pick(Ashlar), 0.03f);
            MiniFloor(m, -5.55f, 7.5f, 5.6f, 10f, dy, Floor, 0.3f, 1f, false);
            MiniFloor(m, 0.625f, 6f, 3f, 7.5f, dy, Floor, 0.3f, 1f, false);
            m.Solid("Walkway", V3(-5.55f, dy - 0.4f, 7.5f), V3(5.6f, dy, 10f));
            m.Solid("Walkway", V3(0.625f, dy - 0.4f, 6f), V3(3f, dy, 7.5f));
            // corbels and a beam under the south edge, a pier under the landing
            foreach (float cx in new[] { -4.5f, -2.5f, -0.5f, 1.5f, 3.5f, 5.0f })
                Box(m.g, m.W(cx - 0.3f, dy - 1.0f, 8.6f), m.W(cx + 0.3f, dy - 0.4f, 9.98f), Pick(Trim), 0.02f);
            Box(m.g, m.W(-5.5f, dy - 0.7f, 7.5f), m.W(0.6f, dy - 0.4f, 7.9f), Pick(Trim), 0.02f);
            Box(m.g, m.W(3f, dy - 0.7f, 7.5f), m.W(5.55f, dy - 0.4f, 7.9f), Pick(Trim), 0.02f);
            Box(m.g, m.W(2.2f, CorFloor, 6.1f), m.W(2.9f, CorFloor + 0.4f, 6.8f), Pick(Trim), 0.03f);
            Limb(m.g, m.W(2.55f, CorFloor + 0.4f, 6.45f), m.W(2.55f, dy - 0.4f, 6.45f), 0.27f, 0.25f, Pick(Ashlar), 0.03f);
            m.Solid("LandingPier", V3(2.2f, CorFloor, 6.1f), V3(2.9f, dy - 0.4f, 6.8f));
            // broken parapets
            CorParapet(m, -5.55f, 7.5f, 0.6f, 7.8f, dy);
            CorParapet(m, 3.0f, 7.5f, 5.6f, 7.8f, dy);
            CorParapet(m, 0.9f, 6.0f, 3.0f, 6.3f, dy);
            CorParapet(m, -5.55f, 7.8f, -5.25f, 10f, dy);
            CorParapet(m, 5.3f, 7.8f, 5.6f, 10f, dy);
            // dressing and light
            Vector3 cMin = V3(-10f, -2.0f, -10f), cMax = V3(10f, CorCeil, 10f);
            KitCrate(m, V3(-5.0f, dy, 9.3f), 5f);
            KitCrate(m, V3(-4.3f, dy, 9.4f), -15f, 0.8f, true);
            KitBarrel(m, V3(-0.6f, dy, 9.4f));
            KitSack(m, V3(0.5f, dy, 9.4f), 40f);
            KitWeaponRack(m, V3(3.3f, dy, 9.5f), 180f);
            KitWallTorch(m, V3(-2.3f, dy + 1.5f, 10f), 0f, cMin, cMax);
            KitWallTorch(m, V3(4.6f, dy + 1.5f, 10f), 0f, cMin, cMax);
        }

        /// <summary>A parapet run (local rectangle x0,z0..x1,z1, the long side is the run) in pieces, with gaps and low broken stretches.</summary>
        private static void CorParapet(MiniModule m, float x0, float z0, float x1, float z1, float y)
        {
            bool alongX = (x1 - x0) >= (z1 - z0);
            float a = alongX ? x0 : z0, b = alongX ? x1 : z1;
            while (a < b - 0.05f)
            {
                float a1 = Mathf.Min(b, a + R(1.0f, 1.8f));
                float roll = (float)rng.NextDouble();
                if (roll < 0.25f) { a = a1 + R(0.5f, 0.9f); continue; }
                float h = roll < 0.5f ? R(0.3f, 0.6f) : 0.9f;
                Vector3 mn = alongX ? V3(a, y, z0) : V3(x0, y, a), mx = alongX ? V3(a1, y + h, z1) : V3(x1, y + h, a1);
                Box(m.g, m.W(mn), m.W(mx), Pick(Trim), 0.02f);
                if (h > 0.8f) m.Solid("Parapet", mn, mx);
                a = a1 + 0.02f;
            }
        }

        /// <summary>Barrels, crates and sacks in corridor corners (clear of the 2.4 m path, the shell door and the posts).</summary>
        private static void CorCorridorProps(MiniModule m, int side, int k, Vector3 o, Vector3 U, Vector3 A, bool hole, bool heapFar, bool alcove, Vector3 bMin, Vector3 bMax)
        {
            Vector3 P(float u, float s) { Vector3 p = o + U * u + A * s; return V3(p.x, 0f, p.z); }
            if (alcove)
            {
                // coordinator: the crate, urn and barrel stood in the alcove mouth and cut the chest off (nav check)
                KitUrn(m, P(6.4f, 0.45f), 0f, 0.8f);
            }
            else if (side == 3)
            {
                KitBarrel(m, P(5.0f, 3.5f));
                KitSack(m, P(4.4f, 3.45f), 70f);
            }
            else if (side == 1)
            {
                KitCrate(m, P(5.05f, 0.5f), -10f, 1f, true);
                KitBarrel(m, P(3.9f, 0.5f), 0f, true, false);
            }
            else
            {
                KitBarrel(m, P(5.0f, 3.5f));
                KitBarrel(m, P(4.4f, 3.5f), 0f, false, true);
            }
        }

        /// <summary>Closes the stretch above the vault curve at the end of a fallen-in section (u along the corridor).</summary>
        private static void CorHoleEnd(MiniModule m, Vector3 o, Vector3 U, Vector3 A, float u, Vector3 facing)
        {
            const int n = 8;
            for (int i = 0; i < n; i++)
            {
                float t0 = Mathf.PI * i / n, t1 = Mathf.PI * (i + 1) / n;
                float s0 = 2f - 2f * Mathf.Cos(t0), s1 = 2f - 2f * Mathf.Cos(t1);
                float y0 = CorSpring + CorRise * Mathf.Sin(t0), y1 = CorSpring + CorRise * Mathf.Sin(t1);
                Vector3 P(float s, float y) { return m.W(o + U * u + A * s + Vector3.up * y); }
                m.g.Quad(P(s0, y0), P(s1, y1), P(s1, 5f), P(s0, 5f), facing, Shade(Pick(Ashlar), 0.85f));
            }
        }
    }
}
