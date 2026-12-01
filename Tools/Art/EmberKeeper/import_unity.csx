// Import the Ember Keeper and its fireball as standalone visual prefabs. Run in the primary
// DakaDaka Editor (Unity Pipeline script eval, Edit Mode) after
//   blender -b --factory-startup --python Tools/Art/EmberKeeper/unity_stage.py
// The FBX files are the verified animated exports; materials are rebuilt as URP Lit from
// SourceArt/Original/EmberKeeper/materials.json and the staged PNGs. Clip timings stay in
// Logs/acceptance/ember-keeper-animation/clips.json and fireball.json; no AnimationEvents are
// added. Nothing here is gameplay: the game visual, its cloth and the enemy data are built by
// Assets/Emberdelve/Editor/EmberdelveCryptCasters.cs from these assets.
var project = System.IO.Path.GetDirectoryName(Application.dataPath).Replace('\\', '/');
if (!project.Equals("C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff", System.StringComparison.OrdinalIgnoreCase)
    || EditorApplication.isPlayingOrWillChangePlaymode)
    throw new System.InvalidOperationException("Select the primary DakaDaka Editor in Edit Mode.");

const string folder = "Assets/Emberdelve/Art/Models/Original/EmberKeeper";
var proofDir = System.IO.Path.Combine(project, "Logs/acceptance/ember-keeper-unity");
System.IO.Directory.CreateDirectory(proofDir);
var before = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
var wasDirty = before.isDirty;
var palette = Newtonsoft.Json.Linq.JArray.Parse(System.IO.File.ReadAllText(project + "/SourceArt/Original/EmberKeeper/materials.json"));
var keeperMeta = (Newtonsoft.Json.Linq.JObject)Newtonsoft.Json.Linq.JObject.Parse(
    System.IO.File.ReadAllText(project + "/Logs/acceptance/ember-keeper-animation/clips.json"))["clips"];
var ballMeta = (Newtonsoft.Json.Linq.JObject)Newtonsoft.Json.Linq.JObject.Parse(
    System.IO.File.ReadAllText(project + "/Logs/acceptance/ember-keeper-animation/fireball.json"))["clips"];
var shader = Shader.Find("Universal Render Pipeline/Lit");
if (!shader || !shader.isSupported) throw new System.InvalidOperationException("URP Lit unavailable.");
AssetDatabase.ImportAsset(folder, ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceSynchronousImport);
if (!AssetDatabase.IsValidFolder(folder + "/Materials")) AssetDatabase.CreateFolder(folder, "Materials");

// ---------------------------------------------------------------- materials
var materials = new System.Collections.Generic.Dictionary<string, Material>();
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
    var rgb = row["color"];
    var tint = new Color((float)rgb[0], (float)rgb[1], (float)rgb[2], 1f);          // linear, as in Blender
    var file = (string)row["texture"];
    if (file != null)
    {
        var texturePath = folder + "/Textures/" + file;
        var ti = (TextureImporter)AssetImporter.GetAtPath(texturePath);
        if (ti == null) throw new System.IO.FileNotFoundException(texturePath);
        ti.textureType = TextureImporterType.Default;
        ti.sRGBTexture = true;
        ti.alphaSource = TextureImporterAlphaSource.None;
        ti.mipmapEnabled = true;
        ti.wrapMode = TextureWrapMode.Repeat;
        ti.maxTextureSize = 2048;
        ti.SaveAndReimport();
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
        material.SetColor("_BaseColor", Color.white);
    }
    else
    {
        material.SetTexture("_BaseMap", null);
        material.SetColor("_BaseColor", tint.gamma);
    }
    material.SetFloat("_Metallic", (float)row["metallic"]);
    material.SetFloat("_Smoothness", 1f - (float)row["roughness"]);
    material.SetFloat("_Cull", 0f);                    // torn single-layer cloth edges and effect cards, as in Blender
    var strength = (float)row["emission_strength"];
    if (strength > 0f)
    {
        var glow = row["emission"];
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", new Color((float)glow[0], (float)glow[1], (float)glow[2], 1f) * strength);
        // The fire of the burst is its glow alone: with a lit base colour added on top the orange washes out to a pale yellow.
        if (asset.StartsWith("Burst")) material.SetColor("_BaseColor", Color.black);
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;   // like the project's other emissive materials
    }
    else
    {
        material.DisableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", Color.black);
    }
    // See-through fire and soot of the burst: URP Lit transparent, alpha blended, the alpha carried by the base colour.
    var alpha = row["alpha"] != null ? (float)row["alpha"] : 1f;
    var see = alpha < 0.999f;
    var baseColour = material.GetColor("_BaseColor");
    material.SetColor("_BaseColor", new Color(baseColour.r, baseColour.g, baseColour.b, see ? alpha : 1f));
    material.SetFloat("_Surface", see ? 1f : 0f);
    material.SetFloat("_Blend", 0f);                       // alpha
    material.SetFloat("_BlendModePreserveSpecular", 0f);
    material.SetFloat("_AlphaClip", 0f);
    UnityEditor.BaseShaderGUI.SetMaterialKeywords(material);
    EditorUtility.SetDirty(material);
    AssetDatabase.SaveAssetIfDirty(material);
    materials[(string)row["name"]] = material;
    materials[((string)row["name"]).Replace('|', '_')] = material;   // Unity writes the bar in a material name as an underscore
}

// ---------------------------------------------------------------- models and clips
System.Func<string, string, Newtonsoft.Json.Linq.JObject, System.Collections.Generic.Dictionary<string, AnimationClip>> import = (modelPath, prefix, info) =>
{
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
        if (!info.ContainsKey(source)) continue;                       // the concept pose and stray takes stay out
        take.name = source.Substring(prefix.Length);
        take.loopTime = (bool)info[source]["loop"];
        take.lockRootRotation = false;
        take.keepOriginalPositionY = true;
        takes.Add(take);
    }
    if (takes.Count != info.Count || takes.GroupBy(t => t.name).Any(g => g.Count() != 1))
        throw new System.InvalidOperationException(modelPath + ": takes " + string.Join(", ", importer.defaultClipAnimations.Select(t => t.takeName)));
    importer.clipAnimations = takes.ToArray();
    importer.SaveAndReimport();
    return AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>()
        .Where(a => !a.name.StartsWith("__preview__")).ToDictionary(a => a.name);
};
var keeperClips = import(folder + "/EmberKeeper.fbx", "EmberKeeper_", keeperMeta);
var ballClips = import(folder + "/EmberKeeperFireball.fbx", "Fireball_", ballMeta);

// ---------------------------------------------------------------- controllers
// An existing controller is emptied and refilled, never deleted: a new file would get a new GUID and the prefabs
// that point at it can be left with a dead reference.
System.Func<string, UnityEditor.Animations.AnimatorController> fresh = path =>
{
    var existing = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(path);
    if (existing == null) return UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(path);
    var machine = existing.layers[0].stateMachine;
    foreach (var t in machine.anyStateTransitions.ToArray()) machine.RemoveAnyStateTransition(t);
    foreach (var s in machine.states.ToArray()) machine.RemoveState(s.state);
    foreach (var parameter in existing.parameters.ToArray()) existing.RemoveParameter(parameter);
    return existing;
};
System.Func<UnityEditor.Animations.AnimatorState, UnityEditor.Animations.AnimatorState, float, UnityEditor.Animations.AnimatorStateTransition> link = (a, b, seconds) =>
{
    var t = a.AddTransition(b);
    t.duration = seconds; t.hasExitTime = false; t.hasFixedDuration = true;
    return t;
};
var keeperController = fresh(folder + "/EmberKeeper.controller");
var sm = keeperController.layers[0].stateMachine;
var idle = sm.AddState("Idle", new Vector3(300, 0)); idle.motion = keeperClips["Idle"];
var walk = sm.AddState("Walk", new Vector3(300, 90)); walk.motion = keeperClips["Walk"];
var attack = sm.AddState("Attack", new Vector3(560, 0)); attack.motion = keeperClips["Attack"];
var underhand = sm.AddState("AttackUnderhand", new Vector3(560, -90)); underhand.motion = keeperClips["AttackUnderhand"];
var death = sm.AddState("Death", new Vector3(560, 90)); death.motion = keeperClips["Death"];
sm.defaultState = idle;
keeperController.AddParameter("Speed", AnimatorControllerParameterType.Float);
keeperController.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
keeperController.AddParameter("AttackUnderhand", AnimatorControllerParameterType.Trigger);
keeperController.AddParameter("Die", AnimatorControllerParameterType.Trigger);
link(idle, walk, .30f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.Greater, .05f, "Speed");
link(walk, idle, .30f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.Less, .05f, "Speed");
foreach (var throwState in new[] { attack, underhand })
{
    link(idle, throwState, .12f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, throwState.name);
    link(walk, throwState, .20f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, throwState.name);
    var recover = throwState.AddTransition(idle);
    recover.hasExitTime = true; recover.hasFixedDuration = true; recover.duration = .12f;
    recover.exitTime = 1f - .12f / keeperClips[throwState.name].length;
}
var die = sm.AddAnyStateTransition(death);
die.duration = .12f; die.hasFixedDuration = true; die.canTransitionToSelf = false;
die.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "Die");
EditorUtility.SetDirty(keeperController);

var ballController = fresh(folder + "/EmberKeeperFireball.controller");
var bm = ballController.layers[0].stateMachine;
var flight = bm.AddState("Flight", new Vector3(300, 0)); flight.motion = ballClips["Flight"];
var explode = bm.AddState("Explode", new Vector3(560, 0)); explode.motion = ballClips["Explode"];
bm.defaultState = flight;
ballController.AddParameter("Explode", AnimatorControllerParameterType.Trigger);
link(flight, explode, 0f).AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0, "Explode");
EditorUtility.SetDirty(ballController);
AssetDatabase.SaveAssets();

// ---------------------------------------------------------------- prefabs and proof
var report = new System.Text.StringBuilder();
var preview = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
try
{
    System.Func<GameObject, string, Transform> find = (root, name) =>
    {
        var found = root.GetComponentsInChildren<Transform>(true).Where(t => t.name == name).ToArray();
        if (found.Length != 1) throw new System.InvalidOperationException(root.name + ": " + found.Length + " transforms named " + name);
        return found[0];
    };
    System.Func<Transform, string, Color, float, float, Light> lamp = (parent, name, colour, intensity, range) =>
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = colour;
        light.intensity = intensity;
        light.range = range;
        light.shadows = LightShadows.None;
        return light;
    };
    System.Action<GameObject, string> checkSkins = (root, label) =>
    {
        var skins = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        if (skins.Length == 0 || skins.Any(s => s.bones.Length == 0 || s.bones.Any(b => b == null)))
            throw new System.InvalidOperationException(label + ": missing skin bone.");
        var slots = skins.SelectMany(s => s.sharedMaterials).ToArray();
        if (slots.Any(m => !m || m.shader != shader || !AssetDatabase.GetAssetPath(m).StartsWith(folder + "/Materials/", System.StringComparison.Ordinal)))
            throw new System.InvalidOperationException(label + ": unresolved material " + string.Join(", ", slots.Select(m => m ? m.name : "missing")));
        int triangles = skins.Sum(s => Enumerable.Range(0, s.sharedMesh.subMeshCount).Sum(i => (int)s.sharedMesh.GetIndexCount(i) / 3));
        int bones = skins.SelectMany(s => s.bones).Distinct().Count();
        report.AppendLine(label + ": " + skins.Length + " skinned meshes, " + triangles + " triangles, " + bones + " skin bones, "
            + slots.Distinct().Count() + " materials");
    };

    // Unity takes a skinned mesh's bounds from the rest pose and hangs them on one of its bones. Here that bone can be an
    // effect bone the clips shrink to nothing, and the death lies far outside the standing pose, so the bounds are measured
    // over every clip and hung on the armature instead.
    System.Action<GameObject, System.Collections.Generic.IEnumerable<AnimationClip>, string> fitBounds = (root, clips, label) =>
    {
        var skins = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        var armature = skins[0].bones[0];
        while (armature.parent != root.transform) armature = armature.parent;
        var boxes = new Bounds[skins.Length];
        var filled = new bool[skins.Length];
        var baked = new Mesh();
        foreach (var clip in clips)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(clip.length * 30f));
            for (int i = 0; i <= steps; i++)
            {
                clip.SampleAnimation(root, clip.length * i / steps);
                for (int k = 0; k < skins.Length; k++)
                {
                    skins[k].BakeMesh(baked);
                    if (baked.bounds.size.sqrMagnitude < 1e-8f) continue;          // hidden at this moment
                    foreach (var vertex in baked.vertices)
                    {
                        var point = armature.InverseTransformPoint(skins[k].transform.TransformPoint(vertex));
                        if (!filled[k]) { filled[k] = true; boxes[k] = new Bounds(point, Vector3.zero); } else boxes[k].Encapsulate(point);
                    }
                }
            }
        }
        UnityEngine.Object.DestroyImmediate(baked);
        var all = new Bounds(); bool any = false;
        for (int k = 0; k < skins.Length; k++)
        {
            if (!filled[k]) throw new System.InvalidOperationException(label + ": " + skins[k].name + " is never visible in any clip.");
            boxes[k].Expand(.06f);
            skins[k].rootBone = armature;
            skins[k].localBounds = boxes[k];
            skins[k].updateWhenOffscreen = false;
            if (!any) { any = true; all = boxes[k]; } else all.Encapsulate(boxes[k]);
        }
        report.AppendLine("  " + label + " bounds over its clips: " + all.size.ToString("0.00") + " m around " + all.center.ToString("0.00") + " on " + armature.name);
    };

    // The fireball first: the keeper's review prefab refers to it.
    var ball = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/EmberKeeperFireball.fbx"), preview);
    ball.name = "EmberKeeperFireball";
    var ballAnimator = ball.GetComponent<Animator>();
    if (!ballAnimator || !ballAnimator.avatar || !ballAnimator.avatar.isValid) throw new System.InvalidOperationException("Fireball: invalid Generic Avatar.");
    ballAnimator.runtimeAnimatorController = ballController;
    ballAnimator.applyRootMotion = false;
    ballAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
    var shot = ball.AddComponent<Emberdelve.Art.EmberKeeperFireball>();
    shot.animator = ballAnimator;
    shot.ballBone = find(ball, "Ball");
    shot.flashBone = find(ball, "Flash");
    shot.fireBone = find(ball, "Blaze");
    shot.groundOnly = ball.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.name.Contains("ground")).Cast<Renderer>().ToArray();
    if (shot.groundOnly.Length != 1 || ball.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length != 2)
        throw new System.InvalidOperationException("Fireball: expected the burst in two meshes, one of them for the floor.");
    shot.glow = lamp(ball.transform, "Glow", new Color(1f, .62f, .30f), shot.flightIntensity, 7f);
    shot.radius = (float)ballMeta.Parent.Parent["ball_core_radius_m"];
    shot.burstSeconds = (float)ballMeta["Fireball_Explode"]["seconds"];
    checkSkins(ball, "Fireball");
    foreach (var clip in ballClips.Values.OrderBy(c => c.name))
    {
        var expected = (float)ballMeta["Fireball_" + clip.name]["seconds"];
        if (Mathf.Abs(clip.length - expected) > .02f || clip.isLooping != (bool)ballMeta["Fireball_" + clip.name]["loop"])
            throw new System.InvalidOperationException("Fireball " + clip.name + ": " + clip.length + " s, loop " + clip.isLooping);
        float ballPeak = 0, flashPeak = 0, ringPeak = 0;
        for (int i = 0; i <= 42; i++)
        {
            clip.SampleAnimation(ball, clip.length * i / 42f);
            ballPeak = Mathf.Max(ballPeak, Emberdelve.Art.EmberKeeperFire.BoneStrength(shot.ballBone));
            flashPeak = Mathf.Max(flashPeak, Emberdelve.Art.EmberKeeperFire.BoneStrength(shot.flashBone));
            ringPeak = Mathf.Max(ringPeak, Emberdelve.Art.EmberKeeperFire.BoneStrength(find(ball, "Ring")));
        }
        report.AppendLine("  " + clip.name + " " + clip.length.ToString("0.000") + " s loop=" + clip.isLooping + " ball peak " + ballPeak.ToString("0.00")
            + " flash peak " + flashPeak.ToString("0.00") + " ring peak " + ringPeak.ToString("0.00"));
    }
    fitBounds(ball, ballClips.Values, "Fireball");
    ballClips["Flight"].SampleAnimation(ball, 0f);
    var ballPrefab = PrefabUtility.SaveAsPrefabAsset(ball, folder + "/EmberKeeperFireball.prefab");
    UnityEngine.Object.DestroyImmediate(ball);

    var keeper = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/EmberKeeper.fbx"), preview);
    keeper.name = "EmberKeeper";
    var animator = keeper.GetComponent<Animator>();
    if (!animator || !animator.avatar || !animator.avatar.isValid) throw new System.InvalidOperationException("Keeper: invalid Generic Avatar.");
    animator.runtimeAnimatorController = keeperController;
    animator.applyRootMotion = false;
    animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
    var flame = find(keeper, "Flame");
    var heldBall = find(keeper, "Fireball");
    var stream = find(keeper, "FireStream");
    var bowl = find(keeper, "Mount_BrazierFire");
    var palm = find(keeper, "Mount_CastHand_L");
    if (!palm.IsChildOf(find(keeper, "Hand_L")) || !bowl.IsChildOf(find(keeper, "Brazier")) || !find(keeper, "Brazier").IsChildOf(find(keeper, "Staff")))
        throw new System.InvalidOperationException("Keeper: mount hierarchy differs from the rig.");
    var fire = keeper.AddComponent<Emberdelve.Art.EmberKeeperFire>();
    fire.flameBone = flame;
    fire.brazierLight = lamp(bowl, "BrazierLight", new Color(1f, .58f, .24f), fire.fullIntensity, fire.fullRange);
    fire.brazierLight.transform.localPosition = Vector3.zero;
    checkSkins(keeper, "Keeper");

    var keeperNames = new[] { "Idle", "Walk", "Attack", "AttackUnderhand", "Death" };
    foreach (var clip in keeperNames.Select(n => keeperClips[n]))
    {
        var info = keeperMeta["EmberKeeper_" + clip.name];
        var expected = (float)info["seconds"];
        if (Mathf.Abs(clip.length - expected) > .02f || clip.isLooping != (bool)info["loop"])
            throw new System.InvalidOperationException("Keeper " + clip.name + ": " + clip.length + " s, loop " + clip.isLooping);
        float flameMin = 9, flameMax = 0, heldMax = 0, streamMax = 0, lowest = 9;
        int steps = Mathf.RoundToInt(clip.length * 30);
        for (int i = 0; i <= steps; i++)
        {
            clip.SampleAnimation(keeper, clip.length * i / steps);
            float f = Emberdelve.Art.EmberKeeperFire.BoneStrength(flame);
            flameMin = Mathf.Min(flameMin, f); flameMax = Mathf.Max(flameMax, f);
            heldMax = Mathf.Max(heldMax, Emberdelve.Art.EmberKeeperFire.BoneStrength(heldBall));
            streamMax = Mathf.Max(streamMax, Emberdelve.Art.EmberKeeperFire.BoneStrength(stream));
            lowest = Mathf.Min(lowest, Mathf.Min(find(keeper, "Foot_L").position.y, find(keeper, "Foot_R").position.y));
        }
        clip.SampleAnimation(keeper, clip.length);
        float flameEnd = Emberdelve.Art.EmberKeeperFire.BoneStrength(flame);
        report.AppendLine("  " + clip.name + " " + clip.length.ToString("0.000") + " s loop=" + clip.isLooping + " curves " + AnimationUtility.GetCurveBindings(clip).Length
            + " flame " + flameMin.ToString("0.00") + ".." + flameMax.ToString("0.00") + " (end " + flameEnd.ToString("0.00") + ") held ball peak " + heldMax.ToString("0.00")
            + " stream peak " + streamMax.ToString("0.00") + " lowest ankle " + lowest.ToString("0.000") + " m");
        if (clip.name == "Death" && flameEnd > 0f) throw new System.InvalidOperationException("Death: the brazier still burns at the end.");
        if (clip.name != "Death" && flameMin < .3f) throw new System.InvalidOperationException(clip.name + ": the brazier goes out.");
        if (clip.name.StartsWith("Attack") != (heldMax > .9f)) throw new System.InvalidOperationException(clip.name + ": held ball peak " + heldMax);
    }

    fitBounds(keeper, keeperNames.Select(n => keeperClips[n]), "Keeper");

    // Size, facing and the release point, against the Blender measurements.
    keeperClips["Idle"].SampleAnimation(keeper, 0f);
    var baked = new Mesh();
    var bound = new Bounds(); bool first = true;
    foreach (var skin in keeper.GetComponentsInChildren<SkinnedMeshRenderer>())
    {
        skin.BakeMesh(baked);
        foreach (var vertex in baked.vertices)
        {
            var point = skin.transform.TransformPoint(vertex);
            if (first) { first = false; bound = new Bounds(point, Vector3.zero); } else bound.Encapsulate(point);
        }
    }
    UnityEngine.Object.DestroyImmediate(baked);
    var attackInfo = keeperMeta["EmberKeeper_Attack"];
    float releaseAt = (float)attackInfo["release_s"];
    keeperClips["Attack"].SampleAnimation(keeper, releaseAt - 1f / 60f);
    var held = heldBall.position;
    var blender = attackInfo["release_position_m"];                       // Blender x right-to-left, -y ahead, z up
    var expectedHeld = new Vector3(-(float)blender[0], (float)blender[2], -(float)blender[1]);
    report.AppendLine("  idle bounds " + bound.size.ToString("0.00") + " m, lowest " + bound.min.y.ToString("0.000") + "; ball just before the release at "
        + held.ToString("0.000") + ", Blender says " + expectedHeld.ToString("0.000") + " (difference " + Vector3.Distance(held, expectedHeld).ToString("0.000") + " m)");
    if (bound.size.y < 1.7f || bound.size.y > 2.3f || held.z < .4f)
        throw new System.InvalidOperationException("Keeper: unexpected size or facing.");

    // The controller, stepped the way the Animator plays it, with the brazier light following the Flame bone.
    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
    animator.Rebind();
    animator.Update(0f);
    System.Func<string, float, float> run = (state, seconds) =>
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt(seconds * 60));
        for (int i = 0; i < steps; i++) animator.Update(seconds / steps);
        if (!animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer." + state) || animator.IsInTransition(0) && state == "Death")
            throw new System.InvalidOperationException("Controller did not reach " + state);
        fire.Apply();
        return fire.brazierLight.enabled ? fire.brazierLight.intensity : 0f;
    };
    var lit = new System.Collections.Generic.List<string>();
    lit.Add("Idle " + run("Idle", .5f).ToString("0.00"));
    animator.SetFloat("Speed", .26f);
    lit.Add("Walk " + run("Walk", .8f).ToString("0.00"));
    animator.SetTrigger("Attack");
    lit.Add("Attack(draw) " + run("Attack", 1.0f).ToString("0.00"));
    animator.SetFloat("Speed", 0f);
    lit.Add("Idle " + run("Idle", keeperClips["Attack"].length - 1.0f + .3f).ToString("0.00"));
    animator.SetTrigger("AttackUnderhand");
    lit.Add("AttackUnderhand(arm back) " + run("AttackUnderhand", 1.66f).ToString("0.00"));
    lit.Add("Idle " + run("Idle", keeperClips["AttackUnderhand"].length - 1.66f + .3f).ToString("0.00"));
    animator.SetTrigger("Die");
    lit.Add("Death " + run("Death", keeperClips["Death"].length + .3f).ToString("0.00"));
    report.AppendLine("  controller Idle/Walk/Attack/Idle/AttackUnderhand/Idle/Death, brazier light: " + string.Join(", ", lit));
    if (fire.brazierLight.enabled) throw new System.InvalidOperationException("The brazier light is still on after the death.");

    animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
    animator.Rebind();
    keeperClips["Idle"].SampleAnimation(keeper, 0f);
    fire.Apply();
    var keeperPrefab = PrefabUtility.SaveAsPrefabAsset(keeper, folder + "/EmberKeeper.prefab");
    UnityEngine.Object.DestroyImmediate(keeper);

    // Review variant: the same prefab with the looping throw.
    var review = (GameObject)PrefabUtility.InstantiatePrefab(keeperPrefab, preview);
    review.name = "EmberKeeper_ThrowPreview";
    var thrower = review.AddComponent<Emberdelve.Art.EmberKeeperThrowPreview>();
    thrower.animator = review.GetComponent<Animator>();
    if (thrower.animator.runtimeAnimatorController != keeperController) throw new System.InvalidOperationException("The keeper prefab came back without its controller.");
    thrower.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
    thrower.heldBall = find(review, "Fireball");
    thrower.projectile = ballPrefab.GetComponent<Emberdelve.Art.EmberKeeperFireball>();
    thrower.throws = new[] { "Attack", "AttackUnderhand" }.Select(n => new Emberdelve.Art.EmberKeeperThrowPreview.Throw {
        trigger = n, launchAngle = (float)keeperMeta["EmberKeeper_" + n]["throw_angle_deg"], seconds = keeperClips[n].length }).ToArray();
    var reviewPrefab = PrefabUtility.SaveAsPrefabAsset(review, folder + "/EmberKeeper_ThrowPreview.prefab");
    UnityEngine.Object.DestroyImmediate(review);
    foreach (var saved in new[] { keeperPrefab, ballPrefab, reviewPrefab })
    {
        var wanted = saved == ballPrefab ? ballController : keeperController;
        if (saved.GetComponent<Animator>().runtimeAnimatorController != wanted)
            throw new System.InvalidOperationException(saved.name + ": the saved prefab lost its Animator controller.");
    }
    foreach (var saved in new[] { keeperPrefab, ballPrefab, reviewPrefab })
        report.AppendLine("  prefab " + AssetDatabase.GetAssetPath(saved) + " guid " + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(saved)));
}
finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(preview); }
AssetDatabase.SaveAssets();
if (UnityEngine.SceneManagement.SceneManager.GetActiveScene() != before || before.isDirty != wasDirty)
    throw new System.InvalidOperationException("Editor scene context changed.");
var result = "Unity " + Application.unityVersion + ", Edit Mode\n" + report;
System.IO.File.WriteAllText(System.IO.Path.Combine(proofDir, "unity-import.txt"), result);
return result;
