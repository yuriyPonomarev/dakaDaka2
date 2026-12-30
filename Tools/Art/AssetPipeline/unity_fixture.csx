// Execute the body with Unity MCP script_eval in the DakaDaka development Editor.
var root = System.IO.Path.GetDirectoryName(UnityEngine.Application.dataPath);
if (System.IO.Path.GetFileName(root) != "DakaDaka_clean_handoff" ||
    !System.IO.File.Exists(System.IO.Path.Combine(root, "Tools", "Art", "AssetPipeline", "unity_fixture.csx")) ||
    UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode)
    throw new System.InvalidOperationException("Select the DakaDaka development Editor in Edit Mode.");

var output = System.IO.Path.Combine(root, "Logs", "ai-pipeline", "smoke");
var models = System.IO.Path.Combine(root, "Tools", "LocalOnly", "Fixtures", "Smoke");
var fbx = System.IO.Path.Combine(models, "FixtureSword.fbx");
if (!System.IO.File.Exists(fbx))
    throw new System.IO.FileNotFoundException("Generate the fixture in Blender first.", fbx);

const string name = "DakaDakaAssetPipelineSmoke";
const string folder = "Assets/" + name;
const string modelPath = folder + "/FixtureSword.fbx";
const string prefabPath = folder + "/FixtureSword.prefab";
if (UnityEditor.AssetDatabase.IsValidFolder(folder) || System.IO.Directory.Exists(folder))
    throw new System.InvalidOperationException("The isolated import folder already exists. Inspect it before retrying.");

string folderGuid = UnityEditor.AssetDatabase.CreateFolder("Assets", name);
if (UnityEditor.AssetDatabase.GUIDToAssetPath(folderGuid) != folder)
    throw new System.InvalidOperationException("Could not create the exact isolated import folder.");

UnityEngine.SceneManagement.Scene preview = default;
try
{
    System.IO.File.Copy(fbx, modelPath);
    UnityEditor.AssetDatabase.ImportAsset(modelPath, UnityEditor.ImportAssetOptions.ForceSynchronousImport);
    var importer = UnityEditor.AssetImporter.GetAtPath(modelPath) as UnityEditor.ModelImporter
        ?? throw new System.InvalidOperationException("FBX did not get a ModelImporter.");
    importer.globalScale = 1f;
    importer.useFileScale = true;
    importer.importAnimation = true;
    importer.animationType = UnityEditor.ModelImporterAnimationType.Generic;
    importer.avatarSetup = UnityEditor.ModelImporterAvatarSetup.CreateFromThisModel;
    importer.materialImportMode = UnityEditor.ModelImporterMaterialImportMode.None;
    importer.SaveAndReimport();

    var clipSettings = importer.defaultClipAnimations;
    if (clipSettings.Length != 1)
        throw new System.InvalidOperationException("The fixture must export one FBX take.");
    clipSettings[0].name = "FixtureSweep";
    importer.clipAnimations = clipSettings;
    importer.SaveAndReimport();

    var model = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(modelPath);
    var clips = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(
        System.Linq.Enumerable.OfType<UnityEngine.AnimationClip>(UnityEditor.AssetDatabase.LoadAllAssetsAtPath(modelPath)),
        clip => !clip.name.StartsWith("__preview__", System.StringComparison.Ordinal)));
    if (!model || clips.Length != 1 || clips[0].length < 1)
        throw new System.InvalidOperationException("Expected one playable animation clip on the imported FBX.");

    preview = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
    var instance = (UnityEngine.GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(model, preview);
    UnityEditor.PrefabUtility.UnpackPrefabInstance(instance, UnityEditor.PrefabUnpackMode.Completely,
        UnityEditor.InteractionMode.AutomatedAction);
    var shader = UnityEngine.Shader.Find("Universal Render Pipeline/Lit")
        ?? throw new System.InvalidOperationException("URP Lit shader was not found.");
    var materials = new System.Collections.Generic.Dictionary<string, UnityEngine.Material>();
    var palette = new[] {
        (key: "Blade", asset: "Steel", shade: new UnityEngine.Color(.24f, .30f, .35f), metal: .65f, gloss: .66f),
        (key: "Crossguard", asset: "DarkBronze", shade: new UnityEngine.Color(.26f, .13f, .055f), metal: .58f, gloss: .57f),
        (key: "Grip", asset: "OxideLeather", shade: new UnityEngine.Color(.14f, .033f, .026f), metal: .03f, gloss: .31f)
    };
    foreach (var tone in palette)
    {
        var material = new UnityEngine.Material(shader) { name = tone.asset };
        material.SetColor("_BaseColor", tone.shade);
        material.SetFloat("_Metallic", tone.metal);
        material.SetFloat("_Smoothness", tone.gloss);
        UnityEditor.AssetDatabase.CreateAsset(material, folder + "/" + tone.asset + ".mat");
        materials.Add(tone.key, material);
    }
    materials.Add("Pommel", materials["Crossguard"]);

    var skins = instance.GetComponentsInChildren<UnityEngine.SkinnedMeshRenderer>();
    if (skins.Length != 4 || System.Linq.Enumerable.Any(skins, skin => !skin.sharedMesh || skin.bones.Length == 0))
        throw new System.InvalidOperationException("Expected four skinned parts with bone bindings.");
    foreach (var skin in skins)
        skin.sharedMaterial = materials[skin.gameObject.name];

    var animator = instance.GetComponent<UnityEngine.Animator>();
    if (!animator || !animator.avatar || !animator.avatar.isValid)
        throw new System.InvalidOperationException("Generic avatar invalid: animator=" + (bool)animator + ", import=" + importer.avatarSetup + ", assets=" + string.Join(", ", System.Linq.Enumerable.Select(UnityEditor.AssetDatabase.LoadAllAssetsAtPath(modelPath), asset => asset.GetType().Name + "/" + asset.name)));
    const string controllerPath = folder + "/FixtureSword.controller";
    var controller = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
    controller.AddMotion(clips[0], 0);
    animator.runtimeAnimatorController = controller;

    var bindings = UnityEditor.AnimationUtility.GetCurveBindings(clips[0]);
    var animated = System.Linq.Enumerable.FirstOrDefault(bindings,
        binding => binding.type == typeof(UnityEngine.Transform) && binding.propertyName.StartsWith("m_LocalRotation"));
    var bone = instance.transform.Find(animated.path);
    if (!bone)
        throw new System.InvalidOperationException("No animated rotation binding found.");
    clips[0].SampleAnimation(instance, 0);
    var atStart = bone.localRotation;
    clips[0].SampleAnimation(instance, 15f / 24f);
    var motion = UnityEngine.Quaternion.Angle(atStart, bone.localRotation);
    if (motion < 20)
        throw new System.InvalidOperationException("Sampled bone rotation did not change as expected.");

    var bounds = new UnityEngine.Bounds();
    bool first = true;
    int triangles = 0;
    foreach (var skin in skins)
    {
        triangles += (int)skin.sharedMesh.GetIndexCount(0) / 3;
        var local = skin.sharedMesh.bounds;
        for (int i = 0; i < 8; ++i)
        {
            var corner = local.center + UnityEngine.Vector3.Scale(local.extents, new UnityEngine.Vector3(
                (i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            var point = instance.transform.InverseTransformPoint(skin.transform.TransformPoint(corner));
            if (first) { bounds = new UnityEngine.Bounds(point, UnityEngine.Vector3.zero); first = false; }
            else bounds.Encapsulate(point);
        }
    }
    var worldLength = instance.transform.TransformVector(UnityEngine.Vector3.up * bounds.size.y).magnitude;
    if (worldLength < 1.10f || worldLength > 1.13f || triangles != 240 || bounds.max.y <= -bounds.min.y)
        throw new System.InvalidOperationException("Unexpected mesh size, topology or orientation: " + bounds + " / " + worldLength + " m / " + triangles);

    var collider = instance.AddComponent<UnityEngine.BoxCollider>();
    collider.center = bounds.center;
    collider.size = bounds.size;
    clips[0].SampleAnimation(instance, 0);
    var prefab = UnityEditor.PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
    if (!prefab || !prefab.GetComponent<UnityEngine.BoxCollider>() ||
        !prefab.GetComponent<UnityEngine.Animator>().runtimeAnimatorController ||
        prefab.GetComponentsInChildren<UnityEngine.SkinnedMeshRenderer>().Length != 4)
        throw new System.InvalidOperationException("Prefab readback failed.");
    UnityEditor.AssetDatabase.SaveAssetIfDirty(controller);
    UnityEditor.AssetDatabase.SaveAssetIfDirty(prefab);

    System.IO.Directory.CreateDirectory(output);
    var unityPreview = System.IO.Path.Combine(output, "unity-preview.png");
    Emberdelve.EditorTools.EmberdelveItemVisualBake.Render(prefab, unityPreview, 500, false);
    if (new System.IO.FileInfo(unityPreview).Length == 0)
        throw new System.InvalidOperationException("The Unity preview is empty.");

    var unityPackage = System.IO.Path.Combine(models, "FixtureSword.unitypackage");
    UnityEditor.AssetDatabase.ExportPackage(folder, unityPackage, UnityEditor.ExportPackageOptions.Recurse);
    if (!System.IO.File.Exists(unityPackage) || new System.IO.FileInfo(unityPackage).Length == 0)
        throw new System.InvalidOperationException("Could not export the smoke prefab and its dependencies.");

    var report = new {
        unity = UnityEngine.Application.unityVersion,
        scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path,
        meshes = skins.Length, triangles, materials = 3, worldLength, bounds = bounds.size.ToString("F6"),
        minY = bounds.min.y, maxY = bounds.max.y,
        collider = collider.GetType().Name, avatar = animator.avatar.isValid ? "Generic" : "invalid",
        clip = clips[0].name, clipSeconds = clips[0].length, curveBindings = bindings.Length,
        sampledBonePath = animated.path, sampledDegrees = motion, prefab = prefabPath, unityPackage, unityPreview
    };
    var json = Newtonsoft.Json.JsonConvert.SerializeObject(report, Newtonsoft.Json.Formatting.Indented);
    System.IO.File.WriteAllText(System.IO.Path.Combine(output, "unity-report.json"), json);
    return json;
}
finally
{
    if (preview.IsValid())
        UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(preview);
    if (!UnityEditor.AssetDatabase.DeleteAsset(folder))
        UnityEngine.Debug.LogError("Asset pipeline smoke could not remove its isolated test folder: " + folder);
}
