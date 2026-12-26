using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // Pixel rectangles in CryptInscriptions, including a 12 px duplicated gutter.
        static Rect LegendRect(int index)
        {
            if (index < 4) return new Rect(index * 512, 0, 512, 664);
            if (index < 8) return new Rect((index - 4) * 512, 664, 512, 512);
            if (index < 12) return new Rect((index - 8) * 512, 1176, 512, 448);
            if (index < 14) return new Rect((index - 12) * 1024, 1624, 1024, 232);
            return new Rect((index - 14) * 256, 1856, 256, 192);
        }

        static int WallLegend(string room, Vector3 centre, float width, float height)
        {
            // Scales, eye, crown and rosette. Use the same seal on paired jambs.
            switch (room)
            {
                case "Torture": return centre.x < 0 ? 0 : 1;
                case "Vault": return width > height ? 12 : 2;
                case "Chapel": return 3;
                case "Prison": return 4;
                case "Pyramid": return 5;
                case "Cemetery": return 7;
                case "Corridors": return centre.x < 0 ? 1 : 0;
                case "Library": return centre.x == 0 ? 13 : 12;
                case "PitHall": return 10;
                default: return 8 + Mathf.Abs(Mathf.RoundToInt(centre.x + centre.z)) % 4;
            }
        }

        // Continuous, mitred cross-section from the wall bed to the inset face.
        // The script is part of the face itself, with no overlapping decal or glyph strips.
        static void InscribedPanel(KitXf frame, float width, float height, int index, Color32 trim)
        {
            if (mDry) return;
            bool small = index >= 14;
            float w = width * .5f, h = height * .5f;
            float unit = small ? .2f : Mathf.Clamp(Mathf.Min(width, height), .46f, 1.45f);
            float face = small ? .024f : .114f;
            float cut = .084f * unit;
            var g = frame.m.g;
            var normal = DetN(frame);
            var brass = C(176, 127, 71, 2);
            var bronze = C(103, 70, 46, 2);
            var oxide = C(54, 51, 45, 2);

            Vector3[] Ring(float inset, float depth)
            {
                float a = w - unit * inset, b = h - unit * inset;
                float k = cut - unit * inset * .72f;
                Vector3 P(float x, float y) => frame.P(x, y, depth);
                return new[] { P(-a+k,-b), P(a-k,-b), P(a,-b+k), P(a,b-k),
                    P(a-k,b), P(-a+k,b), P(-a,b-k), P(-a,-b+k) };
            }

            var ring = Ring(0, small ? -.003f : -.035f);
            void Step(float inset, float depth, Color32 tint, bool stone = false)
            {
                var next = Ring(inset, face + unit * depth);
                for (int i = 0; i < ring.Length; i++)
                {
                    int j = (i + 1) % ring.Length;
                    var n = Vector3.Cross(ring[j] - ring[i], next[i] - ring[i]);
                    if (stone)
                        StoneQuad(g,ring[i],ring[j],next[j],next[i],n,Limestone,CutTint(tint));
                    else
                        g.Quad(ring[i],ring[j],next[j],next[i],n,tint);
                }
                ring = next;
            }

            Step(0, -.024f, small ? oxide : Shade(trim,.75f), !small);
            Step(.018f, -.004f, small ? bronze : trim, !small);
            Step(.029f, -.004f, small ? brass : Shade(trim,.92f), !small);
            Step(.036f, .008f, bronze);
            Step(.049f, .008f, brass);
            Step(.056f, 0, oxide);
            var rect = LegendRect(index);
            var centre = frame.P(0, 0, face);
            float halfX = w - .056f * unit, halfY = h - .056f * unit;
            int start = g.v.Count;
            for (int i = 0; i < ring.Length; i++)
                g.Tri(centre, ring[i], ring[(i+1)%ring.Length], normal, C(252,249,242,3));
            // Local +X is the viewer's left. Negative U selects the inscription atlas.
            for (int i = start; i < g.v.Count; i++)
            {
                Vector3 p = frame.Inv(g.v[i]);
                float u = rect.center.x - p.x / halfX * (rect.width * .5f - 12);
                float v = rect.center.y - p.y / halfY * (rect.height * .5f - 12);
                g.uv[i] = new Vector2(u / 2048 - 2, 1 - v / 2048);
            }
            if (small) return;
            // Bronze studs seat in the raised rim, clear of the engraved field.
            foreach (float side in new[] { -1f, 1f })
            foreach (float end in new[] { -1f, 1f })
            {
                float x = side * (w - .122f * unit);
                float y = end * (h - .0425f * unit);
                KitTube(frame, V3(x,y,face+.007f*unit), V3(x,y,face+.019f*unit),
                    .011f*unit, .008f*unit, 6, bronze, false, true);
            }
        }
    }
}
