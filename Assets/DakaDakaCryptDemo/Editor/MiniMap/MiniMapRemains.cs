using System;
using UnityEditor;
using UnityEngine;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // Indexed Blender export, editor only. Keep the existing five raid submeshes.
        [Serializable] sealed class Ossuary { public BonePart[] parts; }
        [Serializable] sealed class BonePart
        {
            public string name;
            public int[] mm;       // xyz in tenths of a millimetre
            public int[] faces;    // three indices, baked cavity value
        }

        static Ossuary ossuary;
        static Hash128 boneRevision;

        static void Remains(KitXf frame, string part, Color32 bone, float stretch = 1)
        {
            if (mDry) return;
            const string path = Root + "/Editor/MiniMap/CryptRemains.json";
            Hash128 revision = AssetDatabase.GetAssetDependencyHash(path);
            if (ossuary == null || revision != boneRevision)
            {
                ossuary = JsonUtility.FromJson<Ossuary>(AssetDatabase.LoadAssetAtPath<TextAsset>(path).text);
                boneRevision = revision;
            }
            var piece = Array.Find(ossuary.parts, p => p.name == part);
            var vertices = new Vector3[piece.mm.Length / 3];
            for (int k = 0, j = 0; k < piece.mm.Length; k += 3)
                vertices[j++] = frame.P(.0001f * piece.mm[k], .0001f * piece.mm[k+1], .0001f * piece.mm[k+2] * stretch);

            var g = frame.m.g;
            var t = piece.faces;
            for (int i = 0; i < t.Length; i += 4)
            {
                Vector3 a = vertices[t[i]], b = vertices[t[i+1]], c = vertices[t[i+2]];
                var n = Vector3.Cross(b-a, c-a);
                if (part == "Skull" || part == "Prisoner") n = -n; // Z-up to Y-up reflection
                var col = Shade(bone, t[i+3] / (miniRaidLook ? 179f : 210f));
                int start = g.v.Count;
                g.Tri(a, b, c, n, KitKind(col, miniRaidLook ? 3 : 1));
                if (!miniRaidLook) continue;
                // Tile in the local frame so bones keep their patina when a room rotates.
                var normal = Quaternion.Inverse(frame.q) * n;
                float x = Mathf.Abs(normal.x), y = Mathf.Abs(normal.y), z = Mathf.Abs(normal.z);
                for (int j = start; j < g.v.Count; j++)
                {
                    Vector3 p = frame.Inv(g.v[j]);
                    Vector2 uv = y >= Mathf.Max(x,z) ? new Vector2(p.x,p.z) :
                        x >= z ? new Vector2(p.z,p.y) : new Vector2(p.x,p.y);
                    g.uv[j] = uv / .36f + new Vector2(6,0);
                }
            }
        }

        // Rest loose pieces on the actual tilted tile. Shelves use their authored height.
        static Vector3 RestOnPaving(MiniModule m, Vector3 pos)
        {
            if (mDry || !miniRaidLook) return pos;
            var p = m.W(pos);
            var triangles = m.g.tm[RaidFloor];
            for (int i=0; i<triangles.Count; i+=3)
            {
                var a = m.g.v[triangles[i]];
                if (Mathf.Abs(a.y-p.y) > .17f) continue;
                var b = m.g.v[triangles[i+1]];
                var c = m.g.v[triangles[i+2]];
                if (p.x < Mathf.Min(a.x,Mathf.Min(b.x,c.x)) || p.x > Mathf.Max(a.x,Mathf.Max(b.x,c.x))) continue;
                var normal = Vector3.Cross(b-a,c-a);
                if (normal.y <= .001f) continue;
                float u = Vector3.Cross(p-a,c-a).y / normal.y;
                float v = Vector3.Cross(b-a,p-a).y / normal.y;
                if (u<0 || v<0 || u+v>1) continue;
                float offset = Vector3.Dot(a-p,normal)/normal.y;
                if (offset > -.16f && offset < .045f) return pos+Vector3.up*offset;
            }
            return pos;
        }

        // Hollow alternating links, with the narrow ends passing through the adjacent eye.
        static void IronEye(KitXf x, float halfWidth, float halfLength, float gauge, Color32 iron)
        {
            const int count = 8;
            Vector3 Point(int i, int j)
            {
                float a = i * (Mathf.PI*2/count);
                float r = j == 0 ? gauge : j == 2 ? -gauge : 0;
                float h = j == 1 ? gauge : j == 3 ? -gauge : 0;
                return x.P((halfWidth+r)*Mathf.Sin(a),h,(halfLength+r)*Mathf.Cos(a));
            }
            for (int i=0; i<count; i++)
            for (int j=0; j<4; j++)
            {
                int k = (j+1)%4;
                Vector3 a=Point(i,j), b=Point((i+1)%count,j);
                Vector3 c=Point((i+1)%count,k), d=Point(i,k);
                x.m.g.Quad(a,b,c,d,Vector3.Cross(b-a,d-a),j<2 ? iron : Shade(iron,.81f));
            }
        }

        static void WinchWheel(KitXf x, float rx, Color32 iron, Color32 wood)
        {
            Color32 brass = C(156,109,57,2);
            void Axle(float start, float end, float radius, Color32 tint, int count=10) =>
                KitTube(x,V3(rx,.82f,start),V3(rx,.82f,end),radius,radius,count,tint);

            Axle(-.5f,.5f,.065f,wood,12);
            Axle(-.531f,-.5f,.082f,iron);
            Axle(-.55f,-.531f,.046f,brass,6);
            Axle(.503f,.553f,.121f,iron,14);
            Axle(.553f,.576f,.081f,KitIronDark);
            Axle(.576f,.594f,.045f,brass,6);
            for (int i=0; i<14; i++)
            {
                float angle = 360f*i/14;
                var wheel = x.Child(V3(rx,.82f,.529f),Quaternion.Euler(0,0,angle));
                KitBoxC(wheel,V3(0,.126f,0),V3(.035f,.032f,.042f),iron);
                if (i%2 == 0) KitTube(wheel,V3(0,.099f,.023f),V3(0,.099f,.03f),.011f,.008f,5,brass);
            }
            var lever = x.Child(V3(rx,.82f,.566f),Quaternion.Euler(0,0,rx*32));
            KitBoxC(lever,V3(0,.161f,0),V3(.038f,.297f,.024f),iron,.006f);
            KitTube(lever,V3(0,.288f,-.018f),V3(0,.288f,.133f),.023f,.019f,8,wood);
            KitTube(lever,V3(0,.288f,.121f),V3(0,.288f,.143f),.025f,.023f,8,brass);
        }

        static void RackFittings(KitXf x, Color32 wood, Color32 iron, bool victim)
        {
            var strap = C(95,49,26,1);
            var brass = C(154,108,58,2);
            for (int i=-3;i<=3;i++)
            {
                float z=i*.108f;
                KitTimber(x,V3(0,.654f,z),V3(2.069f,.052f,.105f),Shade(wood,.82f+(i+3)%3*.085f),.006f);
                foreach(float side in new[]{-1f,1f})
                    KitTube(x,V3(side*.87f,.678f,z),V3(side*.87f,.683f,z),.009f,.007f,5,iron);
            }
            foreach (float end in new[]{-1f,1f})
            {
                WinchWheel(x,.98f*end,iron,wood);
                KitBoxC(x,V3(.87f*end,.59f,0),V3(.103f,.082f,.87f),Shade(wood,.74f),.007f);
                foreach(float side in new[]{-1f,1f})
                {
                    float z=.405f*side;
                    KitBoxC(x,V3(.95f*end,.162f,z),V3(.132f,.075f,.129f),iron,.007f);
                    KitBoxC(x,V3(.95f*end,.659f,.447f*side),V3(.184f,.125f,.123f),iron,.006f);
                    KitLimb(x,V3(.95f*end,.24f,z),V3(.63f*end,.612f,z),.036f,.042f,wood);
                    foreach(float dx in new[]{-.055f,.055f})
                        KitTube(x,V3(.95f*end+dx,.66f,.505f*side),V3(.95f*end+dx,.66f,.523f*side),.015f,.011f,6,brass);
                    float lane = side*(end<0 ? .164f : .133f);
                    for(int i=-2; i<=2; i++)
                    {
                        float a = lane+i*.014f;
                        KitTube(x,V3(.98f*end,.82f,a-.0065f),V3(.98f*end,.82f,a+.0065f),.073f,.073f,10,strap);
                    }
                    if (!victim) continue;
                    float cx = end<0 ? -.763f : .723f;
                    Vector3 pivot = V3(cx,.735f,lane);
                    var cuff = x.Child(pivot,Quaternion.Euler(0,0,90));
                    IronEye(cuff,.044f,.042f,.011f,iron);
                    IronEye(x.Child(pivot+Vector3.right*.022f,Quaternion.Euler(0,0,90)),.044f,.042f,.011f,iron);
                    KitLimb(x,pivot+V3(0,.04f,0),V3(.98f*end,.88f,lane),.011f,.014f,strap);
                    KitBoxC(x,pivot+V3(.01f,.044f,0),V3(.052f,.017f,.028f),brass,.004f);
                }
            }
        }
    }
}
