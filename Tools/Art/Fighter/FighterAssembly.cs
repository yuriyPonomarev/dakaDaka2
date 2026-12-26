// Editor-only builder. Run in an isolated project synchronized from the primary checkout.
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    public static class FighterAssembly
    {
        const string Dir = "Assets/Emberdelve/Art/Models/Fighter";
        const string FB = Dir + "/Fighter.fbx";
        const string Pre = Dir + "/Fighter.prefab";
        static string Short(string name) => name.Substring(name.LastIndexOf('|') + 1).Replace("A_Fighter_", "");
        static string Output => Path.Combine(Directory.GetCurrentDirectory(), "Logs/acceptance/fighter-build");
        static void Note(string s) { File.AppendAllText(Output+"/Report.txt",s+"\n"); Debug.Log("FIGHTER "+s); }
        static Texture2D Texture(string tail)
        {
            string path=Dir+"/Fighter_"+tail+".png";
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=tail=="Normal"?TextureImporterType.NormalMap:TextureImporterType.Default;
            importer.sRGBTexture=tail=="BaseColor";
            importer.alphaSource=TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency=false;
            importer.maxTextureSize=2048;
            importer.mipmapEnabled=true;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        static Material Surface()
        {
            var path=Dir+"/Fighter.mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m) { m=new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m,path); }
            var packed=Texture("Mask");
            m.SetTexture("_BaseMap",Texture("BaseColor"));
            m.SetTexture("_BumpMap",Texture("Normal"));
            m.SetTexture("_MetallicGlossMap",packed);
            m.SetTexture("_OcclusionMap",packed);
            m.SetFloat("_Metallic",1);m.SetFloat("_Smoothness",1);
            m.SetFloat("_Cull",0);
            foreach(string k in new[]{"_NORMALMAP","_METALLICSPECGLOSSMAP","_OCCLUSIONMAP"})m.EnableKeyword(k);
            EditorUtility.SetDirty(m);
            return m;
        }
        static void Require(bool ok,string message) { if(!ok)throw new InvalidOperationException(message); }

        static Dictionary<string,AnimationClip> Import()
        {
            var im=(ModelImporter)AssetImporter.GetAtPath(FB);
            im.materialImportMode=ModelImporterMaterialImportMode.None;
            im.useFileScale=true;im.globalScale=1;im.importAnimation=true;
            im.animationType=ModelImporterAnimationType.Generic;
            im.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;
            im.optimizeGameObjects=false;im.animationCompression=ModelImporterAnimationCompression.Off;
            im.importNormals=ModelImporterNormals.Import;
            im.importTangents=ModelImporterTangents.CalculateMikk;
            var defs=im.defaultClipAnimations;
            Note("FBX takes "+defs.Length+" "+string.Join(",",defs.Select(x=>x.name)));
            foreach(var d in defs)
            {
                string n=Short(d.name);
                d.name=n; d.loopTime=n.StartsWith("Idle_")||n.StartsWith("Walk_")||n.StartsWith("Run_")||
                    n.StartsWith("Crouch_Walk_")||n=="Crouch_Idle"||n=="Sprint_F"||n=="Guard_Hold"||n.EndsWith("_Loop")||n=="Torch_Hold";
                d.keepOriginalOrientation=true;d.keepOriginalPositionY=true;d.keepOriginalPositionXZ=true;
                d.lockRootRotation=true;d.lockRootHeightY=true;d.lockRootPositionXZ=true;
            }
            im.clipAnimations=defs;im.SaveAndReimport();
            var clips=AssetDatabase.LoadAllAssetsAtPath(FB).OfType<AnimationClip>()
                .Where(x=>!x.name.StartsWith("__preview__")).ToDictionary(x=>Short(x.name));
            Require(clips.Count==65&&clips.ContainsKey("Idle_SwordShield"),"Clip export incomplete");
            return clips;
        }
        static AnimatorController Controller(Dictionary<string,AnimationClip> clips)
        {
            string path=Dir+"/Fighter.controller";
            var ctrl=AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if(!ctrl)ctrl=AnimatorController.CreateAnimatorControllerAtPath(path);
            var sm=ctrl.layers[0].stateMachine;
            int i=0;
            foreach(var pair in clips.OrderBy(k=>k.Key))
            {
                var state=sm.states.Select(a=>a.state).FirstOrDefault(s=>s.name==pair.Key);
                if(!state)state=sm.AddState(pair.Key,new Vector3(320+255*(i%6),60+70*(i/6),0));
                state.motion=pair.Value;
                if(pair.Key=="Idle_SwordShield")sm.defaultState=state;
                i++;
            }
            // The preview graph stays separate from the network character controller.
            if(ctrl.parameters.Length==0)
            {
                ctrl.AddParameter("LocalX",AnimatorControllerParameterType.Float);
                ctrl.AddParameter("LocalZ",AnimatorControllerParameterType.Float);
                ctrl.AddParameter("Crouch",AnimatorControllerParameterType.Bool);
                ctrl.AddParameter("Combo",AnimatorControllerParameterType.Trigger);
                ctrl.AddParameter("Guard",AnimatorControllerParameterType.Bool);
                AnimatorState Tree(string name,bool low)
                {
                    var bt=new BlendTree{name=name,blendType=BlendTreeType.FreeformDirectional2D,blendParameter="LocalX",blendParameterY="LocalZ"};
                    AssetDatabase.AddObjectToAsset(bt,ctrl);
                    bt.AddChild(clips[low?"Crouch_Idle":"Idle_SwordShield"],Vector2.zero);
                    var dirs=new[]{"F","FR","R","BR","B","BL","L","FL"};
                    for(int j=0;j<8;j++)
                    {
                        float a=j*Mathf.PI/4;
                        var v=new Vector2(Mathf.Sin(a),Mathf.Cos(a));
                        if(low)bt.AddChild(clips["Crouch_Walk_"+dirs[j]],1.7f*v);
                        else
                        {
                            bt.AddChild(clips["Walk_"+dirs[j]],1.5f*v);
                            bt.AddChild(clips["Run_"+dirs[j]],4.3f*v);
                        }
                    }
                    var state=sm.AddState(name,new Vector3(20,low?400:250,0));
                    state.motion=bt;return state;
                }
                var main=Tree("Move",false);var low=Tree("Crouched",true);
                sm.defaultState=main;
                AnimatorState State(string n)=>sm.states.First(q=>q.state.name==n).state;
                void Link(AnimatorState a,AnimatorState b,string flag=null,bool on=true)
                {
                    var t=a.AddTransition(b);t.hasExitTime=flag==null;t.hasFixedDuration=true;
                    t.exitTime=1;t.duration=flag==null?0:.075f;
                    if(flag!=null)t.AddCondition(on?AnimatorConditionMode.If:AnimatorConditionMode.IfNot,0,flag);
                }
                Link(main,low,"Crouch");Link(low,main,"Crouch",false);
                Link(main,State("Attack_01"),"Combo");
                Link(State("Attack_01"),State("Attack_02"));Link(State("Attack_02"),State("Attack_03"));
                Link(State("Attack_03"),main);
                Link(main,State("Guard_Raise"),"Guard");Link(State("Guard_Raise"),State("Guard_Hold"));
                Link(State("Guard_Hold"),State("Guard_Lower"),"Guard",false);Link(State("Guard_Lower"),main);
            }
            else sm.defaultState=sm.states.First(s=>s.state.name=="Move").state;
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }
        static void BuildAvatar(GameObject obj)
        {
            var names=new Dictionary<string,string>{{"Hips","pelvis"},{"Spine","spine_01"},{"Chest","spine_03"},{"UpperChest","spine_05"},{"Neck","neck_01"},{"Head","head"}};
            foreach(var s in new[]{"Left","Right"})
            {
                string suffix=s=="Left"?"_l":"_r";
                string[] traits={"Shoulder","UpperArm","LowerArm","Hand","UpperLeg","LowerLeg","Foot","Toes"};
                string[] bones={"clavicle","upperarm","lowerarm","hand","thigh","calf","foot","ball"};
                for(int j=0;j<bones.Length;j++)names[s+traits[j]]=bones[j]+suffix;
                foreach(string digit in new[]{"Thumb","Index","Middle","Ring","Little"})
                {
                    int j=1;
                    foreach(string part in new[]{"Proximal","Intermediate","Distal"})
                        names[s+" "+digit+" "+part]=(digit=="Little"?"pinky":digit.ToLowerInvariant())+"_0"+(j++)+suffix;
                }
            }
            var bonesAll=obj.GetComponentsInChildren<Transform>(true);
            var positions=bonesAll.Select(t=>t.localPosition).ToArray();
            var rotations=bonesAll.Select(t=>t.localRotation).ToArray();
            var neutral=new Dictionary<Transform,Matrix4x4>();
            foreach(var renderer in obj.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var bind=renderer.sharedMesh.bindposes;
                var bones=renderer.bones;
                for(int j=0;j<bones.Length;j++)neutral[bones[j]]=renderer.transform.localToWorldMatrix*bind[j].inverse;
            }
            foreach(var t in bonesAll)if(neutral.TryGetValue(t,out var rest))t.SetPositionAndRotation(rest.GetColumn(3),rest.rotation);
            Transform Bone(string n)=>bonesAll.First(b=>b.name==n);
            foreach(string side in new[]{"_l","_r"})
            {
                var direction=side=="_l"?Vector3.left:Vector3.right;
                var upper=Bone("upperarm"+side);var lower=Bone("lowerarm"+side);var hand=Bone("hand"+side);
                upper.rotation=Quaternion.FromToRotation(lower.position-upper.position,direction)*upper.rotation;
                lower.rotation=Quaternion.FromToRotation(hand.position-lower.position,direction)*lower.rotation;
            }
            var desc=new HumanDescription{
                human=names.Where(k=>HumanTrait.BoneName.Contains(k.Key)).Select(k=>new HumanBone{
                    humanName=k.Key,boneName=k.Value,limit=new HumanLimit{useDefaultValues=true}}).ToArray(),
                skeleton=bonesAll.Select(t=>new SkeletonBone{name=t.name,position=t.localPosition,rotation=t.localRotation,scale=t.localScale}).ToArray(),
                upperArmTwist=.5f,lowerArmTwist=.5f,upperLegTwist=.5f,lowerLegTwist=.5f,armStretch=.05f,legStretch=.05f};
            var av=AvatarBuilder.BuildHumanAvatar(obj,desc);
            Note("Avatar Humanoid "+(av&&av.isValid&&av.isHuman)+" mappings "+desc.human.Length);
            for(int i=0;i<bonesAll.Length;i++){bonesAll[i].localPosition=positions[i];bonesAll[i].localRotation=rotations[i];}
            Require(av&&av.isValid&&av.isHuman,"Humanoid avatar build failed");
            av.name="FighterHumanoid";
            string path=Dir+"/FighterHumanoid.asset";
            var old=AssetDatabase.LoadAssetAtPath<Avatar>(path);
            if(old)EditorUtility.CopySerialized(av,old);else AssetDatabase.CreateAsset(av,path);
        }

        static Renderer[] Meshes(GameObject go) => go.GetComponentsInChildren<Renderer>(true);
        static void Configure(GameObject go, Material mat, AnimatorController controller)
        {
            var a=go.GetComponent<Animator>();
            if(!a)a=go.AddComponent<Animator>();
            a.runtimeAnimatorController=controller;
            a.applyRootMotion=false;
            var lods=go.AddComponent<LODGroup>();
            var data=new List<LOD>();
            var all=Meshes(go);
            Require(all.Length==42,"Expected 42 meshes, got "+all.Length);
            for(int i=0;i<3;i++)
            {
                var group=all.Where(r=>(r.name.EndsWith("_L1")?1:r.name.EndsWith("_L2")?2:0)==i).ToArray();
                var tris=0;
                foreach(var r in group)
                {
                    var skin=(SkinnedMeshRenderer)r;
                    skin.sharedMaterial=mat;
                    skin.updateWhenOffscreen=true;
                    tris+=skin.sharedMesh.triangles.Length/3;
                    r.gameObject.SetActive(!r.name.StartsWith("Body_"));
                }
                Note("LOD "+i+" parts="+group.Length+" triangles="+tris);
                Require(group.Length==14 && tris<=new[]{20000,10800,4870}[i],"Geometry budget");
                data.Add(new LOD(new[]{.39f,.148f,.003f}[i],group));
            }
            foreach(var set in all.GroupBy(r=>r.name.Replace("_L1","").Replace("_L2","")))
            {
                var holder=new GameObject("Slot_"+set.Key);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(holder,go.scene);
                holder.transform.SetParent(go.transform,false);
                foreach(var r in set){r.transform.SetParent(holder.transform,true);r.gameObject.SetActive(true);}
                holder.SetActive(!set.Key.StartsWith("Body_"));
            }
            lods.SetLODs(data.ToArray());lods.RecalculateBounds();
            Note("Scale "+go.transform.localScale+" bones "+go.GetComponentsInChildren<Transform>(true).Length);
            var anchors=go.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("Socket_")).ToArray();
            foreach(var t in anchors)Note(t.name+" "+t.parent.name+" "+t.position.ToString("F4"));
            Require(anchors.Length==6,"Socket count");
        }
        static void Verify(GameObject go, Dictionary<string,AnimationClip> clips)
        {
            var groups=go.GetComponent<LODGroup>().GetLODs();
            var parts=groups[0].renderers.ToDictionary(r=>r.name);
            string[] slots={"Head","Chest","Legs","Hands","Feet","Back"};
            for(int mask=0;mask<64;mask++)
            {
                foreach(var group in groups)
                {
                    foreach(var r in group.renderers)
                    {
                        string n=r.name.Replace("_L1","").Replace("_L2","");
                        var slot=Array.IndexOf(slots,n.Replace("Body_",""));
                        if(slot>=0)r.transform.parent.gameObject.SetActive(((mask&(1<<slot))!=0)!=n.StartsWith("Body_"));
                    }
                    Require(group.renderers.Count(r=>r.transform.parent.gameObject.activeSelf)==8+((mask&1)>0?1:0)+((mask&32)>0?1:0),"Mask mismatch");
                }
            }
            Note("64 masks x 3 LOD group membership OK");
            var joint=go.GetComponentsInChildren<Transform>(true).GroupBy(t=>t.name).ToDictionary(g=>g.Key,g=>g.First());
            var weapon=joint["Socket_Weapon_R"];
            var mesh=new Mesh();
            int samples=0;float best=0;
            foreach(var a in clips.Values)
            {
                Vector3 start=Vector3.zero;
                for(int k=0;k<=4;k++)
                {
                    a.SampleAnimation(go,k*.25f*a.length);
                    ((SkinnedMeshRenderer)parts["Sword"]).BakeMesh(mesh);
                    Require(mesh.vertexCount>0&&float.IsFinite(mesh.bounds.center.x),"Invalid sampled mesh "+a.name);
                    if(k==0)start=weapon.position;
                    else if(a.name=="Attack_01")best=Mathf.Max(best,Vector3.Distance(start,weapon.position));
                    samples++;
                }
            }
            Note("Samples "+samples+", attack grip travel "+best);
            // Read the blade axis from the actual skinned tip rather than the socket rotation.
            float worstGrip=0, minTip=10, maxTip=0, maxDelta=0;
            int gripSamples=0;
            var swordRenderer=(SkinnedMeshRenderer)parts["Sword"];
            foreach(var pair in clips.Where(k=>k.Key.StartsWith("Attack_")||k.Key.StartsWith("Recover_")))
            {
                var clip=pair.Value;
                int steps=Mathf.RoundToInt(clip.length*120);
                for(int frame=0;frame<=steps;frame++)
                {
                    clip.SampleAnimation(go,frame*clip.length/steps);
                    swordRenderer.BakeMesh(mesh);
                    int n=0;Vector3 tip=Vector3.zero;
                    foreach(var vertex in mesh.vertices)
                    {
                        Vector3 point=swordRenderer.transform.TransformPoint(vertex);
                        if((point-weapon.position).sqrMagnitude<.94f*.94f)continue;
                        n++;tip+=point;
                    }
                    if(n==0){Note("Tip missing on "+pair.Key);break;}
                    var blade=tip/n-weapon.position;
                    minTip=Mathf.Min(minTip,blade.magnitude);maxTip=Mathf.Max(maxTip,blade.magnitude);
                    var palm=joint["middle_01_r"].position-joint["hand_r"].position;
                    worstGrip=Mathf.Max(worstGrip,Mathf.Abs(90-Vector3.Angle(palm,blade)));
                    maxDelta=Mathf.Max(maxDelta,Mathf.Abs(.95f-blade.magnitude));
                    gripSamples++;
                }
            }
            Note("Grip 120 Hz samples="+gripSamples+" min/max length="+minTip+"/"+maxTip+
                " deviation deg="+worstGrip+" length error mm="+(maxDelta*1000));
            // Skin each part once per key pose and compute the bounds of all 64 equipment subsets.
            int checkedPoses=0;
            foreach(string clipName in new[]{"Idle_SwordShield","Crouch_Idle","Guard_Hold","Attack_01","Attack_03"})
            {
                float time=clipName=="Attack_01"?.35f:clipName=="Attack_03"?.69f:0;
                clips[clipName].SampleAnimation(go,time);
                foreach(var group in groups)
                {
                    var boxes=new Dictionary<string,Bounds>();
                    foreach(var r in group.renderers.Cast<SkinnedMeshRenderer>())
                    {
                        r.transform.parent.gameObject.SetActive(true);
                        r.BakeMesh(mesh);
                        var vs=mesh.vertices;
                        Require(vs.Length>0,"Empty skinned part");
                        var box=new Bounds(r.transform.TransformPoint(vs[0]),Vector3.zero);
                        foreach(var p in vs)box.Encapsulate(r.transform.TransformPoint(p));
                        Require(float.IsFinite(box.size.sqrMagnitude)&&box.size.sqrMagnitude>0,"Invalid skin");
                        boxes[r.name.Replace("_L1","").Replace("_L2","")]=box;
                        r.transform.parent.gameObject.SetActive(!r.name.StartsWith("Body_"));
                    }
                    for(int mask=0;mask<64;mask++)
                    {
                        var bounds=boxes["Portrait"];
                        foreach(var pair in boxes)
                        {
                            int idx=Array.IndexOf(slots,pair.Key.Replace("Body_",""));
                            if(idx<0||(((mask>>idx)&1)!=0)!=pair.Key.StartsWith("Body_"))bounds.Encapsulate(pair.Value);
                        }
                        Require(bounds.size.y>1&&bounds.size.y<3.6f&&bounds.size.x<3.6f,"Unreasonable bounds "+clipName+" "+bounds);
                        checkedPoses++;
                    }
                }
            }
            Note("Equipment bounds verified "+checkedPoses+" combinations across 5 poses, 3 LOD");

            Require(best>.15f&&best<1.6f,"Attack playback");
            clips["Idle_SwordShield"].SampleAnimation(go,0);
            foreach(string k in new[]{"foot_l","foot_r","head","hand_r","Socket_Eyes"})Note("Ready "+k+" "+joint[k].position.ToString("F3"));
            float height=joint["head"].position.y-joint["foot_r"].position.y;
            Require(height>1.3f&&height<1.85f,"Scale");
            Object.DestroyImmediate(mesh);
            go.GetComponent<LODGroup>().ForceLOD(0);
            Require(joint["hand_r"].position.x>0&&joint["Socket_Eyes"].position.z>0,"Facing must be +Z");
            var snapshot=new Dictionary<SkinnedMeshRenderer,Mesh>();
            var hideHead=new List<GameObject>();
            foreach(var r in groups[0].renderers.Cast<SkinnedMeshRenderer>())
            {
                if(!r.transform.parent.gameObject.activeSelf)continue;
                var baked=new GameObject("Sample_"+r.name);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(baked,go.scene);
                if(r.name=="Portrait"||r.name=="Head")hideHead.Add(baked);
                baked.transform.SetPositionAndRotation(r.transform.position,r.transform.rotation);
                var m=new Mesh();snapshot[r]=m;
                baked.AddComponent<MeshFilter>().sharedMesh=m;
                baked.AddComponent<MeshRenderer>().sharedMaterial=r.sharedMaterial;
                r.enabled=false;
            }
            foreach(var r in groups.Skip(1).SelectMany(g=>g.renderers))r.enabled=false;
            var camera=new GameObject("Review").AddComponent<Camera>();
            camera.scene=go.scene;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.074f,.095f,.12f);
            camera.orthographic=true;
            camera.orthographicSize=1.18f;
            camera.nearClipPlane=.02f;
            camera.farClipPlane=25;
            var target=new RenderTexture(720,840,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            camera.targetTexture=target;
            var page=new Texture2D(720,840,TextureFormat.RGB24,false);
            var light=new GameObject("Key").AddComponent<Light>();
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(light.gameObject,go.scene);
            light.type=LightType.Directional;light.intensity=2.2f;
            var center=Vector3.up*1.04f;
            float forward=Mathf.Sign(joint["Socket_Weapon_R"].position.z);
            camera.transform.position=center+new Vector3(-1.3f,.62f,5*forward);
            camera.transform.LookAt(center);
            light.transform.rotation=Quaternion.LookRotation(new Vector3(1,-2,-3*forward));
            var fpTarget=new RenderTexture(1280,720,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var fpPage=new Texture2D(1280,720,TextureFormat.RGB24,false);
            var fp=new GameObject("Eyes").AddComponent<Camera>();
            fp.scene=go.scene;fp.clearFlags=CameraClearFlags.SolidColor;
            fp.backgroundColor=camera.backgroundColor;fp.nearClipPlane=.02f;fp.farClipPlane=20;
            fp.targetTexture=fpTarget;fp.aspect=16f/9;fp.fieldOfView=68;
            var studio=camera.transform.position;
            foreach(string k in new[]{"Idle_SwordShield","Attack_01","Guard_Hold","Crouch_Idle"})
            {
                clips[k].SampleAnimation(go,k=="Attack_01"?.41f:0);
                foreach(var pair in snapshot){pair.Key.BakeMesh(pair.Value);pair.Value.RecalculateBounds();}
                foreach(var head in hideHead)head.SetActive(true);
                camera.targetTexture=target;
                camera.orthographic=true;camera.aspect=720f/840;
                camera.transform.position=studio;
                camera.transform.LookAt(center);
                camera.Render();
                RenderTexture.active=target;
                page.ReadPixels(new Rect(0,0,720,840),0,0);page.Apply();
                File.WriteAllBytes(Output+"/"+k+".png",page.EncodeToPNG());
                foreach(var head in hideHead)head.SetActive(false);
                fp.transform.SetPositionAndRotation(joint["Socket_Eyes"].position,Quaternion.identity);
                var projected=snapshot[swordRenderer].vertices.Select(v=>fp.WorldToViewportPoint(swordRenderer.transform.TransformPoint(v)))
                    .Count(p=>p.z>.02f&&p.x>0&&p.x<1&&p.y>0&&p.y<1);
                Note(k+" eye "+fp.transform.position.ToString("F4")+" projected sword vertices "+projected);
                fp.Render();
                fp.Render();
                RenderTexture.active=fpTarget;
                fpPage.ReadPixels(new Rect(0,0,1280,720),0,0);fpPage.Apply();
                File.WriteAllBytes(Output+"/"+k+"_FP.png",fpPage.EncodeToPNG());
                RenderTexture.active=null;
            }
            camera.targetTexture=null;Object.DestroyImmediate(target);Object.DestroyImmediate(page);
            fp.targetTexture=null;Object.DestroyImmediate(fp.gameObject);
            Object.DestroyImmediate(fpTarget);Object.DestroyImmediate(fpPage);
            Object.DestroyImmediate(camera.gameObject);Object.DestroyImmediate(light.gameObject);
        }
        public static void Run()
        {
            Require(Application.isBatchMode && !EditorApplication.isPlaying && Directory.GetCurrentDirectory().Replace('\\','/').EndsWith("/review",StringComparison.OrdinalIgnoreCase),"Run on the review mirror");
            Directory.CreateDirectory(Output);
            File.WriteAllText(Output+"/Report.txt","");
            var clips=Import();
            var renderMat=Surface();
            var controller=Controller(clips);
            var sc=EditorSceneManager.NewPreviewScene();
            try
            {
                var obj=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(FB),sc);
                PrefabUtility.UnpackPrefabInstance(obj,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
                obj.name="FighterRig";
                var root=new GameObject("Fighter");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root,sc);
                obj.transform.SetParent(root.transform,false);
                obj.transform.localRotation=Quaternion.Euler(0,180,0);
                Configure(obj,renderMat,controller);
                BuildAvatar(obj);
                var prefab=PrefabUtility.SaveAsPrefabAsset(root,Pre);
                Require(prefab!=null,"Missing prefab");
                AssetDatabase.SaveAssets();
                Object.DestroyImmediate(root);
                root=(GameObject)PrefabUtility.InstantiatePrefab(prefab,sc);
                Verify(root.transform.Find("FighterRig").gameObject,clips);
                AssetDatabase.ExportPackage(Dir,Output+"/Fighter.unitypackage",ExportPackageOptions.Recurse);
                Note("PASS");
            }
            finally { EditorSceneManager.ClosePreviewScene(sc); }
        }
    }
}
