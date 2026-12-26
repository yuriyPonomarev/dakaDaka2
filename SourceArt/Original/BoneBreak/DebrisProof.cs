using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor.SceneManagement;
using UndeadMotion;
using Object=UnityEngine.Object;

// Runs only on the batch mirror, no Play Mode. Record PhysX poses for the two-camera review.
public static class DebrisProof
{
    static void Write(BinaryWriter w,Vector3 p){w.Write(p.x);w.Write(p.y);w.Write(p.z);}
    static void Write(BinaryWriter w,Quaternion q){w.Write(q.x);w.Write(q.y);w.Write(q.z);w.Write(q.w);}
    static void WriteMesh(BinaryWriter w,Mesh m)
    {
        w.Write(m.vertexCount);w.Write(m.triangles.Length);
        foreach(var p in m.vertices)Write(w,p);
        foreach(var uv in m.uv){w.Write(uv.x);w.Write(uv.y);}
        foreach(var t in m.triangles)w.Write(t);
    }

    public static void Check(GameObject prefab,int tick,string output,List<string> report)
    {
        if(!Application.isBatchMode || Application.isPlaying)throw new Exception("Batch editor only");
        var mode=Physics.simulationMode;
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        try
        {
            Physics.simulationMode=SimulationMode.Script;
            Run(prefab,tick,output,report,false,false);
            Run(prefab,tick,output,report,true,false);
            Run(prefab,tick,output,report,true,true);
        }
        finally {Physics.simulationMode=mode;}
    }

    static void Run(GameObject prefab,int tick,string output,List<string> report,bool stairs,bool wall)
    {
        string scenario=wall?"Wall":stairs?"Stairs":"Flat";
        var world=new GameObject("Test");
        var actor=Object.Instantiate(prefab,world.transform);
        var fx=actor.GetComponent<UndeadBreak>();
        var animator=actor.GetComponent<Animator>();
        var skin=actor.GetComponentInChildren<SkinnedMeshRenderer>();
        var blocks=new List<BoxCollider>();
        void Box(Vector3 p,Vector3 size)
        {
            var obj=new GameObject("Stone");
            obj.transform.SetParent(world.transform);
            obj.transform.position=p;
            var col=obj.AddComponent<BoxCollider>();col.size=size;blocks.Add(col);
        }
        const float edge=1.15f,depth=.31f,height=.18f;
        const int steps=7;
        if(!stairs)Box(new Vector3(0,-.16f,0),new Vector3(18,.32f,18));
        else
        {
            Box(new Vector3(0,-.87f,3.5f-edge),new Vector3(14,1.74f,7));
            for(int j=0;j<steps;j++)
            {
                float thick=(steps+1-j)*height;
                Box(new Vector3(0,-(j+1)*height-thick/2,-edge-(j+.5f)*depth),new Vector3(14,thick,depth));
            }
            Box(new Vector3(0,-steps*height-.2f,-edge-steps*depth-4),new Vector3(14,.4f,8));
        }
        var tmp=new Mesh();
        try
        {
            animator.Rebind();
            animator.Play("Base Layer.Death",0,0);
            animator.Update(0f);
            var side=Mathf.Sign(skin.bones.Single(b=>b.name=="Hand_L").position.x);
            const float distance=1.18f;
            if(wall)Box(new Vector3(side*(distance+.12f),-.03f,-.5f),new Vector3(.24f,3.6f,11));
            Physics.SyncTransforms();
            using var stream=new BinaryWriter(File.Create(Path.Combine(output,scenario+".bin")));
            stream.Write(tick);stream.Write(blocks.Count);
            foreach(var b in blocks){Write(stream,b.transform.position);Write(stream,b.size);}
            int simulated=0;
            for(int i=0;i<=tick;i++)
            {
                if(i>0)animator.Update(1f/60);
                while(simulated<(i*50)/60)
                {
                    Physics.Simulate(.02f);
                    simulated++;
                }
                fx.SampleAnimator();
                if(fx.Released!=(i==tick))throw new Exception($"Handoff frame {i}/{tick}, state {animator.GetCurrentAnimatorStateInfo(0).normalizedTime}, initialized={animator.isInitialized}");
                if(tick==58 && i>=18 && i<tick && (!fx.Remains || fx.Remains.childCount!=1))
                    throw new Exception("Separate blade release missing");
                skin.BakeMesh(tmp);
                if(i==0)WriteMesh(stream,tmp);
                var local=skin.localToWorldMatrix;
                foreach(var p in tmp.vertices)Write(stream,local.MultiplyPoint3x4(p));
            }
            if(!skin.forceRenderingOff || !fx.Remains)throw new Exception("Handoff missing");
            var parts=fx.Remains.GetComponentsInChildren<Rigidbody>();
            if(parts.Length!=(tick==54?41:51))throw new Exception("Bad part count");
            stream.Write(parts.Length);
            foreach(var rb in parts)
            {
                stream.Write(rb.name);
                var mesh=rb.GetComponent<MeshFilter>().sharedMesh;
                WriteMesh(stream,mesh);
                var hull=rb.GetComponent<MeshCollider>();
                if(!hull.convex || !hull.sharedMesh || !hull.sharedMaterial || hull.bounds.size.sqrMagnitude<.00001f)
                    throw new Exception("Missing physics shape "+rb.name);
            }
            float min=10,max=-10,peak=0;
            int first=-1;
            var approach=new HashSet<string>();
            var bounce=new HashSet<string>();
            var descended=new HashSet<string>();
            var landed=new HashSet<string>();
            const int count=241;
            stream.Write(count);stream.Write(.02f);
            for(int i=0;i<count;i++)
            {
                if(i>0)
                {
                    fx.RefreshContacts();
                    Physics.Simulate(.02f);
                }
                foreach(var rb in parts)
                {
                    Write(stream,rb.position);Write(stream,rb.rotation);
                    var p=rb.position;
                    float speed=rb.linearVelocity.x*side;
                    float x=p.x*side;
                    peak=Mathf.Max(peak,rb.linearVelocity.magnitude);
                    min=Mathf.Min(min,p.y);max=Mathf.Max(max,x);
                    if(wall && x>distance-.37f)
                    {
                        if(speed>.5f)approach.Add(rb.name);
                        if(speed<-.24f && approach.Contains(rb.name) && bounce.Add(rb.name))
                            report.Add($"Rebound {rb.name} t={i*.02f:F2} speed={speed:F2} x={x:F2}");
                    }
                    if(p.y<-.31f && p.z< -edge)
                    {
                        if(first<0)first=i;
                        descended.Add(rb.name);
                    }
                    if(p.y< -steps*height+.24f && p.z< -edge-steps*depth)landed.Add(rb.name);
                }
            }
            report.Add($"{scenario} bodies={parts.Length} side={side} maxX={max:F3} minY={min:F3} peak={peak:F2} bounced={bounce.Count} down={descended.Count} bottom={landed.Count} firstTick={first}");
            report.Add("Bottom "+string.Join(",",landed));
            File.WriteAllLines(Path.Combine(output,"physics.txt"),report);
            if(!float.IsFinite(peak) || peak>15 || min< -steps*height-.12f || (!stairs && min<-.05f))
                throw new Exception("Unstable bodies "+scenario);
            if(wall && (max>distance+.02f || bounce.Count==0))throw new Exception("Wall proof failed");
            if(stairs && descended.Count<2)throw new Exception("Stair proof failed");
            fx.SampleAnimator();
            if(parts[0].transform.parent!=fx.Remains)throw new Exception("Duplicate release");
            animator.Play("Base Layer.Idle",0,0);
            animator.Update(0);
            fx.SampleAnimator();
            if(fx.Released || fx.Remains || skin.forceRenderingOff)throw new Exception("Leaked debris after reset");
        }
        finally
        {
            fx.ResetDebris();
            Object.DestroyImmediate(tmp);
            Object.DestroyImmediate(world);
        }
    }
}
