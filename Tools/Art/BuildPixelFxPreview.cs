using System;
using System.Collections.Generic;
using System.Linq;
using Emberdelve.Core;
using Emberdelve.Feedback;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class BuildPixelFxPreview
{
    private const string Root = "Assets/Emberdelve";
    private const string AtlasFolder = Root + "/Art/ThirdParty/Pixelfx";
    private const string PrefabFolder = Root + "/Prefabs/VFX/Pixelfx";
    private const string Materials = Root + "/Art/Generated/Pixelfx";
    public const string ScenePath = Root + "/Scenes/PixelfxPreview.unity";

    public static string Build()
    {
        MakeFolder(Root + "/Prefabs/VFX");
        MakeFolder(PrefabFolder);
        MakeFolder(Materials);
        var material = GetMaterial("PixelfxSprite", "Universal Render Pipeline/2D/Sprite-Unlit-Default");
        var splash = BuildEffect("splash", "PixelFx_Splash", 124, material);
        var pickup = BuildEffect("collect-burst", "PixelFx_PickupFlash", 130, material, faceCamera: true, pivotUpPixels: 30);
        var dust = BuildEffect("heavy-landing", "PixelFx_DustCloud", 104, material);
        BuildScene(splash, pickup, dust);
        return $"{ScenePath} | {PrefabFolder} | target={EditorUserBuildSettings.activeBuildTarget}";
    }

    private static GameObject BuildEffect(string atlas, string prefabName, float pixelsPerUnit,
        Material material, bool faceCamera = false, int pivotUpPixels = 0)
    {
        var json = Load<TextAsset>(AtlasFolder + "/" + atlas + ".json");
        var sheet = JsonConvert.DeserializeObject<Sheet>(json.text);
        string path = AtlasFolder + "/" + sheet.meta.image;
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.spritePixelsPerUnit = pixelsPerUnit;
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        importer.SetTextureSettings(settings);
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.SaveAndReimport();

        var factories = new SpriteDataProviderFactories();
        factories.Init();
        var provider = factories.GetSpriteEditorDataProviderFromObject(importer);
        provider.InitSpriteEditorDataProvider();
        var previousIds = provider.GetSpriteRects().ToDictionary(sprite => sprite.name, sprite => sprite.spriteID);
        var rects = new SpriteRect[sheet.frames.Length];
        var nameIds = new List<SpriteNameFileIdPair>(rects.Length);
        for (int i = 0; i < rects.Length; i++)
        {
            var frame = sheet.frames[i];
            var box = frame.frame;
            if (frame.trimmed || frame.rotated || frame.duration <= 0 || box.x < 0 || box.y < 0 ||
                box.w <= 0 || box.h <= 0 || box.x + box.w > sheet.meta.size.w || box.y + box.h > sheet.meta.size.h)
                throw new InvalidOperationException($"Unsupported sprite frame {frame.filename} in {atlas}");
            if (!previousIds.TryGetValue(frame.filename, out GUID id))
                id = GUID.Generate();
            rects[i] = new SpriteRect
            {
                name = frame.filename,
                rect = new Rect(box.x, sheet.meta.size.h - box.y - box.h, box.w, box.h),
                alignment = SpriteAlignment.Custom,
                pivot = new Vector2((float)sheet.meta.pixelfx.pivot[0] / box.w,
                    1f - (float)(sheet.meta.pixelfx.pivot[1] - pivotUpPixels) / box.h),
                spriteID = id
            };
            nameIds.Add(new SpriteNameFileIdPair(frame.filename, id));
        }
        provider.SetSpriteRects(rects);
        provider.GetDataProvider<ISpriteNameFileIdDataProvider>().SetNameFileIdPairs(nameIds);
        provider.Apply();
        importer.SaveAndReimport();

        var sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToDictionary(sprite => sprite.name);
        var root = new GameObject(prefabName);
        try
        {
            var player = root.AddComponent<PixelFxPlayer>();
            var renderer = root.GetComponent<SpriteRenderer>();
            renderer.sharedMaterial = material;
            renderer.spriteSortPoint = SpriteSortPoint.Pivot;
            renderer.sprite = sprites[rects[0].name];
            var serialized = new SerializedObject(player);
            serialized.FindProperty("faceCamera").boolValue = faceCamera;
            var frames = serialized.FindProperty("frames");
            var ends = serialized.FindProperty("frameEndMilliseconds");
            frames.arraySize = ends.arraySize = rects.Length;
            int milliseconds = 0;
            for (int i = 0; i < rects.Length; i++)
            {
                frames.GetArrayElementAtIndex(i).objectReferenceValue = sprites[rects[i].name];
                milliseconds += sheet.frames[i].duration;
                ends.GetArrayElementAtIndex(i).intValue = milliseconds;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabFolder}/{prefabName}.prefab");
        }
        finally { Object.DestroyImmediate(root); }
    }

    private static void BuildScene(GameObject splash, GameObject pickup, GameObject dust)
    {
        Scene previous = SceneManager.GetActiveScene();
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.23f, 0.21f, 0.19f);
            var crypt = (GameObject)PrefabUtility.InstantiatePrefab(
                Load<GameObject>(Root + "/Prefabs/DungeonModules/Crypt_Entry.prefab"), scene);
            var cameraObject = new GameObject("Player eye camera");
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            cameraObject.AddComponent<AudioListener>();
            camera.fieldOfView = Load<GameConfig>(Root + "/Data/EmberdelveGameConfig.asset").fieldOfView;
            camera.nearClipPlane = 0.045f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.035f, .031f, .029f);
            camera.transform.position = new Vector3(0f, 1.66f, -1.05f);
            camera.transform.LookAt(new Vector3(0f, 0.47f, 3.1f));

            AddLight("Warm pool", new Vector3(0f, 2.45f, 2.65f), new Color(1f, 0.76f, 0.52f), 5f, 8f);
            AddLight("Cool fill", new Vector3(-2.2f, 2.25f, 4.7f), new Color(0.57f, 0.72f, 0.8f), 3f, 6f);

            foreach (var light in crypt.GetComponentsInChildren<Light>())
                if ((light.transform.position - camera.transform.position).sqrMagnitude > 100f)
                    light.shadows = LightShadows.None;

            Physics.SyncTransforms();
            Vector3 water = FindFloor(crypt, -1.67f, 4.25f);
            Vector3 loot = FindFloor(crypt, 0f, 3.6f);
            Vector3 stone = FindFloor(crypt, 1.65f, 4.22f);

            var waterMaterial = GetMaterial("PreviewPuddle", "Universal Render Pipeline/Lit");
            waterMaterial.SetColor("_BaseColor", new Color(.07f, .125f, .13f));
            waterMaterial.SetFloat("_Smoothness", 0.68f);
            EditorUtility.SetDirty(waterMaterial);
            AssetDatabase.SaveAssetIfDirty(waterMaterial);
            var puddle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            puddle.name = "Shallow puddle";
            puddle.transform.SetPositionAndRotation(water + Vector3.up * 0.028f, Quaternion.Euler(0, 17, 0));
            puddle.transform.localScale = new Vector3(1.08f, .016f, .72f);
            puddle.GetComponent<Renderer>().sharedMaterial = waterMaterial;
            Object.DestroyImmediate(puddle.GetComponent<Collider>());

            var coin = (GameObject)PrefabUtility.InstantiatePrefab(
                Load<GameObject>(Root + "/Prefabs/Items/Loot/Loot_ember_coin.prefab"), scene);
            coin.name = "Ember coin (preview prop)";
            coin.transform.SetPositionAndRotation(loot + Vector3.up * 0.055f, Quaternion.Euler(63, 24, 0));
            coin.transform.localScale *= 2f;
            PrefabUtility.UnpackPrefabInstance(coin, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            foreach (var behaviour in coin.GetComponentsInChildren<MonoBehaviour>())
                Object.DestroyImmediate(behaviour);
            foreach (var collider in coin.GetComponentsInChildren<Collider>())
                Object.DestroyImmediate(collider);

            var splashPlayer = Place(splash, scene, water + Vector3.up * .05f);
            var pickupPlayer = Place(pickup, scene, loot + Vector3.up * .48f);
            var dustPlayer = Place(dust, scene, stone + Vector3.up * .045f);
            var preview = new GameObject("Pixel effects playback").AddComponent<PixelFxPreview>();
            var serialized = new SerializedObject(preview);
            SetObjects(serialized.FindProperty("effects"), splashPlayer, pickupPlayer, dustPlayer);
            SetObjects(serialized.FindProperty("cues"), null,
                AddCue(pickupPlayer.gameObject, "Pickup_01"), AddCue(dustPlayer.gameObject, "StepDirt_02"));
            serialized.ApplyModifiedPropertiesWithoutUndo();

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException($"Could not save {ScenePath}");
        }
        finally
        {
            if (previous.IsValid() && previous.isLoaded)
                SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static PixelFxPlayer Place(GameObject prefab, Scene scene, Vector3 position)
    {
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        instance.transform.position = position;
        var player = instance.GetComponent<PixelFxPlayer>();
        var serialized = new SerializedObject(player);
        serialized.FindProperty("playOnEnable").boolValue = false;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return player;
    }

    private static Vector3 FindFloor(GameObject module, float x, float z)
    {
        var ray = new Ray(new Vector3(x, 1f, z), Vector3.down);
        var hits = Physics.RaycastAll(ray, 1.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (var hit in hits.OrderBy(hit => hit.distance))
            if (hit.transform.IsChildOf(module.transform) && hit.normal.y > .85f)
                return hit.point;
        throw new InvalidOperationException($"Crypt floor missing at {x}, {z}");
    }

    private static void AddLight(string name, Vector3 position, Color color, float intensity, float range)
    {
        var light = new GameObject(name).AddComponent<Light>();
        light.transform.position = position;
        light.type = LightType.Point;
        light.color = color;
        light.intensity = intensity;
        light.range = range;
    }

    private static AudioSource AddCue(GameObject root, string name)
    {
        var cue = root.AddComponent<AudioSource>();
        cue.clip = Load<AudioClip>(Root + $"/Resources/Emberdelve/Audio/Sfx/{name}.wav");
        cue.playOnAwake = false;
        cue.spatialBlend = 0.8f;
        cue.volume = .65f;
        return cue;
    }

    private static void SetObjects(SerializedProperty array, params Object[] values)
    {
        array.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
            array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    private static void MakeFolder(string path)
    {
        if (!AssetDatabase.IsValidFolder(path))
        {
            int slash = path.LastIndexOf('/');
            AssetDatabase.CreateFolder(path[..slash], path[(slash + 1)..]);
        }
    }

    private static Material GetMaterial(string name, string shaderName)
    {
        string path = $"{Materials}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException($"Shader missing: {shaderName}");
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        return material;
    }

    private static T Load<T>(string path) where T : Object =>
        AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException($"Missing asset: {path}");

    #pragma warning disable CS0649 // Filled from the exported JSON.
    private sealed class Sheet { public Frame[] frames; public Metadata meta; }
    private sealed class Frame { public string filename; public Box frame; public bool rotated, trimmed; public int duration; }
    private sealed class Box { public int x, y, w, h; }
    private sealed class Metadata { public string image; public Box size; public Effect pixelfx; }
    private sealed class Effect { public int[] pivot; }
    #pragma warning restore CS0649
}
