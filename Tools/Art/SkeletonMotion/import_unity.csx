// Import the animated Saltmarsh Archer and tailored Bell Keeper as standalone
// visual prefabs with Animator controllers. Run in the primary DakaDaka Editor
// (Unity Pipeline script_eval, Edit Mode). Clip timings and events stay in the
// clips.json files beside the review videos; no AnimationEvents are added, so
// the prefabs need no event receiver. Each FBX is the baked game version: one
// skinned mesh on one atlas; the material is URP Lit built here from the baked
// BaseColor, MetallicSmoothness (R metal, A smoothness) and Normal textures in
// <Folder>/Textures.
var project = System.IO.Path.GetDirectoryName(Application.dataPath).Replace('\\', '/');
if (!project.Equals("C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff", System.StringComparison.OrdinalIgnoreCase)
    || EditorApplication.isPlayingOrWillChangePlaymode)
    throw new System.InvalidOperationException("Select the primary DakaDaka Editor in Edit Mode.");

var report = new System.Text.StringBuilder();
var preview = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
var characters = new[] {
    new { Folder = "Assets/Emberdelve/Art/Models/Original/SaltmarshArcher", Name = "SaltmarshArcher",
          Json = "Logs/acceptance/saltmarsh-archer-animation/clips.json" },
    new { Folder = "Assets/Emberdelve/Art/Models/Original/BellKeeperTailored", Name = "BellKeeperTailored",
          Json = "Logs/acceptance/bell-keeper-animation/clips.json" },
};
foreach (var c in characters)
{
    var modelPath = c.Folder + "/" + c.Name + ".fbx";
    var meta = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(project, c.Json)));
    var clipInfo = (Newtonsoft.Json.Linq.JObject)meta["clips"];
    AssetDatabase.ImportAsset(modelPath, ImportAssetOptions.ForceSynchronousImport);
    var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
    importer.animationType = ModelImporterAnimationType.Generic;
    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
    importer.importAnimation = true;
    importer.optimizeGameObjects = false;
    importer.useFileScale = true;
    importer.globalScale = 1f;
    importer.importCameras = false;
    importer.importLights = false;
    importer.animationCompression = ModelImporterAnimationCompression.Off;
    importer.materialImportMode = ModelImporterMaterialImportMode.None;
    importer.SaveAndReimport();

    var texFolder = c.Folder + "/Textures";
    System.Func<string, bool, bool, Texture2D> texture = (suffix, srgb, normal) =>
    {
        var path = texFolder + "/" + c.Name + "_" + suffix + ".png";
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        if (ti == null) throw new System.IO.FileNotFoundException(path);
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.sRGBTexture = srgb;
        ti.alphaSource = TextureImporterAlphaSource.FromInput;
        ti.alphaIsTransparency = false;
        ti.mipmapEnabled = true;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.maxTextureSize = 4096;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    };
    var matPath = c.Folder + "/" + c.Name + ".mat";
    var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
    if (mat == null)
    {
        mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        AssetDatabase.CreateAsset(mat, matPath);
    }
    mat.shader = Shader.Find("Universal Render Pipeline/Lit");
    mat.SetTexture("_BaseMap", texture("BaseColor", true, false));
    mat.SetColor("_BaseColor", Color.white);
    mat.SetTexture("_MetallicGlossMap", texture("MetallicSmoothness", false, false));
    mat.SetFloat("_Metallic", 1f);
    mat.SetFloat("_Smoothness", 1f);
    mat.SetFloat("_SmoothnessTextureChannel", 0f);
    mat.EnableKeyword("_METALLICSPECGLOSSMAP");
    mat.SetTexture("_BumpMap", texture("Normal", false, true));
    mat.SetFloat("_BumpScale", 1f);
    mat.EnableKeyword("_NORMALMAP");
    mat.SetFloat("_Cull", 0f);   // torn single-sided cloth edges
    EditorUtility.SetDirty(mat);
    var takes = new System.Collections.Generic.List<ModelImporterClipAnimation>();
    foreach (var take in importer.defaultClipAnimations)
    {
        var key = clipInfo.Properties().Select(p => p.Name)
            .FirstOrDefault(n => take.takeName == n || take.takeName.EndsWith("|" + n));
        if (key == null) continue;
        take.name = key;
        take.loopTime = (bool)clipInfo[key]["loop"];
        take.lockRootRotation = false;
        take.keepOriginalPositionY = true;
        takes.Add(take);
    }
    if (takes.Count != clipInfo.Count)
        throw new System.InvalidOperationException(c.Name + ": takes " + string.Join(", ", importer.defaultClipAnimations.Select(t => t.takeName)));
    importer.clipAnimations = takes.ToArray();
    importer.SaveAndReimport();
    var clips = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>()
        .Where(a => !a.name.StartsWith("__preview__")).ToDictionary(a => a.name);

    var controllerPath = c.Folder + "/" + c.Name + ".controller";
    AssetDatabase.DeleteAsset(controllerPath);
    var ctrl = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
    var sm = ctrl.layers[0].stateMachine;
    var states = new System.Collections.Generic.Dictionary<string, UnityEditor.Animations.AnimatorState>();
    int row = 0;
    foreach (var name in clipInfo.Properties().Select(p => p.Name))
    {
        var s = sm.AddState(name, new Vector3(300 + 220 * (row % 3), 80 * (row / 3), 0));
        s.motion = clips[name];
        states[name] = s;
        row++;
    }
    sm.defaultState = states["Idle"];
    System.Func<string, string, float, UnityEditor.Animations.AnimatorStateTransition> link = (a, b, dur) =>
    {
        var t = states[a].AddTransition(states[b]);
        t.duration = dur; t.hasExitTime = false; t.hasFixedDuration = true;
        return t;
    };
    System.Func<string, string, float, UnityEditor.Animations.AnimatorStateTransition> after = (a, b, dur) =>
    {
        var t = states[a].AddTransition(states[b]);
        t.duration = dur; t.hasExitTime = true; t.exitTime = 1f - dur / clips[a].length; t.hasFixedDuration = true;
        return t;
    };
    ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
    if (c.Name == "SaltmarshArcher")
    {
        foreach (var p in new[] { "Draw", "Shoot", "Hit", "Die" })
            ctrl.AddParameter(p, AnimatorControllerParameterType.Trigger);
        link("Idle", "Walk", .25f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.Greater, .1f, "Speed");
        link("Walk", "Idle", .25f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.Less, .1f, "Speed");
        link("Idle", "DrawArrow", .12f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "Draw");
        link("Walk", "DrawArrow", .25f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "Draw");
        after("DrawArrow", "Aim", .05f);
        after("Aim", "AimHold", .05f);
        link("AimHold", "Shoot", .05f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "Shoot");
        after("Shoot", "Idle", .1f);
        var hit = sm.AddAnyStateTransition(states["Hit"]);
        hit.duration = .05f; hit.hasFixedDuration = true; hit.canTransitionToSelf = true;
        hit.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "Hit");
        after("Hit", "Idle", .1f);
        var die = sm.AddAnyStateTransition(states["Death"]);
        die.duration = .1f; die.hasFixedDuration = true; die.canTransitionToSelf = false;
        die.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "Die");
    }
    else
    {
        ctrl.AddParameter("Alarmed", AnimatorControllerParameterType.Bool);
        ctrl.AddParameter("LookAround", AnimatorControllerParameterType.Trigger);
        link("Idle", "SlowWalk", .3f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.Greater, .1f, "Speed");
        link("SlowWalk", "Idle", .3f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.Less, .1f, "Speed");
        link("Idle", "LookAround", .3f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "LookAround");
        after("LookAround", "Idle", .3f);
        foreach (var calm in new[] { "Idle", "SlowWalk", "LookAround" })
            link(calm, "Alarm", .15f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "Alarmed");
        after("Alarm", "RingOverhead", .05f);
        var run = link("RingOverhead", "FleeRing", .2f);
        run.AddCondition(UnityEditor.Animations.AnimatorConditionMode.Greater, 1f, "Speed");
        var stop = link("FleeRing", "RingOverhead", .2f);
        stop.AddCondition(UnityEditor.Animations.AnimatorConditionMode.Less, 1f, "Speed");
        foreach (var loud in new[] { "RingOverhead", "FleeRing" })
            link(loud, "Idle", .4f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.IfNot, 0, "Alarmed");
    }
    EditorUtility.SetDirty(ctrl);

    var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
    var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, preview);
    instance.name = c.Name;
    var animator = instance.GetComponent<Animator>() ?? instance.AddComponent<Animator>();
    animator.runtimeAnimatorController = ctrl;
    animator.applyRootMotion = false;
    animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
    foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
        r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray();
    var prefabPath = c.Folder + "/" + c.Name + ".prefab";
    PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);

    // Edit Mode proof: sample each clip at start, middle and end.
    var renderers = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
    var bones = renderers.SelectMany(r => r.bones).Where(b => b != null).Distinct().Count();
    var tris = renderers.Sum(r => r.sharedMesh.triangles.Length / 3);
    var missingMaps = new[] { "_BaseMap", "_MetallicGlossMap", "_BumpMap" }.Count(k => mat.GetTexture(k) == null);
    report.AppendLine(c.Name + ": material " + mat.shader.name + ", missing maps " + missingMaps + ", renderers " + instance.GetComponentsInChildren<Renderer>(true).Length + ", " + clips.Count + " clips, " + renderers.Length + " skinned meshes, " + bones + " bones used, " + tris + " triangles");
    var hips = instance.GetComponentsInChildren<Transform>(true).First(t => t.name == "Hips");
    foreach (var kv in clips.OrderBy(k => k.Key))
    {
        var clip = kv.Value;
        var heights = new[] { 0f, .5f, 1f }.Select(u => { clip.SampleAnimation(instance, u * clip.length); return hips.position.y; }).ToArray();
        int frames = (int)clipInfo[kv.Key]["frames"];
        report.AppendLine("  " + kv.Key + " " + clip.length.ToString("0.000") + "s (expected " + ((frames - 1) / 60f).ToString("0.000")
            + ") loop=" + clip.isLooping + " hipsY=" + string.Join("/", heights.Select(h => h.ToString("0.000"))));
    }
    UnityEngine.Object.DestroyImmediate(instance);
}
UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(preview);
AssetDatabase.SaveAssets();
var result = report.ToString();
return result;
