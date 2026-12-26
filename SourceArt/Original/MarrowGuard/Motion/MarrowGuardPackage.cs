// Edit-mode package export for the locked, disposable verification mirror.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class MarrowGuardPackage
{
    const string Dir = "Assets/MarrowGuardMotion";
    const string Source = "SourceArt/Original/MarrowGuard/Motion/";
    const string Model = Dir + "/MarrowGuard_Motion.fbx";
    static readonly Dictionary<string,int> Lengths = new Dictionary<string,int> {
        {"Idle",60},{"Run",28},{"Slash",85},{"Block",75},{"Leap",76},{"Death",72} };
    static Texture2D Texture(string suffix, bool srgb)
    {
        var path = Dir + "/MarrowGuard_" + suffix + ".png";
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.sRGBTexture = srgb;
        ti.alphaIsTransparency = false;
        ti.maxTextureSize = 2048;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    public static void Build()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
            !(Application.dataPath.Replace('\\','/').EndsWith("/DakaDaka_ci/Assets", StringComparison.OrdinalIgnoreCase) ||
              string.Equals(Application.dataPath.Replace('\\','/'),"D:/DakaDaka_mirrors/ci3/Assets",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Run only in the locked CI mirror.");
        if (Directory.Exists(Dir)) throw new IOException("Import folder is already in use.");
        var preview = EditorSceneManager.NewPreviewScene();
        string output = Path.GetFullPath("Logs/marrow-guard-export");
        Directory.CreateDirectory(output);
        try
        {
            AssetDatabase.CreateFolder("Assets", "MarrowGuardMotion");
            foreach (var file in new[]{"MarrowGuard_Motion.fbx","MarrowGuard_BaseColor.png","MarrowGuard_MetallicSmoothness.png"})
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
            AssetDatabase.CreateAsset(material,Dir+"/MarrowGuard.mat");
            var controller=AnimatorController.CreateAnimatorControllerAtPath(Dir+"/MarrowGuard.controller");
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(Model);
            var character=(GameObject)PrefabUtility.InstantiatePrefab(model,preview);
            PrefabUtility.UnpackPrefabInstance(character,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
            character.name="MarrowGuard";
            var ani=character.GetComponent<Animator>();
            if (!ani || !ani.avatar || !ani.avatar.isValid || ani.isHuman) throw new Exception("Missing Generic avatar");
            ani.applyRootMotion=false;
            var sk=character.GetComponentsInChildren<SkinnedMeshRenderer>().Single();
            sk.sharedMaterial=material;
            var clips=AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().Where(c=>Lengths.ContainsKey(c.name)).ToDictionary(c=>c.name);
            var sm=controller.layers[0].stateMachine;
            var scratch=new Mesh();
            var pts=new List<Vector3>();
            var report=new List<string>();
            var bounds=new Bounds();
            bool first=true;
            int index=0;
            // The ribs must follow the torso until the first impact, even after FBX import.
            const int impact=54;
            var rib=sk.bones.Single(b=>b.name=="Ribs0_L");
            var supportIndex=Array.FindIndex(sk.bones,b=>b.name=="Belt");
            var weights=sk.sharedMesh.boneWeights;
            var support=Enumerable.Range(0,weights.Length).Where(j=>weights[j].boneIndex0==supportIndex).ToArray();
            Vector3 attached=default;
            foreach(var pair in Lengths)
            {
                var clip=clips[pair.Key];
                var state=sm.AddState(pair.Key,new Vector3(300+260*(index%2),40+85*(index/2),0));
                state.motion=clip;
                if(pair.Key=="Death")
                {
                    controller.AddParameter("Death",AnimatorControllerParameterType.Trigger);
                    var death=sm.AddAnyStateTransition(state);
                    death.canTransitionToSelf=false;
                    death.hasExitTime=false;
                    death.hasFixedDuration=true;
                    death.duration=.09f;
                    death.AddCondition(AnimatorConditionMode.If,0,"Death");
                }
                if(index++==0) sm.defaultState=state;
                float lo=999,hi=-999,delta=0;
                Vector3[] start=null;
                for(int f=0; f<=pair.Value*2; f++)
                {
                    clip.SampleAnimation(character,f/60f);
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
                            report.Add($"Death tick={f} Belt height mm={floor*1000:F3} rib offset mm={opening*1000:F3}");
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
                if(Mathf.Abs(clip.length-pair.Value/30f)>.001f || delta<.001f || lo<-.003f || hi>3.5f || hi<1.6f)
                    throw new Exception(report.Last());
            }
            UnityEngine.Object.DestroyImmediate(scratch);
            DebrisBaker.Bake(character,sk,clips["Death"],impact,Dir,report);
            clips["Idle"].SampleAnimation(character,0);
            ani.runtimeAnimatorController=controller;
            bounds.Expand(.1f);
            sk.localBounds=bounds;
            var prefab=PrefabUtility.SaveAsPrefabAsset(character,Dir+"/MarrowGuard.prefab");
            if(!prefab || !prefab.GetComponent<Animator>().runtimeAnimatorController) throw new Exception("Missing prefab controller.");
            AssetDatabase.SaveAssets();
            var instance=UnityEngine.Object.Instantiate(prefab);
            try
            {
                var animator=instance.GetComponent<Animator>();
                animator.Rebind();
                animator.Play("Base Layer.Slash",0,.32f);
                animator.Update(0f);
                animator.SetTrigger("Death");
                for(int f=0;f<170;f++)animator.Update(1f/60f);
                var state=animator.GetCurrentAnimatorStateInfo(0);
                if(!state.IsName("Base Layer.Death") || state.normalizedTime<1f || state.loop)
                    throw new Exception("Slash did not end in a held Death pose");
                report.Add("PASS Slash -> Death -> hold");
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
            DebrisProof.Check(prefab,impact,output,report);
            AssetDatabase.ExportPackage(new[]{Dir,DebrisBaker.Script},Path.Combine(output,"MarrowGuard.unitypackage"),ExportPackageOptions.Recurse);
            report.Add("PASS "+Application.unityVersion+" Generic bones="+sk.bones.Length+" triangles="+sk.sharedMesh.triangles.Length/3);
            File.WriteAllLines(Path.Combine(output,"unity.txt"),report);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
            AssetDatabase.DeleteAsset(Dir);
        }
    }
}
