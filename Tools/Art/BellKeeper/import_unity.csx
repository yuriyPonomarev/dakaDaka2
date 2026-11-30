// Run in the DakaDaka development Editor with Unity Pipeline script_eval in Edit Mode.
var project = System.IO.Path.GetDirectoryName(Application.dataPath).Replace('\\', '/');
if (!project.Equals("C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff", StringComparison.OrdinalIgnoreCase)
    || EditorApplication.isPlayingOrWillChangePlaymode)
    throw new InvalidOperationException("Select the primary DakaDaka Editor in Edit Mode.");

const string folder = "Assets/Emberdelve/Art/Models/Original/BellKeeper";
const string modelPath = folder + "/BellKeeper.fbx";
const string prefabPath = folder + "/BellKeeper.prefab";
const string controllerPath = folder + "/BellKeeper.controller";
var output = System.IO.Path.Combine(project, "Logs/ai-pipeline/bell-keeper/unity");
var modelFile = System.IO.Path.Combine(project, modelPath);
if (!System.IO.File.Exists(modelFile)) throw new System.IO.FileNotFoundException("Export BellKeeper first.", modelFile);
var before = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
var wasDirty = before.isDirty;
var paletteFile = System.IO.Path.Combine(project, "SourceArt/Original/BellKeeper/materials.json");
var palette = Newtonsoft.Json.Linq.JArray.Parse(System.IO.File.ReadAllText(paletteFile));
System.IO.Directory.CreateDirectory(output);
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
importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
importer.SaveAndReimport();

var names = new[] { "Idle", "Walk", "RingBell", "Hit", "Death" };
var takes = new System.Collections.Generic.List<ModelImporterClipAnimation>();
foreach (var take in importer.defaultClipAnimations)
{
    var suffix = take.takeName.Split('|').Last();
    var canonical = names.SingleOrDefault(n => suffix == n || suffix == "BellKeeper" + n);
    if (canonical == null) continue;
    take.name = canonical;
    take.loopTime = canonical == "Idle" || canonical == "Walk";
    takes.Add(take);
}
if (names.Take(3).Any(n => takes.Count(t => t.name == n) != 1) || takes.GroupBy(t => t.name).Any(g => g.Count() != 1))
    throw new InvalidOperationException("Missing or ambiguous takes in " + string.Join(", ", importer.defaultClipAnimations.Select(t => t.takeName)));

if (!AssetDatabase.IsValidFolder(folder + "/Materials"))
    AssetDatabase.CreateFolder(folder, "Materials");
var shader = Shader.Find("Universal Render Pipeline/Lit");
if (!shader || !shader.isSupported) throw new InvalidOperationException("URP Lit unavailable.");
const string textilePath = folder + "/FuneraryLinen.png";
AssetDatabase.ImportAsset(textilePath, ImportAssetOptions.ForceSynchronousImport);
var fabricImport = (TextureImporter)AssetImporter.GetAtPath(textilePath);
if (fabricImport == null) throw new InvalidOperationException("Missing authored FuneraryLinen.png.");
fabricImport.textureType = TextureImporterType.Default;
fabricImport.sRGBTexture = true;
fabricImport.wrapMode = TextureWrapMode.Repeat;
fabricImport.SaveAndReimport();
var fabric = AssetDatabase.LoadAssetAtPath<Texture2D>(textilePath);
var fabricNames = new [] {"AshLinen", "LinenShadow", "MadderStole"};
var paletteNames = new System.Collections.Generic.HashSet<string>();
foreach (var tone in palette)
{
    var name = (string)tone["name"];
    if (!paletteNames.Add(name) || string.IsNullOrWhiteSpace(name) || name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
        throw new InvalidOperationException("Invalid material identifier.");
    var path = folder + "/Materials/" + name + ".mat";
    var material = AssetDatabase.LoadAssetAtPath<Material>(path);
    if (!material)
    {
        material = new Material(shader) { name = name };
        AssetDatabase.CreateAsset(material, path);
    }
    material.shader = shader;
    var rgb = tone["color"];
    var tint = new Color((float)rgb[0], (float)rgb[1], (float)rgb[2], 1f);
    material.SetColor("_BaseColor", tint.gamma);
    material.SetFloat("_Metallic", (float)tone["metallic"]);
    material.SetFloat("_Smoothness", 1f - (float)tone["roughness"]);
    if (fabricNames.Contains(name))
    {
        material.SetTexture("_BaseMap", fabric);
        material.SetTextureScale("_BaseMap", Vector2.one);
        material.SetTextureOffset("_BaseMap", Vector2.zero);
    }
    EditorUtility.SetDirty(material);
    AssetDatabase.SaveAssetIfDirty(material);
    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), material);
}
importer.clipAnimations = takes.ToArray();
importer.SaveAndReimport();
var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
var clips = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>()
    .Where(c => names.Contains(c.name)).ToDictionary(c => c.name);
var allSlots = model.GetComponentsInChildren<SkinnedMeshRenderer>().SelectMany(r => r.sharedMaterials).ToArray();
if (allSlots.Length == 0 || allSlots.Any(m => !m || m.shader != shader || !AssetDatabase.GetAssetPath(m).StartsWith(folder + "/Materials/", StringComparison.Ordinal)))
    throw new InvalidOperationException("Unresolved material on the imported mesh: " + string.Join(", ", allSlots.Select(m => m ? m.name : "missing")));

var controller = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(controllerPath);
if (!controller) controller = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
var machine = controller.layers[0].stateMachine;
var states = new System.Collections.Generic.Dictionary<string, UnityEditor.Animations.AnimatorState>();
foreach (var name in names.Where(n => clips.ContainsKey(n)))
{
    var state = machine.states.Select(s => s.state).SingleOrDefault(s => s.name == name);
    if (state == null) state = machine.AddState(name, new Vector3(270, 50 + Array.IndexOf(names, name) * 70));
    state.motion = clips[name];
    state.writeDefaultValues = false;
    states.Add(name, state);
    EditorUtility.SetDirty(state);
    AssetDatabase.SaveAssetIfDirty(state);
}
machine.defaultState = states["Idle"];
void Parameter(string name, AnimatorControllerParameterType type)
{
    if (!controller.parameters.Any(p => p.name == name)) controller.AddParameter(name, type);
}
void Link(UnityEditor.Animations.AnimatorState from, UnityEditor.Animations.AnimatorState to, string condition, bool unless)
{
    var prior = from == null ? machine.anyStateTransitions : from.transitions;
    if (prior.Any(t => t.destinationState == to && (condition == null || t.conditions.Any(c => c.parameter == condition)))) return;
    var transition = from == null ? machine.AddAnyStateTransition(to) : from.AddTransition(to);
    transition.canTransitionToSelf = false;
    transition.hasExitTime = condition == null;
    transition.exitTime = 1f;
    transition.hasFixedDuration = true;
    transition.duration = .10f;
    if (condition != null)
        transition.AddCondition(unless ? UnityEditor.Animations.AnimatorConditionMode.IfNot : UnityEditor.Animations.AnimatorConditionMode.If, 0f, condition);
}
Parameter("Walking", AnimatorControllerParameterType.Bool);
Link(states["Idle"], states["Walk"], "Walking", false);
Link(states["Walk"], states["Idle"], "Walking", true);
foreach (var name in names.Skip(2).Where(n => states.ContainsKey(n)))
{
    Parameter(name, AnimatorControllerParameterType.Trigger);
    foreach (var origin in states.Values.Where(s => s.name != name && s.name != "Death"))
        Link(origin, states[name], name, false);
    if (name != "Death") Link(states[name], states["Idle"], null, false);
}
EditorUtility.SetDirty(machine);
EditorUtility.SetDirty(controller);
AssetDatabase.SaveAssetIfDirty(machine);
AssetDatabase.SaveAssetIfDirty(controller);

var preview = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
var proof = new System.Collections.Generic.List<object>();
int triangles = 0;
float height = 0;
try
{
    var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, preview);
    var animator = instance.GetComponent<Animator>();
    if (!animator || !animator.avatar || !animator.avatar.isValid) throw new InvalidOperationException("Invalid Generic Avatar.");
    animator.applyRootMotion = false;
    animator.runtimeAnimatorController = controller;
    PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
    var saved = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
    if (!saved || saved.GetComponent<Animator>().runtimeAnimatorController != controller)
        throw new InvalidOperationException("Prefab Animator reference failed readback.");

    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
    animator.Rebind();
    animator.Update(0);
    void ExpectState(string state, float seconds)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt(seconds * 60));
        for (int i = 0; i < steps; i++) animator.Update(seconds / steps);
        if (!animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer." + state))
            throw new InvalidOperationException("Controller did not reach " + state);
    }
    ExpectState("Idle", 0);
    animator.SetBool("Walking", true);
    ExpectState("Walk", .25f);
    animator.SetBool("Walking", false);
    animator.SetTrigger("RingBell");
    ExpectState("RingBell", .25f);
    ExpectState("Idle", clips["RingBell"].length + .2f);
    if (clips.ContainsKey("Hit"))
    {
        animator.SetTrigger("Hit");
        ExpectState("Hit", .22f);
        ExpectState("Idle", clips["Hit"].length + .2f);
    }

    var skins = instance.GetComponentsInChildren<SkinnedMeshRenderer>();
    triangles = skins.Sum(s => Enumerable.Range(0, s.sharedMesh.subMeshCount).Sum(i => (int)s.sharedMesh.GetIndexCount(i) / 3));
    if (skins.Any(s => s.bones.Length == 0 || s.bones.Any(b => b == null))) throw new InvalidOperationException("Missing skin bone.");
    var transforms = instance.GetComponentsInChildren<Transform>();
    var hand = transforms.Single(t => t.name == "HandL");
    var bell = transforms.Single(t => t.name == "BellGrip");
    var clapper = transforms.Single(t => t.name == "BellClapper");
    if (!bell.IsChildOf(hand) || !clapper.IsChildOf(bell)) throw new InvalidOperationException("Invalid bell attachment hierarchy.");

    foreach (var clip in clips.Values)
    {
        clip.SampleAnimation(instance, 0f);
        var handAnchor = hand.InverseTransformPoint(bell.position);
        var startClapper = clapper.localRotation;
        var positions = transforms.Select(t => t.position).ToArray();
        float movement = 0, gripError = 0, clapperArc = 0;
        var bindingCount = AnimationUtility.GetCurveBindings(clip).Length;
        for (int i = 0; i <= 24; ++i)
        {
            clip.SampleAnimation(instance, clip.length * i / 24f);
            movement = Mathf.Max(movement, transforms.Select((bone, j) => Vector3.Distance(positions[j], bone.position)).Max());
            gripError = Mathf.Max(gripError, hand.TransformVector(hand.InverseTransformPoint(bell.position) - handAnchor).magnitude);
            clapperArc = Mathf.Max(clapperArc, Quaternion.Angle(startClapper, clapper.localRotation));
        }
        if (bindingCount == 0 || movement < .0001f || gripError > .002f || (clip.name == "RingBell" && clapperArc < 2))
            throw new InvalidOperationException($"{clip.name}: {bindingCount} curves, {movement:F5} m excursion, {gripError:F5} m grip error, clapper {clapperArc:F2} deg.");
        proof.Add(new { take = clip.name, durationSeconds = clip.length, curves = bindingCount, loop = clip.isLooping, samples = 25, maxBoneTravelM = movement, gripDriftM = gripError, clapperArcDeg = clapperArc });
    }
    clips["Idle"].SampleAnimation(instance, 0);
    var bakedMesh = new Mesh();
    try
    {
        var bound = new Bounds();
        bool first = true;
        foreach (var skin in skins)
        {
            skin.BakeMesh(bakedMesh);
            foreach (var vertex in bakedMesh.vertices)
            {
                var point = skin.transform.TransformPoint(vertex);
                if (first) { first = false; bound = new Bounds(point, Vector3.zero); }
                else bound.Encapsulate(point);
            }
        }
        height = bound.size.y;
        if (height < 1.2f || height > 2.5f) throw new InvalidOperationException("Unexpected idle height: " + height);
    }
    finally { UnityEngine.Object.DestroyImmediate(bakedMesh); }
}
finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(preview); }
if (UnityEngine.SceneManagement.SceneManager.GetActiveScene() != before || before.isDirty != wasDirty)
    throw new InvalidOperationException("Editor scene context changed.");

var report = new { unityVersion = Application.unityVersion, mode = "Edit Mode", prefab = prefabPath, prefabGuid = AssetDatabase.AssetPathToGUID(prefabPath), model = modelPath, triangles, idleHeightM = height, materials = allSlots.Select(m => m.name).Distinct(), animations = proof, controllerSequence = clips.ContainsKey("Hit") ? "Idle/Walk/RingBell/Idle/Hit/Idle" : "Idle/Walk/RingBell/Idle" };
var json = Newtonsoft.Json.JsonConvert.SerializeObject(report, Newtonsoft.Json.Formatting.Indented);
System.IO.File.WriteAllText(System.IO.Path.Combine(output, "unity-import.json"), json);
return json;
