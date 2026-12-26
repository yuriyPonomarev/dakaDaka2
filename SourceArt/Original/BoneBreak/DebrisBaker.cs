using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UndeadMotion;
using Object=UnityEngine.Object;

// Editor only. Make one reusable rigid mesh per body, using the FBX at its impact tick.
public static class DebrisBaker
{
    public const string Script="Assets/UndeadBreak.cs";
    static string Owner(string bone)
    {
        if(bone.StartsWith("Toes"))return "Foot"+bone.Substring(bone.Length-2);
        foreach(string finger in new[]{"Index","Middle","Ring","Little","Thumb"})
            if(bone.StartsWith(finger))return "Hand"+bone.Substring(bone.Length-2);
        return bone;
    }
    static float Mass(string key,bool iron)
    {
        if(key=="Greatsword")return 5.6f;
        if(key=="Shield")return 3.8f;
        if(key=="Sword" || key=="Head")return 1.4f;
        if(key=="Helm")return 2.8f;
        if(key=="Jaw" || key.StartsWith("Ribs"))return .20f;
        if(key=="Chest" && iron)return 7.5f;
        if(key=="Skirt" || key=="Tabard" || key=="Train" || key=="Mantle")return .55f;
        if(iron && !new[]{"Shin","Femur","Humerus","Radius","Vertebrae","Thorax","Pelvis"}.Any(k=>key.StartsWith(k)))return 1.7f;
        return .44f;
    }

    public static void Bake(GameObject actor,SkinnedMeshRenderer skin,AnimationClip clip,int tick,string dir,List<string> report)
    {
        bool iron=tick==58;
        var source=skin.sharedMesh;
        var bones=skin.bones;
        var names=bones.Select(b=>Owner(b.name)).ToArray();
        var weights=source.boneWeights;
        var owners=weights.Select(w=>names[w.boneIndex0]).ToArray();
        var triangles=source.triangles;
        var groups=new Dictionary<string,List<int>>();
        for(int i=0;i<triangles.Length;i+=3)
        {
            string key=owners[triangles[i]];
            if(!groups.TryGetValue(key,out var indices))groups.Add(key,indices=new List<int>());
            for(int j=0;j<3;j++)
            {
                int id=triangles[i+j];
                if(owners[id]!=key || weights[id].weight0<.9999f)throw new Exception("Mixed rigid triangle "+key);
                indices.Add(id);
            }
        }
        if(groups.Count!=(iron?51:41))throw new Exception("Unexpected fragment count "+groups.Count);
        var tmp=new Mesh();
        var root=actor.transform;
        var parts=new List<UndeadBreak.Part>();
        clip.SampleAnimation(actor,tick/60f);
        skin.BakeMesh(tmp);
        var local=root.worldToLocalMatrix*skin.localToWorldMatrix;
        var initial=tmp.vertices.Select(v=>local.MultiplyPoint3x4(v)).ToArray();
        var uv=source.uv;
        var rotations=bones.ToDictionary(b=>b.name,b=>b.rotation);
        // Only sample the launch from the authored animation. No later animation
        // samples can override the rigid bodies or the level's collision response.
        const int span=5;
        clip.SampleAnimation(actor,(tick+span)/60f);
        skin.BakeMesh(tmp);
        local=root.worldToLocalMatrix*skin.localToWorldMatrix;
        var future=tmp.vertices.Select(v=>local.MultiplyPoint3x4(v)).ToArray();
        Object.DestroyImmediate(tmp);
        Transform sword=null;
        Vector3 bladePosition=default;
        Quaternion bladeRotation=Quaternion.identity;
        if(iron)
        {
            sword=bones.Single(b=>b.name=="Greatsword");
            clip.SampleAnimation(actor,18f/60);
            tmp=new Mesh();
            skin.BakeMesh(tmp);
            var posed=tmp.vertices;
            local=root.worldToLocalMatrix*skin.localToWorldMatrix;
            foreach(int i in groups["Greatsword"])initial[i]=local.MultiplyPoint3x4(posed[i]);
            Object.DestroyImmediate(tmp);
            bladePosition=root.InverseTransformPoint(sword.position);
            bladeRotation=Quaternion.Inverse(root.rotation)*sword.rotation;
            clip.SampleAnimation(actor,(tick+span)/60f);
        }
        string file=dir+"/Fragments.asset";
        foreach(var g in groups)
        {
            var ids=g.Value.Distinct().ToArray();
            var map=ids.Select((v,i)=>(v,i)).ToDictionary(x=>x.v,x=>x.i);
            var positions=ids.Select(i=>initial[i]).ToArray();
            var bounds=new Bounds(positions[0],Vector3.zero);
            foreach(var p in positions)bounds.Encapsulate(p);
            var piece=new Mesh {name=g.Key,vertices=positions.Select(p=>p-bounds.center).ToArray(),
                uv=ids.Select(i=>uv[i]).ToArray(),triangles=g.Value.Select(i=>map[i]).ToArray()};
            piece.RecalculateNormals();
            piece.RecalculateTangents();
            piece.RecalculateBounds();
            if(parts.Count==0)AssetDatabase.CreateAsset(piece,file);
            else AssetDatabase.AddObjectToAsset(piece,file);
            var rot=bones.Single(b=>b.name==g.Key).rotation*Quaternion.Inverse(rotations[g.Key]);
            rot.ToAngleAxis(out float degrees,out Vector3 axis);
            if(degrees>180)degrees-=360;
            var spin=(Mathf.Abs(degrees)<.001f || !float.IsFinite(axis.x))?Vector3.zero:
                Quaternion.Inverse(root.rotation)*axis*(degrees*Mathf.Deg2Rad*60/span);
            var velocity=Vector3.zero;
            foreach(int id in ids)velocity+=future[id]-initial[id];
            velocity*=60f/(span*ids.Length);
            velocity.y+=.5f*9.81f*span/60;
            velocity.x*=1.48f; velocity.z*=1.48f;
            velocity=Vector3.ClampMagnitude(velocity,3.8f);
            if(g.Key=="Greatsword")
            {
                // Initial drift away from the hands, before any contact with stone.
                velocity=new Vector3(.84f,.18f,1.08f);
                spin=new Vector3(1.05f,.24f,-.5f);
            }
            parts.Add(new UndeadBreak.Part{label=g.Key,mesh=piece,centre=bounds.center,mass=Mass(g.Key,iron),
                velocity=velocity,spin=Vector3.ClampMagnitude(spin,11)});
        }
        var mat=new PhysicsMaterial("Bone and plate"){dynamicFriction=.26f,staticFriction=.35f,bounciness=.46f,
            bounceCombine=PhysicsMaterialCombine.Maximum,frictionCombine=PhysicsMaterialCombine.Average};
        AssetDatabase.CreateAsset(mat,dir+"/Debris.asset");
        var fx=actor.AddComponent<UndeadBreak>();
        fx.Configure(skin,parts.ToArray(),mat,tick/(60f*clip.length));
        if(sword)fx.SetBlade(sword,bladePosition-parts.Single(p=>p.label=="Greatsword").centre,
            bladeRotation,18f/(60f*clip.length));

        actor.GetComponent<Animator>().cullingMode=AnimatorCullingMode.AlwaysAnimate;
        report.Add($"Baked {parts.Count} colliders, {parts.Sum(x=>x.mesh.triangles.Length)/3} triangles, tick {tick}");
    }
}

