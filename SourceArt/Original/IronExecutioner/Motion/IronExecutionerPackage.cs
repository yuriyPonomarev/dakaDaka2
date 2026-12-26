// Edit-mode package export for the locked, disposable verification mirror.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using IronExecutionerMotion;
using Emberdelve.Core;
using Emberdelve.Combat;
using Emberdelve.Data;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class IronExecutionerPackage
{
    const string Dir = "Assets/IronExecutionerMotion";
    const string Source = "SourceArt/Original/IronExecutioner/Motion/";
    const string Model = Dir + "/IronExecutioner_Motion.fbx";
    static readonly Dictionary<string,int> Lengths = new Dictionary<string,int> {
        {"Idle",60},{"Run",32},{"Spin",82},{"Diagonal",70},{"Overhead",101},{"DashThrust",50},{"Death",72} };
    static Texture2D Texture(string suffix, bool srgb)
    {
        var path = Dir + "/IronExecutioner_" + suffix + ".png";
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.sRGBTexture = srgb;
        ti.alphaIsTransparency = false;
        ti.maxTextureSize = 2048;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    // Retain full travel in the exchange files. In Unity move the actor once,
    // from the same sampled curve, so a wall can truncate the lunge.
    static AnimationClip BakeDash(GameObject actor, AnimationClip clip, SkinnedMeshRenderer skin, List<string> report)
    {
        var root=actor.GetComponentsInChildren<Transform>().Single(x=>x.name=="Root");
        var sword=actor.GetComponentsInChildren<Transform>().Single(x=>x.name=="Greatsword");
        var offsets=new Vector3[101]; var guards=new Vector3[101]; var tips=new Vector3[101];
        var rest=skin.sharedMesh.vertices; var w=skin.sharedMesh.boneWeights;
        int bone=Array.IndexOf(skin.bones,sword);
        var bind=skin.sharedMesh.bindposes[bone];
        var blade=Enumerable.Range(0,rest.Length).Where(i=>w[i].boneIndex0==bone && w[i].weight0>.99f)
            .Select(i=>bind.MultiplyPoint3x4(rest[i])).ToArray();
        float length=blade.Max(v=>v.magnitude);
        var edge=blade.Where(v=>v.magnitude>=length*.995f).ToArray();
        Vector3 tip=edge.Aggregate(Vector3.zero,(a,v)=>a+v)/edge.Length;
        var fixedClip=UnityEngine.Object.Instantiate(clip);
        fixedClip.name="DashThrust";
        var bindings=AnimationUtility.GetCurveBindings(clip).Where(b=>b.type==typeof(Transform)
            && (b.path=="Root" || b.path.EndsWith("/Root")) && b.propertyName.StartsWith("m_LocalPosition.")).ToArray();
        if(bindings.Length==0) throw new Exception("No imported translation tracks for Root");
        foreach(var b in bindings)
            AnimationUtility.SetEditorCurve(fixedClip,b,AnimationCurve.Constant(0,clip.length,AnimationUtility.GetEditorCurve(clip,b).Evaluate(0)));
        AssetDatabase.CreateAsset(fixedClip,Dir+"/DashThrust.anim");
        Vector3 zero=default;
        for(int i=0;i<101;i++)
        {
            clip.SampleAnimation(actor,i/60f);
            var position=actor.transform.InverseTransformPoint(root.position);
            if(i==0)zero=position;
            offsets[i]=position-zero;
            var world=actor.transform.InverseTransformPoint(sword.TransformPoint(tip));
            fixedClip.SampleAnimation(actor,i/60f);
            guards[i]=actor.transform.InverseTransformPoint(sword.position);
            tips[i]=actor.transform.InverseTransformPoint(sword.TransformPoint(tip));
            if((world-tips[i]-offsets[i]).magnitude>.0005f)throw new Exception("Root translation duplicated at "+i);
        }
        var dir=offsets[100].normalized;
        if(Mathf.Abs(offsets[100].magnitude-1.8f)>.001f || offsets[24].magnitude>.001f ||
            (offsets[48]-offsets[100]).magnitude>.001f || Vector3.Dot(dir,tips[42])<2f)
            throw new Exception("Bad travel "+offsets[100]+" tip "+tips[42]);
        var dash=actor.AddComponent<IronExecutionerDash>();
        dash.SetSamples(offsets,guards,tips);
        report.Add($"Dash root {offsets[100]:F4}, reach {(tips[48]+offsets[48]):F4}, active ticks 30..48");
        return fixedClip;
    }
    // With a real falling sword, clear the pommel by opening the left elbow.
    // Keep this on the Unity clip so animation sampling cannot accumulate an offset.
    static AnimationClip FreePommel(GameObject actor, AnimationClip src)
    {
        var elbow=actor.GetComponentsInChildren<Transform>().Single(b=>b.name=="LowerArm_L");
        string path=AnimationUtility.CalculateTransformPath(elbow,actor.transform);
        var curves=Enumerable.Range(0,4).Select(i=>new AnimationCurve()).ToArray();
        for(int frame=0;frame<=144;frame++)
        {
            float t=frame/60f;
            src.SampleAnimation(actor,t);
            float open=Mathf.SmoothStep(0,1,(frame-18)/3f)*Mathf.SmoothStep(0,1,(34-frame)/10f);
            elbow.rotation=Quaternion.AngleAxis(-6*open,actor.transform.up)*elbow.rotation;
            Quaternion q=elbow.localRotation;
            for(int j=0;j<4;j++)curves[j].AddKey(t,q[j]);
        }
        var result=UnityEngine.Object.Instantiate(src);
        result.name="Death";
        var bindings="xyzw".Select(axis=>EditorCurveBinding.FloatCurve(path,typeof(Transform),"m_LocalRotation."+axis)).ToArray();
        AnimationUtility.SetEditorCurves(result,bindings,curves);
        result.EnsureQuaternionContinuity();
        AssetDatabase.CreateAsset(result,Dir+"/Death.anim");
        return result;
    }

    static void CheckDash(GameObject prefab,List<string> report,bool daka)
    {
        var world=new GameObject("Isolated thrust check");
        var actor=UnityEngine.Object.Instantiate(prefab,world.transform);
        var dash=actor.GetComponent<IronExecutionerDash>();
        var victim=new GameObject("Player marker");
        victim.transform.SetParent(world.transform);
        victim.AddComponent<SphereCollider>().radius=.23f;
        victim.AddComponent<BoxCollider>().size=new Vector3(.3f,.3f,.3f);
        var target=victim.AddComponent<IronDashTarget>();
        var wall=new GameObject("Occluder");
        wall.transform.SetParent(world.transform);
        wall.AddComponent<BoxCollider>().size=new Vector3(3,3,.12f);
        var start=new Vector3(152,12,171);
        actor.transform.position=start;
        Vector3 travel=actor.transform.rotation*dash.Travel;
        dash.Cancel();
        if(Mathf.Abs(travel.magnitude-1.8f)>.002f)throw new Exception("Invalid dash distance "+travel);
        var forward=travel.normalized;
        var side=Vector3.Cross(Vector3.up,forward);
        var auth=world.AddComponent<LocalCombatAuthority>();
        var bridge=actor.GetComponent<IronExecutionerCombat>();
        var player=victim.AddComponent<DashTestPlayer>();
        player.hp=victim.AddComponent<HealthComponent>();
        player.CombatId=CombatRegistry.AllocateId();
        CombatRegistry.Register(player.CombatId,player);
        if(daka)
        {
            actor.GetComponent<HealthComponent>().Configure(100,0,0);
            bridge.Bind(auth);
        }
        try
        {
            foreach(var scenario in new[]{"side","wall","range","hit","slow"})
            {
                if(daka && scenario=="slow")continue;
                actor.transform.position=start;
                dash.Cancel();
                target.health=100;
                player.hp.Configure(100,0,0);
                victim.transform.position=start+Vector3.up*1.18f+forward*(scenario=="range"?5.1f:3.55f)
                    +side*(scenario=="side"?1.05f:0);
                wall.transform.position=start+forward*1.2f+Vector3.up*1.2f;
                wall.SetActive(scenario=="wall");
                Physics.SyncTransforms();
                int first=-1;
                float hp=100;
                int stride=scenario=="slow"?19:1;
                for(int i=0;i<101+stride;i+=stride)
                {
                    dash.Advance(Mathf.Min(1,i*.01f));
                    hp=daka?player.CurrentHealth:target.health;
                    if(hp<100 && first<0)first=i;
                    if(i<=24 && Vector3.Distance(start,actor.transform.position)>.001f)
                        throw new Exception("Windup advanced the body");
                    if(i<30 && hp<100)throw new Exception("Early damage");
                }
                float distance=Vector3.Distance(start,actor.transform.position);
                bool hit=scenario=="hit" || scenario=="slow";
                report.Add($"Dash {(daka?"authority":"practice")} {scenario} hp={hp:F2} first={first} travel={distance:F4}");
                if((hit && Mathf.Abs(hp-70)>.01f) || (!hit && hp!=100) ||
                   (scenario=="wall" ? distance>=.9f : Mathf.Abs(distance-1.8f)>.002f) ||
                   (scenario=="hit" && (first<30 || first>48)))
                    throw new Exception(report.Last()+" "+auth.LastAttackRejectReason);
            }
            if(daka && auth.AcceptedCount!=1)throw new Exception("Expected exactly one accepted strike");
            if(daka)
            {
                var animator=actor.GetComponent<Animator>();
                animator.Rebind();
                animator.Play("Base Layer.DashThrust",0,.25f);
                animator.Update(0f);
                dash.Cancel();
                dash.SampleAnimator();
                if(!dash.Active)throw new Exception("Test requires a live thrust");
                var before=actor.transform.position;
                bridge.ApplyDamage(new DamageInfo(101,before,forward,start,player.CombatId,player.Kind,
                    DamageType.Pierce,false,false,0));
                if(!bridge.IsDead || dash.Active)throw new Exception("Dash not cancelled on death");
                for(int f=0;f<170;f++)
                {
                    animator.Update(1f/60f);
                    dash.SampleAnimator();
                }
                var state=animator.GetCurrentAnimatorStateInfo(0);
                if(!state.IsName("Base Layer.Death") || state.loop || state.normalizedTime<1f ||
                   dash.TryDash() || (actor.transform.position-before).magnitude>.001f || auth.AcceptedCount!=1)
                    throw new Exception("Death must interrupt the thrust and remain at rest");
                report.Add("PASS lethal hit during dash -> Death -> hold, no further displacement or damage");
            }
            else
            {
                var animator=actor.GetComponent<Animator>();
                foreach(var source in new[]{"Idle","Run"})
                {
                    actor.transform.position=start;
                    actor.transform.rotation=Quaternion.Euler(0,source=="Run"?65f:0f,0);
                    var path=actor.transform.rotation*dash.Travel;
                    victim.transform.position=start+Vector3.up*1.18f+path.normalized*3.55f;
                    Physics.SyncTransforms();
                    target.health=100;
                    dash.Cancel();
                    animator.Rebind();
                    animator.Play("Base Layer."+source,0,0);
                    animator.SetBool("Running",source=="Run");
                    animator.Update(0f);
                    if(!dash.TryDash())throw new Exception("Cannot trigger from "+source);
                    int rate=source=="Run"?30:60;
                    bool seen=false;
                    for(int i=0;i<rate*2;i++)
                    {
                        animator.Update(1f/rate);
                        dash.SampleAnimator();
                        seen|=dash.Active;
                    }
                    float error=(actor.transform.position-start-path).magnitude;
                    report.Add($"Animator {source} {rate} Hz active={seen} end_error={error:F5} hp={target.health}");
                    if(!seen || dash.Active || error>.002f || target.health!=70)throw new Exception(report.Last());
                }
            }
        }
        finally
        {
            CombatRegistry.Unregister(player.CombatId,player);
            if(bridge)CombatRegistry.Unregister(bridge.CombatId,bridge);
            UnityEngine.Object.DestroyImmediate(world);
        }
    }

    static void ExportVariant(string output,string filename,bool daka)
    {
        var files=Directory.GetFiles(Dir).Select(x=>x.Replace('\\','/')).Where(x=>!x.EndsWith(".meta") &&
            !x.EndsWith("DashTestPlayer.cs") && (daka || !x.EndsWith("IronExecutionerCombat.cs"))).ToArray();
        AssetDatabase.ExportPackage(files.Concat(new[]{DebrisBaker.Script}).ToArray(),Path.Combine(output,filename),ExportPackageOptions.Default);
    }
    public static void Build()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
            !(Application.dataPath.Replace('\\','/').EndsWith("/DakaDaka_ci/Assets", StringComparison.OrdinalIgnoreCase) ||
              string.Equals(Application.dataPath.Replace('\\','/'),"D:/DakaDaka_mirrors/ci3/Assets",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Run only in the locked CI mirror.");
        if (!File.Exists(Dir+"/IronExecutionerDash.cs") || File.Exists(Model)) throw new IOException("Unexpected staging folder");
        var preview = EditorSceneManager.NewPreviewScene();
        string output = Path.GetFullPath("Logs/iron-executioner-export");
        Directory.CreateDirectory(output);
        try
        {
            // Runtime scripts already compiled in the locked mirror.
            foreach (var file in new[]{"IronExecutioner_Motion.fbx","IronExecutioner_BaseColor.png","IronExecutioner_MetallicSmoothness.png"})
                File.Copy(Source + file, Dir + "/" + file);
            AssetDatabase.ImportAsset(Model,ImportAssetOptions.ForceSynchronousImport);
            var mi = (ModelImporter) AssetImporter.GetAtPath(Model);
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importAnimation = true;
            mi.importLights = mi.importCameras = mi.optimizeGameObjects = false;
            mi.useFileScale = true;
            mi.globalScale = 1;
            mi.animationCompression = ModelImporterAnimationCompression.Off;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.SaveAndReimport();
            var takes = mi.defaultClipAnimations;
            if (takes.Length!=Lengths.Count) throw new Exception("Found "+takes.Length+" takes.");
            foreach(var take in takes)
            {
                var clipName=Lengths.Keys.Single(n=>take.name.Contains(n));
                take.name=clipName;
                take.loopTime=(clipName=="Idle" || clipName=="Run");
                take.keepOriginalOrientation=true;
                take.keepOriginalPositionXZ=take.keepOriginalPositionY=true;
                take.lockRootRotation=take.lockRootHeightY=take.lockRootPositionXZ=true;
            }
            mi.clipAnimations=takes;
            mi.SaveAndReimport();
            var material=new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetTexture("_BaseMap",Texture("BaseColor",true));
            material.SetTexture("_MetallicGlossMap",Texture("MetallicSmoothness",false));
            material.SetFloat("_Smoothness",1);
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            AssetDatabase.CreateAsset(material,Dir+"/IronExecutioner.mat");
            var controller=AnimatorController.CreateAnimatorControllerAtPath(Dir+"/IronExecutioner.controller");
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            var character=(GameObject)PrefabUtility.InstantiatePrefab(model,preview);
            PrefabUtility.UnpackPrefabInstance(character,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
            character.name="IronExecutioner";
            var ani=character.GetComponent<Animator>();
            if (!ani || !ani.avatar || !ani.avatar.isValid || ani.isHuman) throw new Exception("Missing Generic avatar");
            ani.applyRootMotion=false;
            var sk=character.GetComponentsInChildren<SkinnedMeshRenderer>().Single();
            sk.sharedMaterial=material;
            var clips=AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().Where(c=>Lengths.ContainsKey(c.name)).ToDictionary(c=>c.name);
            var sm=controller.layers[0].stateMachine;
            var states=new Dictionary<string,AnimatorState>();
            var scratch=new Mesh();
            var pts=new List<Vector3>();
            var report=new List<string>();
            clips["DashThrust"]=BakeDash(character,clips["DashThrust"],sk,report);
            clips["Death"]=FreePommel(character,clips["Death"]);
            ani.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            // Verify the actual imported joints in the sampled Generic avatar.
            var joints=character.GetComponentsInChildren<Transform>(true);
            Transform Joint(string key) => joints.Single(t=>t.name==key);
            var shin=Joint("LowerLeg_R");
            var knee=Joint("Poleyn_R");
            var hands=new[]{Joint("Hand_R"),Joint("Hand_L")};
            var sword=Joint("Greatsword");
            var initial=new Vector3[2];
            float hingeGap=0, gripDrift=0;
            var bounds=new Bounds();
            bool first=true;
            int index=0;
            // The ribs must follow the torso until the first impact, even after FBX import.
            const int impact=58;
            var rib=sk.bones.Single(b=>b.name=="Ribs0_L");
            var supportIndex=Array.FindIndex(sk.bones,b=>b.name=="Shoulder_L");
            var weights=sk.sharedMesh.boneWeights;
            var support=Enumerable.Range(0,weights.Length).Where(j=>weights[j].boneIndex0==supportIndex).ToArray();
            Vector3 attached=default;
            foreach(var pair in Lengths)
            {
                var clip=clips[pair.Key];
                var state=sm.AddState(pair.Key,new Vector3(300+260*(index%2),40+85*(index/2),0));
                state.motion=clip;
                states.Add(pair.Key,state);
                if(index++==0) sm.defaultState=state;
                float lo=999,hi=-999,delta=0;
                Vector3[] start=null;
                for(int f=0; f<=pair.Value*2; f++)
                {
                    clip.SampleAnimation(character,f/60f);
                    if(pair.Key=="Run")
                        hingeGap=Mathf.Max(hingeGap,Vector3.Distance(shin.position,knee.position));
                    if(pair.Key!="Death" || f<=18)
                    {
                        for(int hand=0;hand<hands.Length;hand++)
                        {
                            var wrist=sword.InverseTransformPoint(hands[hand].position);
                            if(f==0)initial[hand]=wrist;
                            gripDrift=Mathf.Max(gripDrift,Vector3.Distance(initial[hand],wrist)*sword.lossyScale.magnitude/Mathf.Sqrt(3));
                        }
                    }
                    sk.BakeMesh(scratch);
                    scratch.GetVertices(pts);
                    var toLocal=character.transform.worldToLocalMatrix*sk.localToWorldMatrix;
                    if(pair.Key=="Death" && f<=impact+1)
                    {
                        if(f==0)attached=rib.localPosition;
                        float opening=Vector3.Distance(rib.position,rib.parent.TransformPoint(attached));
                        if(f<=impact && opening>.0002f)throw new Exception("Rib detached before impact at "+f);
                        if(f==impact+1 && opening<.002f)throw new Exception("No separation following impact");
                        if(f==impact || f==impact+1)
                        {
                            float floor=support.Min(j=>toLocal.MultiplyPoint3x4(pts[j]).y);
                            report.Add($"Death tick={f} Shoulder_L height mm={floor*1000:F3} rib offset mm={opening*1000:F3}");
                            if(f==impact && Mathf.Abs(floor)>.001f)throw new Exception(report.Last());
                        }
                    }
                    var toBone=sk.rootBone.worldToLocalMatrix*sk.localToWorldMatrix;
                    if(f==0)start=pts.ToArray();
                    for(int j=0;j<pts.Count;j++)
                    {
                        var v=toLocal.MultiplyPoint3x4(pts[j]);
                        lo=Mathf.Min(lo,v.y); hi=Mathf.Max(hi,v.y);
                        var bv=toBone.MultiplyPoint3x4(pts[j]);
                        if(first){bounds=new Bounds(bv,Vector3.zero);first=false;}
                        bounds.Encapsulate(bv);
                        delta=Mathf.Max(delta,Vector3.Distance(pts[j],start[j]));
                    }
                }
                report.Add($"{pair.Key} frames={pair.Value*2+1} length={clip.length:F6} loop={clip.isLooping} minY={lo:F6} maxY={hi:F6} change={delta:F6}");
                if(Mathf.Abs(clip.length-pair.Value/30f)>.001f || delta<.001f || lo<-.003f || hi>3.95f || hi<1.6f)
                    throw new Exception(report.Last());
            }
            report.Add($"Right knee hinge gap mm={hingeGap*1000:F5} wrist drift in sword frame mm={gripDrift*1000:F5}");
            if(hingeGap>.001f || gripDrift>.001f)throw new Exception(report.Last());
            controller.AddParameter("Running",AnimatorControllerParameterType.Bool);
            foreach (var name in new[]{"Spin","Diagonal","Overhead","DashThrust","Death"})
            {
                controller.AddParameter(name,AnimatorControllerParameterType.Trigger);
                if(name=="Death")
                {
                    var state=states[name];
                    var death=sm.AddAnyStateTransition(state);
                    death.canTransitionToSelf=false;
                    death.hasExitTime=false;
                    death.hasFixedDuration=true;
                    death.duration=.09f;
                    death.AddCondition(AnimatorConditionMode.If,0,"Death");
                    continue;
                }
                foreach(var from in new[]{"Idle","Run"})
                {
                    var tr=states[from].AddTransition(states[name]);
                    tr.hasExitTime=false;
                    tr.hasFixedDuration=true;
                    tr.duration=from=="Run" ? .105f : .07f;
                    tr.AddCondition(AnimatorConditionMode.If,0,name);
                }
                var back=states[name].AddTransition(states["Idle"]);
                back.hasExitTime=true;
                back.exitTime=1f;
                back.duration=0;
            }
            foreach (var from in new[]{"Idle","Run"})
            {
                var move=states[from].AddTransition(states[from=="Idle"?"Run":"Idle"]);
                move.hasExitTime=false;
                move.hasFixedDuration=true;
                move.duration=.14f;
                move.AddCondition(from=="Idle"?AnimatorConditionMode.If:AnimatorConditionMode.IfNot,0,"Running");
            }
            UnityEngine.Object.DestroyImmediate(scratch);
            DebrisBaker.Bake(character,sk,clips["Death"],impact,Dir,report);
            clips["Idle"].SampleAnimation(character,0);
            ani.runtimeAnimatorController=controller;
            bounds.Expand(.1f);
            sk.localBounds=bounds;
            var prefab=PrefabUtility.SaveAsPrefabAsset(character,Dir+"/IronExecutioner.prefab");
            if(!prefab || !prefab.GetComponent<Animator>().runtimeAnimatorController) throw new Exception("Missing prefab controller.");
            AssetDatabase.SaveAssets();
            CheckDash(prefab,report,false);
            DebrisProof.Check(prefab,impact,output,report);
            ExportVariant(output,"IronExecutioner.unitypackage",false);
            var spear=ScriptableObject.CreateInstance<WeaponData>();
            spear.weaponId="iron_executioner_thrust"; spear.baseDamage=30; spear.damageType=DamageType.Pierce;
            spear.reach=2.8f; spear.cooldown=50f/30; spear.hitSphereRadius=.065f;
            AssetDatabase.CreateAsset(spear,Dir+"/DashWeapon.asset");
            var combat=character.AddComponent<IronExecutionerCombat>();
            combat.weapon=spear;
            character.GetComponent<IronExecutionerDash>().SetAuthority(combat);
            var live=PrefabUtility.SaveAsPrefabAsset(character,Dir+"/IronExecutioner_DakaDaka.prefab");
            AssetDatabase.SaveAssets();
            CheckDash(live,report,true);
            ExportVariant(output,"IronExecutioner_DakaDaka.unitypackage",true);
            report.Add("PASS "+Application.unityVersion+" Generic bones="+sk.bones.Length+" triangles="+sk.sharedMesh.triangles.Length/3);
            File.WriteAllLines(Path.Combine(output,"unity.txt"),report);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
            // The mirror runner removes the temporary package folder after Unity exits.
        }
    }
}
