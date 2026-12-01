// Import the Temple Widow (MCP study) as a standalone visual prefab with cloth. Run in the primary DakaDaka
// Editor (Unity Pipeline script eval, Edit Mode) after
//   blender -b --factory-startup --python-exit-code 9 --python Tools/Art/TempleWidowMCP/unity_stage.py
// Materials are rebuilt as URP Lit from SourceArt/Original/TempleWidowMCP/materials.json and the staged PNGs
// (the aged hood and mantle cut their holes by alpha). Clips: Guard and Run loop; LeapStrike, SpinSlash,
// HookUppercut and Hit play once and return to Guard; Death holds. LeapStrike and SpinSlash stay in place: their
// travel was taken out by root_travel.py and the enemy code moves the agent along TempleWidowMCP-travel.json.
// Nothing here is gameplay: the game visual, its cloth and the enemy data are built by
// Assets/Emberdelve/Editor/EmberdelveCryptCasters.cs from these assets.
var project = System.IO.Path.GetDirectoryName(Application.dataPath).Replace('\\', '/');
if (!project.Equals("C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff", System.StringComparison.OrdinalIgnoreCase)
    || EditorApplication.isPlayingOrWillChangePlaymode)
    throw new System.InvalidOperationException("Select the primary DakaDaka Editor in Edit Mode.");

const string folder = "Assets/Emberdelve/Art/Models/Original/TempleWidow";
var proofDir = System.IO.Path.Combine(project, "Logs/acceptance/temple-widow-unity");
System.IO.Directory.CreateDirectory(proofDir);
var before = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
var wasDirty = before.isDirty;
var palette = Newtonsoft.Json.Linq.JArray.Parse(System.IO.File.ReadAllText(project + "/SourceArt/Original/TempleWidowMCP/materials.json"));
var shader = Shader.Find("Universal Render Pipeline/Lit");
if (!shader || !shader.isSupported) throw new System.InvalidOperationException("URP Lit unavailable.");
AssetDatabase.ImportAsset(folder, ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceSynchronousImport);
if (!AssetDatabase.IsValidFolder(folder + "/Materials")) AssetDatabase.CreateFolder(folder, "Materials");
var report = new System.Text.StringBuilder();

// ---------------------------------------------------------------- materials
var materials = new System.Collections.Generic.Dictionary<string, Material>();
System.Func<string, bool, Texture2D> texture = (file, normal) =>
{
    var path = folder + "/Textures/" + file;
    var ti = (TextureImporter)AssetImporter.GetAtPath(path);
    if (ti == null) throw new System.IO.FileNotFoundException(path);
    ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
    ti.sRGBTexture = !normal;
    ti.alphaSource = normal ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
    ti.alphaIsTransparency = false;
    ti.mipmapEnabled = true;
    ti.wrapMode = TextureWrapMode.Repeat;
    ti.maxTextureSize = 1024;
    ti.SaveAndReimport();
    return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
};
foreach (var row in palette)
{
    var asset = (string)row["asset"];
    var path = folder + "/Materials/" + asset + ".mat";
    var material = AssetDatabase.LoadAssetAtPath<Material>(path);
    if (!material)
    {
        material = new Material(shader) { name = asset };
        AssetDatabase.CreateAsset(material, path);
    }
    material.shader = shader;
    if (row["base_map"].Type != Newtonsoft.Json.Linq.JTokenType.Null)
    {
        material.SetTexture("_BaseMap", texture((string)row["base_map"], false));
        material.SetColor("_BaseColor", Color.white);
    }
    else
    {
        var rgb = row["color"];
        material.SetTexture("_BaseMap", null);
        material.SetColor("_BaseColor", new Color((float)rgb[0], (float)rgb[1], (float)rgb[2], 1f).gamma);    // linear in Blender
    }
    if (row["normal_map"].Type != Newtonsoft.Json.Linq.JTokenType.Null)
    {
        material.SetTexture("_BumpMap", texture((string)row["normal_map"], true));
        material.SetFloat("_BumpScale", 1f);
        material.EnableKeyword("_NORMALMAP");
    }
    else
    {
        material.SetTexture("_BumpMap", null);
        material.DisableKeyword("_NORMALMAP");
    }
    // The roughness maps stay in Blender: URP keeps smoothness in a metallic map's alpha. The mean roughness of the aged cloth is used.
    material.SetFloat("_Metallic", (float)row["metallic"]);
    material.SetFloat("_Smoothness", 1f - (row["roughness_map"].Type != Newtonsoft.Json.Linq.JTokenType.Null ? .82f : (float)row["roughness"]));
    material.SetFloat("_Surface", 0f);
    bool cutout = (bool)row["cutout"];
    material.SetFloat("_AlphaClip", cutout ? 1f : 0f);
    material.SetFloat("_Cutoff", .5f);
    material.SetFloat("_Cull", (bool)row["double_sided"] || cutout ? 0f : 2f);     // torn single-layer cloth shows both faces
    material.DisableKeyword("_EMISSION");
    UnityEditor.BaseShaderGUI.SetMaterialKeywords(material);
    EditorUtility.SetDirty(material);
    AssetDatabase.SaveAssetIfDirty(material);
    materials[(string)row["name"]] = material;
}

// ---------------------------------------------------------------- model and clips
var clipInfo = new System.Collections.Generic.Dictionary<string, (bool loop, float seconds)> {
    { "Guard", (true, 1.5f) }, { "Run", (true, 34f / 60f) }, { "LeapStrike", (false, 1.6f) }, { "SpinSlash", (false, 2.0f) },
    { "HookUppercut", (false, 69f / 60f) }, { "Hit", (false, .6f) }, { "Death", (false, 2.0f) } };
var modelPath = folder + "/TempleWidow.fbx";
var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
if (importer == null) throw new System.IO.FileNotFoundException("Run unity_stage.py first.", modelPath);
importer.animationType = ModelImporterAnimationType.Generic;
importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
importer.importAnimation = true;
importer.optimizeGameObjects = false;
importer.useFileScale = true;
importer.globalScale = 1f;
importer.importCameras = false;
importer.importLights = false;
importer.importBlendShapes = false;
importer.animationCompression = ModelImporterAnimationCompression.Off;
importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
importer.SaveAndReimport();
foreach (var embedded in AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Material>().ToArray())
{
    if (!materials.TryGetValue(embedded.name, out var material))
        throw new System.InvalidOperationException(modelPath + ": no palette row for material '" + embedded.name + "'");
    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), embedded.name), material);
}
var takes = new System.Collections.Generic.List<ModelImporterClipAnimation>();
foreach (var take in importer.defaultClipAnimations)
{
    var source = take.takeName.Split('|').Last();
    if (!clipInfo.ContainsKey(source)) continue;
    take.name = source;
    take.loopTime = clipInfo[source].loop;
    take.lockRootRotation = false;
    take.keepOriginalPositionY = true;
    takes.Add(take);
}
if (takes.Count != clipInfo.Count || takes.GroupBy(t => t.name).Any(g => g.Count() != 1))
    throw new System.InvalidOperationException(modelPath + ": takes " + string.Join(", ", importer.defaultClipAnimations.Select(t => t.takeName)));
importer.clipAnimations = takes.ToArray();
importer.SaveAndReimport();
var clips = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>().Where(a => !a.name.StartsWith("__preview__")).ToDictionary(a => a.name);
foreach (var pair in clipInfo)
{
    var clip = clips[pair.Key];
    if (Mathf.Abs(clip.length - pair.Value.seconds) > .03f || clip.isLooping != pair.Value.loop)
        throw new System.InvalidOperationException(pair.Key + ": " + clip.length + " s, loop " + clip.isLooping);
    report.AppendLine("  clip " + pair.Key + " " + clip.length.ToString("0.000") + " s loop=" + clip.isLooping + " curves " + AnimationUtility.GetCurveBindings(clip).Length);
}

// ---------------------------------------------------------------- controller
// An existing controller is emptied and refilled, never deleted, so prefabs keep their reference.
var controllerPath = folder + "/TempleWidow.controller";
var controller = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(controllerPath);
if (controller == null) controller = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
var sm = controller.layers[0].stateMachine;
foreach (var t in sm.anyStateTransitions.ToArray()) sm.RemoveAnyStateTransition(t);
foreach (var s in sm.states.ToArray()) sm.RemoveState(s.state);
foreach (var parameter in controller.parameters.ToArray()) controller.RemoveParameter(parameter);
System.Func<UnityEditor.Animations.AnimatorState, UnityEditor.Animations.AnimatorState, float, UnityEditor.Animations.AnimatorStateTransition> link = (a, b, seconds) =>
{
    var t = a.AddTransition(b);
    t.duration = seconds; t.hasExitTime = false; t.hasFixedDuration = true;
    return t;
};
var guard = sm.AddState("Guard", new Vector3(300, 0)); guard.motion = clips["Guard"];
var run = sm.AddState("Run", new Vector3(300, 90)); run.motion = clips["Run"];
var death = sm.AddState("Death", new Vector3(600, 160)); death.motion = clips["Death"];
sm.defaultState = guard;
controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);
link(guard, run, .15f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.Greater, .5f, "Speed");
link(run, guard, .20f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.Less, .5f, "Speed");
int row_ = 0;
foreach (var name in new[] { "LeapStrike", "SpinSlash", "HookUppercut", "Hit" })
{
    var state = sm.AddState(name, new Vector3(600, -180 + 80 * row_++));
    state.motion = clips[name];
    controller.AddParameter(name, AnimatorControllerParameterType.Trigger);
    link(guard, state, .08f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, name);
    link(run, state, .10f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, name);
    var back = state.AddTransition(guard);
    back.hasExitTime = true; back.hasFixedDuration = true; back.duration = .12f;
    back.exitTime = 1f - .12f / clips[name].length;
}
var die = sm.AddAnyStateTransition(death);
die.duration = .10f; die.hasFixedDuration = true; die.canTransitionToSelf = false;
die.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "Die");
EditorUtility.SetDirty(controller);
AssetDatabase.SaveAssets();

// ---------------------------------------------------------------- prefab
var preview = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
try
{
    var widow = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath), preview);
    widow.name = "TempleWidow";
    var animator = widow.GetComponent<Animator>();
    if (!animator || !animator.avatar || !animator.avatar.isValid) throw new System.InvalidOperationException("Widow: invalid Generic Avatar.");
    animator.runtimeAnimatorController = controller;
    animator.applyRootMotion = false;
    animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
    var skins = widow.GetComponentsInChildren<SkinnedMeshRenderer>(true);
    if (skins.Length != 12 || skins.Any(s => s.bones.Any(b => b == null)))   // 10 parts, the trousers cut at the knee (export.py)
        throw new System.InvalidOperationException("Widow: " + skins.Length + " skinned meshes or a missing bone.");
    var slots = skins.SelectMany(s => s.sharedMaterials).ToArray();
    if (slots.Any(m => !m || !AssetDatabase.GetAssetPath(m).StartsWith(folder + "/Materials/", System.StringComparison.Ordinal)))
        throw new System.InvalidOperationException("Widow: unresolved material " + string.Join(", ", slots.Select(m => m ? m.name : "missing")));
    report.AppendLine("Widow: " + skins.Length + " skinned meshes, " + skins.Sum(s => Enumerable.Range(0, s.sharedMesh.subMeshCount).Sum(i => (int)s.sharedMesh.GetIndexCount(i) / 3))
        + " triangles, " + skins.SelectMany(s => s.bones).Distinct().Count() + " skin bones, " + slots.Distinct().Count() + " materials");

    // Bounds over every clip, hung on the armature (the leap and the spin travel up to 3.4 m ahead of the root).
    var armature = skins[0].bones[0];
    while (armature.parent != widow.transform) armature = armature.parent;
    var baked = new Mesh();
    var boxes = new Bounds[skins.Length];
    var filled = new bool[skins.Length];
    float lowest = 9f;
    foreach (var clip in clips.Values)
    {
        int steps = Mathf.CeilToInt(clip.length * 30f);
        for (int i = 0; i <= steps; i++)
        {
            clip.SampleAnimation(widow, clip.length * i / steps);
            for (int k = 0; k < skins.Length; k++)
            {
                skins[k].BakeMesh(baked, true);
                foreach (var vertex in baked.vertices)
                {
                    var world = skins[k].transform.TransformPoint(vertex);
                    lowest = Mathf.Min(lowest, world.y);
                    var point = armature.InverseTransformPoint(world);
                    if (!filled[k]) { filled[k] = true; boxes[k] = new Bounds(point, Vector3.zero); } else boxes[k].Encapsulate(point);
                }
            }
        }
    }
    UnityEngine.Object.DestroyImmediate(baked);
    for (int k = 0; k < skins.Length; k++)
    {
        boxes[k].Expand(.06f);
        skins[k].rootBone = armature;
        skins[k].localBounds = boxes[k];
        skins[k].updateWhenOffscreen = false;
    }
    report.AppendLine("  lowest skinned point over all clips " + lowest.ToString("0.000") + " m");

    clips["Guard"].SampleAnimation(widow, 0f);
    var prefab = PrefabUtility.SaveAsPrefabAsset(widow, folder + "/TempleWidow.prefab");
    UnityEngine.Object.DestroyImmediate(widow);
    if (prefab.GetComponent<Animator>().runtimeAnimatorController != controller)
        throw new System.InvalidOperationException("The saved prefab lost its controller.");
    report.AppendLine("  prefab " + AssetDatabase.GetAssetPath(prefab));
}
finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(preview); }
AssetDatabase.SaveAssets();
if (UnityEngine.SceneManagement.SceneManager.GetActiveScene() != before || before.isDirty != wasDirty)
    throw new System.InvalidOperationException("Editor scene context changed.");
var result = "Unity " + Application.unityVersion + ", Edit Mode\n" + report;
System.IO.File.WriteAllText(System.IO.Path.Combine(proofDir, "unity-import.txt"), result);
return result;
