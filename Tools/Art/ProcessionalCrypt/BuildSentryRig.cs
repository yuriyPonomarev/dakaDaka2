using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Run BuildSentryInput.py first. Invoke BuildSentryRig.Run through the development Editor.
public static class BuildSentryRig
{
    const string Cast = "Assets/DakaDakaCryptStudy/Cast/";
    const string Minion = "Assets/Emberdelve/Prefabs/Visual/EnemyVisual_Minion.prefab";

    sealed class Binding
    {
        readonly Dictionary<string, int> ids;
        public readonly Matrix4x4[] rest;
        public Binding(Transform model, SkinnedMeshRenderer donor)
        {
            ids = donor.bones.Select((t,i) => (t.name,i)).ToDictionary(x => x.name,x => x.i);
            var toModel = model.worldToLocalMatrix * donor.localToWorldMatrix;
            rest = donor.sharedMesh.bindposes.Select(b => toModel * b.inverse).ToArray();
        }
        public int Id(string name) => ids[name];
        Vector3 Joint(string name) => rest[Id(name)].GetColumn(3);

        // Fit each longitudinal coordinate between matching joints. Preserve the bone's cross-section.
        Vector3 Segment(Vector3 p, Vector3 a, Vector3 b, string first, string last)
        {
            var v = b-a;
            var d = Joint(last)-Joint(first);
            float t = Vector3.Dot(p-a,v)/v.sqrMagnitude;
            return Joint(first) + d*t + Quaternion.FromToRotation(v,d)*((p-a-t*v)*1.9f);
        }

        public Vector3 Fit(Vector3 p, out BoneWeight weight)
        {
            float sign = p.x >= 0 ? 1 : -1, x = Mathf.Abs(p.x);
            string side = sign > 0 ? "Right" : "Left";
            Vector3 shoulder = new Vector3(sign*.094f,.286f,-.031f);
            Vector3 elbow = new Vector3(sign*.237f,.281f,-.031f);
            Vector3 wrist = new Vector3(sign*.374f,.284f,-.031f);
            Vector3 hip = new Vector3(sign*.045f,.028f,-.028f);
            Vector3 knee = new Vector3(sign*.056f,-.215f,-.027f);
            Vector3 ankle = new Vector3(sign*.053f,-.422f,-.032f);
            int first, second;
            float mix;
            Vector3 A, B;
            float Blend(float x0,float x1,float v) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(x0,x1,v));
            Vector3 trunk = new Vector3(p.x*1.91f, (p.y+.47f)*1.92f, (p.z+.027f)*1.91f-.046f);
            if (x>.079f && p.y>.249f && p.y<.329f)
            {
                Vector3 upper=Segment(p,shoulder,elbow,side+"Arm",side+"ForeArm");
                Vector3 fore=Segment(p,elbow,wrist,side+"ForeArm",side+"Hand");
                if (x<.126f)
                {
                    first=Id(side+"Shoulder");second=Id(side+"Arm");
                    mix=Blend(.081f,.118f,x);A=trunk;B=upper;
                }
                else if (x<.32f)
                {
                    first=Id(side+"Arm");second=Id(side+"ForeArm");
                    mix=Blend(.228f,.249f,x);A=upper;B=fore;
                }
                else
                {
                    first=Id(side+"ForeArm");second=Id(side+"Hand");
                    mix=Blend(.357f,.381f,x);A=fore;
                    Vector3 offset=p-wrist;
                    float extension=sign*offset.x;
                    if(extension>.040f)
                    {
                        float angle=(extension-.040f)/.066f*2.75f;
                        offset.x=sign*(.040f+.022f*Mathf.Sin(angle));
                        offset.z+=.024f*(1-Mathf.Cos(angle));
                    }
                    var rotation=Quaternion.FromToRotation(sign*Vector3.right,rest[second].GetColumn(1));
                    B=Joint(side+"Hand")+rotation*(offset*1.9f);
                }
            }
            else if (p.y<.055f && x>.012f)
            {
                hip.x=sign*.072f;knee.y=-.186f; knee.x=sign*.044f;
                Vector3 thigh=Segment(p,hip,knee,side+"UpLeg",side+"Leg");
                Vector3 shin=Segment(p,knee,ankle,side+"Leg",side+"Foot");
                if(p.y>-.08f)
                {
                    first=Id("Hips");second=Id(side+"UpLeg");
                    mix=Blend(.042f,-.025f,p.y)*Blend(.027f,.059f,x);
                    A=trunk;B=thigh;
                }
                else if(p.y>-.35f)
                {
                    first=Id(side+"UpLeg");second=Id(side+"Leg");
                    mix=Blend(knee.y+.024f,knee.y-.024f,p.y);
                    A=thigh;B=shin;
                }
                else
                {
                    first=Id(side+"Leg");second=Id(side+"Foot");
                    mix=Blend(ankle.y+.011f,ankle.y-.011f,p.y);
                    A=shin;B=Joint(side+"Foot")+(p-ankle)*2.13f;
                }
            }
            else
            {
                string[] names={"Hips","Spine02","Spine01","Spine","neck","Head"};
                float[] jointY={.093f,.155f,.219f,.311f,.337f};
                int i=0;
                while(i+1<jointY.Length && p.y>jointY[i]+.015f) i++;
                first=Id(names[i]);second=Id(names[i+1]);
                mix=Blend(jointY[i]-.015f,jointY[i]+.015f,p.y);A=B=trunk;
            }
            weight=mix<=.5f ?
                new BoneWeight{boneIndex0=first,boneIndex1=second,weight0=1-mix,weight1=mix} :
                new BoneWeight{boneIndex0=second,boneIndex1=first,weight0=mix,weight1=1-mix};
            return Vector3.Lerp(A,B,mix);
        }
    }

    public static string Run()
    {
        var source=AssetDatabase.LoadAssetAtPath<GameObject>(Minion);
        var model=source.GetComponentInChildren<Animator>();
        var skin=source.GetComponentsInChildren<SkinnedMeshRenderer>().Single(s=>s.name=="char1");
        var bind=new Binding(model.transform,skin);
        var original=AssetDatabase.LoadAssetAtPath<Mesh>(Cast+"Skeleton.asset");
        var sword=AssetDatabase.LoadAssetAtPath<Mesh>(Cast+"Sword.asset");
        var positions=new Vector3[original.vertexCount+sword.vertexCount];
        var weights=new BoneWeight[positions.Length];
        using (var input=new BinaryReader(File.OpenRead("Temp/CryptSentryRest.bin")))
        {
            if (input.BaseStream.Length!=original.vertexCount*12) throw new InvalidDataException("Rest topology mismatch");
            for (int i=0;i<original.vertexCount;i++)
                positions[i]=bind.Fit(new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle()),out weights[i]);
        }
        var grip=source.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Weapon_RustyBlade");
        int hand=bind.Id("RightHand");
        var socket=bind.rest[hand]*Matrix4x4.TRS(grip.localPosition,grip.localRotation,grip.localScale);
        var axis=new Vector3(.047f,.164f,.064f).normalized;
        var width=Vector3.Cross(axis,Vector3.forward).normalized;
        var depth=Vector3.Cross(axis,width);
        Vector3 origin=new Vector3(.306f,-.286f,.417f)+.093f*axis;
        var blade=sword.vertices;
        for(int i=0;i<blade.Length;i++)
        {
            var delta=blade[i]-origin;
            var local=new Vector3(Vector3.Dot(width,delta),Vector3.Dot(axis,delta)*1.42f,-Vector3.Dot(depth,delta));
            positions[original.vertexCount+i]=socket.MultiplyPoint3x4(local);
            weights[original.vertexCount+i]=new BoneWeight{boneIndex0=hand,weight0=1};
        }
        var triangles=original.triangles;
        for(int i=0;i<triangles.Length;i+=3) (triangles[i],triangles[i+2])=(triangles[i+2],triangles[i]);
        string meshPath=Cast+"SentrySkin.asset";
        var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        bool create=mesh==null;
        if(create) mesh=new Mesh{name="SentrySkin"};
        else mesh.Clear();
        mesh.vertices=positions;
        mesh.uv=original.uv.Concat(sword.uv).ToArray();
        mesh.colors32=original.colors32.Concat(sword.colors32).ToArray();
        mesh.boneWeights=weights;
        mesh.bindposes=bind.rest.Select(m=>m.inverse).ToArray();
        mesh.triangles=triangles.Concat(sword.triangles.Select(i=>i+original.vertexCount)).ToArray();
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        if(create) AssetDatabase.CreateAsset(mesh,meshPath);
        else EditorUtility.SetDirty(mesh);
        AssetDatabase.SaveAssetIfDirty(mesh);

        var preview=EditorSceneManager.NewPreviewScene();
        try
        {
            var root=new GameObject("SentryRig");
            SceneManager.MoveGameObjectToScene(root,preview);
            var clones=new Dictionary<Transform, Transform>{{model.transform,root.transform}};
            Transform CloneBone(Transform t)
            {
                if(clones.TryGetValue(t,out var copy)) return copy;
                var parent=CloneBone(t.parent);
                copy=new GameObject(t.name).transform;
                copy.SetParent(parent,false);
                copy.SetLocalPositionAndRotation(t.localPosition,t.localRotation);copy.localScale=t.localScale;
                clones[t]=copy;return copy;
            }
            var renderer=root.AddComponent<SkinnedMeshRenderer>();
            renderer.bones=skin.bones.Select(CloneBone).ToArray();
            renderer.rootBone=CloneBone(skin.rootBone);
            renderer.sharedMesh=mesh;renderer.sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>(Cast+"CastPalette.mat");
            renderer.localBounds=new Bounds(new Vector3(0,1.12f,.12f),new Vector3(3.7f,3.5f,3.7f));
            var animator=root.AddComponent<Animator>();
            animator.avatar=model.avatar;animator.applyRootMotion=false;animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>("Assets/DakaDakaCryptStudy/CryptSentry.cs");
            var controller = root.AddComponent(script.GetClass());
            var settings = new SerializedObject(controller);
            settings.FindProperty("servitor").objectReferenceValue = AssetDatabase.LoadMainAssetAtPath("Assets/Emberdelve/Data/Enemy_HollowServitor.asset");
            var states = ((UnityEditor.Animations.AnimatorController)model.runtimeAnimatorController).layers[0].stateMachine.states;
            foreach (var pair in new[]{("idle","Idle"),("diagonal","Attack"),("overhead","Overhead")})
                settings.FindProperty(pair.Item1).objectReferenceValue = states.Single(s=>s.state.name==pair.Item2).state.motion;
            settings.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root,Cast+"SentryRig.prefab");
            AssetDatabase.SaveAssets();
            return mesh.vertexCount+" vertices, "+renderer.bones.Length+" joints";
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }
    }
}
