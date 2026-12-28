using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DakaDaka.CryptDemo
{
    [System.Serializable]
    public sealed class CryptRoomDetails
    {
        public GameObject books, prisoner, statue, cage, chains, skulls, bench;
        public Material iron, gold, wood;

        public void Dress(MiniMapModuleData room) => Dress(room.transform,room.moduleId,true);

        public void Dress(Transform t, string moduleId, bool collision)
        {
            void Place(GameObject source, float x, float y, float z, float yaw, float scale = 1f)
            {
                if (source == null) return;
                var prop = Object.Instantiate(source, t, false).transform;
                prop.localPosition = new Vector3(x,y,z);
                prop.localRotation = Quaternion.Euler(0,yaw,0);
                prop.localScale *= scale;
            }
            void Accent(float x, float y, float z, Color color, float power, float radius = 5f) =>
                CryptRaidLighting.Fill(t, "Reflected light", t.TransformPoint(x,y,z), color, power, radius);
            Color ice = new Color(.36f,.61f,1f), amber = new Color(1f,.57f,.19f);
            switch (moduleId)
            {
                case "Chapel":
                    Rose(t);
                    Accent(0,5.1f,13.7f,ice,5,8);
                    Accent(0,2.8f,11.7f,new Color(1f,.32f,.16f),2,5);
                    break;
                case "Library":
                    GalleryStep(t,collision);
                    // Follow the fallen shelf to the reading well.
                    Place(books,-1.7f,0,-9.05f,33,1.3f);
                    Place(books,-1.15f,0,-8.7f,94,.85f);
                    Place(books,-2.1f,0,-8.6f,149);
                    Accent(-1.6f,1.55f,-8.25f,amber,2.6f);
                    Accent(11.25f,1.82f,.34f,amber,3.3f,4.1f);
                    Accent(8.13f,6.83f,3.74f,amber,2.95f,4.2f);
                    Accent(1.2f,3.8f,3.8f,ice,4.2f,8);
                    break;
                case "Prison":

                    Place(chains,10.91f,1.6f,-.5f,-90);
                    Accent(9.1f,1.9f,-.45f,ice,2.8f);
                    Accent(.4f,-2.4f,1.5f,ice,3.2f);
                    break;
                case "PitHall":
                    // Hang from the surviving north cross-beam, well above the walkway.
                    Place(cage,0.25f,9.5f,3,12,.89f);
                    Accent(.2f,3,1.8f,ice,4.8f,7);
                    Accent(-2,-3.3f,0,ice,3,7);
                    Mist(t);
                    break;
                case "Corridors":
                    // Rake the hood from the side opposite the warm votive lamp.
                    Accent(-8.34f,.23f,3.34f,new Color(.63f,.78f,1f),5.4f,2.55f);
                    Accent(13,1.6f,10.6f,ice,1.8f);
                    break;
                case "Vault":
                    Coins(t);
                    Accent(1.7f,1.7f,-.2f,amber,1.42f,4);
                    Accent(0,2,10.2f,ice,1.8f);
                    break;
                case "Urns": Accent(6,-1.3f,4.4f,ice,3.2f); break;
                case "Pyramid": Accent(0,5.4f,0,amber,4.6f); Accent(3.9f,3.58f,3.93f,ice,3.5f,7); break;
                case "Torture": Accent(0,-1f,1f,new Color(1f,.19f,.065f),4.6f); break;
                case "Cemetery":
                    Place(skulls,2,-5f,-2,72);
                    // Moonlight from the broken vault picks out the south recesses.
                    // Keep the side pools short so they don't light the next room.
                    Color moon = new Color(.62f,.76f,1f);
                    Accent(.72f,2.13f,-13.24f,moon,7.2f,5.6f);
                    Accent(-4.65f,1.32f,-13.48f,amber,3.75f,4.25f);
                    Accent(13.18f,1.54f,-1.34f,moon,3.8f,4.05f);
                    Accent(-13.27f,1.38f,-4.24f,amber,3.6f,3.8f);
                    Accent(-.85f,-3.22f,3.43f,amber,4.2f,3.85f);
                    Accent(0,-2.7f,-2,ice,3.5f);
                    break;
            }
        }

        // The west balustrade is 1.1 m high. A broad reading bench gives a player a
        // foothold to vault into the aisle between the lectern and the south statue.
        void GalleryStep(Transform room, bool collision)
        {
            if (bench == null) return;
            var step = Object.Instantiate(bench, room, false).transform;
            step.localPosition = new Vector3(-7.93f,4.982f,-1.8f);
            step.localRotation = Quaternion.Euler(0,90,0);
            step.localScale = new Vector3(1f,1f,2.1f);
            step.gameObject.layer = LayerMask.NameToLayer(Emberdelve.Core.GameConfig.LevelLayerName);
            if (collision)
            {
                var seat = step.gameObject.AddComponent<BoxCollider>();
                seat.center = new Vector3(-.092f,.273f,-.094f);
                seat.size = new Vector3(1.8f,.51f,.45f);
            }
            CryptRaidLighting.Fill(room,"Gallery sconce bounce",room.TransformPoint(-8.1f,6.65f,-2.2f),
                new Color(1f,.57f,.24f),2.65f,4.5f);
        }

        static void Mist(Transform room)
        {
            var dust = Object.FindFirstObjectByType<CryptRaidDust>();
            if (dust == null || !Application.isPlaying) return;
            var go = new GameObject("Cold mist below bridge");
            go.transform.SetParent(room,false);
            go.transform.localPosition = new Vector3(0,-4,0);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            CryptRaidDust.Configure(ps, dust.GetComponent<ParticleSystemRenderer>().sharedMaterial);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startSize = new ParticleSystem.MinMaxCurve(2.4f,4f);
            main.startColor = new Color(.46f,.62f,.82f,.058f);
            main.maxParticles = 48;
            var shape = ps.shape;
            shape.scale = new Vector3(7,.5f,7);
            var emission = ps.emission;
            emission.rateOverTime = 4;
            ps.Play();
        }

        void Coins(Transform parent)
        {
            if (gold == null) return;
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            var rng = new System.Random(101);
            // Scattered crowns on the top slab, with most of the spill against the bag.
            var occupied = new List<Vector2>();
            for(int i=0;i<148;i++)
            {
                float angle=(float)rng.NextDouble()*Mathf.PI*2;
                float r=.57f*Mathf.Pow((float)rng.NextDouble(),1.42f);
                Vector2 centre=new Vector2(1.38f+.65f*r*Mathf.Cos(angle),-.32f+r*Mathf.Sin(angle));
                if (occupied.Exists(other=>(centre-other).sqrMagnitude<.0034f)) continue;
                occupied.Add(centre);
                int count=r>.29f ? 1 : 1+rng.Next(7);
                for (int k=0;k<count;k++)
                {
                    var p = new Vector3(centre.x+.002f*(float)rng.NextDouble(),-.05f+k*.005f,centre.y);
                    int start = vertices.Count;
                    vertices.Add(p+Vector3.up*.005f);
                    for (int a=0;a<10;a++)
                    {
                        Vector3 edge = p + Quaternion.Euler(0,36*a,0)*Vector3.forward*.027f;
                        vertices.Add(edge);
                        vertices.Add(edge+Vector3.up*.005f);
                    }
                    for (int a=0;a<10;a++)
                    {
                        int b=start+1+a*2, c=start+1+((a+1)%10)*2;
                        indices.AddRange(new[]{start,b+1,c+1,b,c,c+1,b,c+1,b+1});
                    }
                }
            }
            CryptInlay.Build(parent,"Royal tribute",vertices,indices,null,gold);
        }

        static void Rose(Transform parent)
        {
            // Leaded rosette inset in the existing north window. Narrow joints between
            // individual pieces leave the dark backing visible.
            var points = new List<Vector3>();
            var colors = new List<Color>();
            var tris = new List<int>();
            var center = new Vector3(0,5.4f,15.08f);
            Color blue = new Color(.08f,.27f,.72f), red = new Color(.71f,.083f,.028f);
            Color honey = new Color(1.18f,.60f,.135f), sky = new Color(.27f,.71f,1.25f);
            Vector3 P(float r,float angle) => center + Quaternion.Euler(0,0,angle)*Vector3.up*r;
            void Pane(Vector3 a,Vector3 b,Vector3 c,Color tint)
            {
                int n=points.Count;
                var mean=(a+b+c)/3;
                foreach(var v in new[]{a,b,c}) points.Add(Vector3.Lerp(v,mean,.068f));
                colors.Add(tint); colors.Add(tint*.55f); colors.Add(tint*.84f);
                tris.AddRange(new[]{n,n+1,n+2});
            }
            for (int i=0;i<12;i++)
            {
                float a=i*30;
                var inner=P(.31f,a);
                var tip=P(1.22f,a);
                var left=P(.75f,a-15);
                var right=P(.75f,a+15);
                Pane(center,inner,P(.31f,a+30),honey);
                Pane(inner,right,P(.31f,a+30),blue);
                Pane(inner,left,tip,i%2==0?sky:red);
                Pane(inner,tip,right,i%2==0?sky:red);
                Pane(tip,right,P(1.22f,a+30),blue);
                Pane(tip,P(1.34f,a),P(1.34f,a+30),honey);
                Pane(tip,P(1.34f,a+30),P(1.22f,a+30),honey);
            }
            CryptInlay.Build(parent,"Twelve panes",points,tris,colors,null);
        }
    }
}
