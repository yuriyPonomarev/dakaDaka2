using System.Collections.Generic;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Feedback;
using Emberdelve.Flow;
using Emberdelve.Level;
using Emberdelve.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        const string LibraryEffectsPath = Root + "/LibraryEffects";

        [MenuItem("DakaDaka/Crypt Demo/Build LibraryEffects")]
        public static void BuildLibraryEffects()
        {
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                Application.isBatchMode ? NewSceneMode.Single : NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                const string folder = Root + "/MiniMapModules_Raid/";
                GameObject Place(string id, Vector3 position, float yaw)
                {
                    var src = AssetDatabase.LoadAssetAtPath<GameObject>(folder + id + ".prefab");
                    var item = (GameObject)PrefabUtility.InstantiatePrefab(src,scene);
                    item.transform.SetPositionAndRotation(position,Quaternion.Euler(0,yaw,0));
                    PrefabUtility.RecordPrefabInstancePropertyModifications(item.transform);
                    return item;
                }

                var room = Place("Library",Vector3.zero,0);
                // Seal just the six raid connections at the module boundaries.
                for (int i=-8;i<=8;i+=16)
                {
                    Place("Plug_Wall",V3(i,0,-16),0);
                    Place("Plug_Wall",V3(-16,0,i),90);
                    Place("Plug_Wall",V3(16,0,i),-90);
                }

                var layout = ScriptableObject.CreateInstance<DungeonLayoutData>();
                layout.name = layout.levelName = "LibraryEffects";
                layout.gridWidth = layout.gridHeight = 32;
                layout.cellSize = 1;
                layout.origin = V3(-16,0,-16);
                layout.rooms.Add(new RoomSpec { minCell = Vector2Int.zero, maxCell = new Vector2Int(31,31) });
                layout.playerStartCell = new Vector2Int(14,8);
                layout.playerSpawns.Add(layout.playerStartCell);
                AssetDatabase.CreateAsset(layout, LibraryEffectsPath + ".asset");
                T Keep<T>(T obj, string title) where T : Object
                {
                    obj.name = title;
                    AssetDatabase.AddObjectToAsset(obj, layout);
                    return obj;
                }
                Material Surface(string id) => Keep(new Material(Shader.Find("DakaDaka/Cistern/" + id)), id);
                var config = Keep(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameConfig>(Data + "/EmberdelveGameConfig.asset")), "Training");
                config.enableRaidCountdown = false;
                config.objectiveText = "Библиотека  •  J — эффекты";
                var stone = Surface("Stone");
                stone.SetTexture("_Relief", Keep(CisternMap(), "Normals RG • roughness B • AO A"));
                var wax = Surface("Wax");
                var fire = Keep(new Material(Shader.Find("Universal Render Pipeline/Unlit")), "Embers");
                fire.SetColor("_BaseColor", new Color(12, 3.2f, .32f));
                var masonry = room.transform.Find("Architecture").GetComponent<MeshRenderer>();
                var slots = masonry.sharedMaterials;
                if (slots.Length!=RaidSlots) throw new System.InvalidOperationException("Library material slots changed");
                slots[RaidFloor] = slots[RaidWall] = slots[RaidCeiling] = stone;
                masonry.sharedMaterials = slots;
                masonry.shadowCastingMode = ShadowCastingMode.TwoSided;
                PrefabUtility.RecordPrefabInstancePropertyModifications(masonry);

                var spill = new Vector4(1.8f,0,1.44f,3.8f);
                stone.SetVector("_Spill",spill);
                Light Lamp(string id, Vector3 p, Color tint, float power, float radius)
                {
                    var l = new GameObject(id).AddComponent<Light>();
                    l.transform.position = p;
                    l.type = LightType.Point;
                    l.color = tint; l.range = radius; l.intensity = power;
                    return l;
                }
                var candleRoot = new GameObject("Votives").transform;
                candleRoot.position = V3(spill.x,0,spill.y);
                var candles = BuildVotives(candleRoot,wax,fire);
                Lamp("Reading table",V3(-2,1.72f,-3.2f),new Color(1,.62f,.32f),3.7f,5);
                Lamp("Reading table",V3(-2,1.72f,3.2f),new Color(1,.62f,.32f),3.7f,5);
                var moon = Lamp("Moon • soft shadows",V3(3,6,2),new Color(.55f,.78f,1),1.48f,30);
                moon.type = LightType.Directional;
                moon.transform.forward = V3(-.18f,-1,-.14f);
                moon.shadows = LightShadows.Soft; moon.shadowNormalBias = .28f;
                RenderSettings.sun = moon;
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(.32f,.375f,.46f);
                RenderSettings.fog = false;

                var profile = Keep(ScriptableObject.CreateInstance<VolumeProfile>(), "Library HDR");
                var bloom = Keep(profile.Add<Bloom>(), "Bloom");
                bloom.threshold.Override(.74f); bloom.intensity.Override(0.78f); bloom.scatter.Override(.74f);
                Keep(profile.Add<Tonemapping>(),"ACES").mode.Override(TonemappingMode.ACES);
                var volume = new GameObject("Bloom + ACES").AddComponent<Volume>();
                volume.isGlobal = true; volume.sharedProfile = profile;

                var master = new GameObject("Training");
                SetRef(master.AddComponent<LocalCombatAuthority>(),"config",config);
                master.AddComponent<HudController>();
                master.AddComponent<FeedbackDirector>();
                var director = master.AddComponent<RunDirector>();
                var player = BuildPlayer(config,V3(-1.5f,.14f,-7.5f),out var cam);
                Object.DestroyImmediate(cam.transform.Find("Demo_TorchLight").gameObject);
                cam.backgroundColor = new Color(.105f,.18f,.24f);
                cam.farClipPlane = 55;
                cam.fieldOfView = 68;
                var extra = cam.GetUniversalAdditionalCameraData();
                extra.renderShadows = extra.requiresDepthTexture = extra.renderPostProcessing = true;
                extra.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                SetRef(director,"config",config);
                SetRef(director,"fallbackClass",AssetDatabase.LoadAssetAtPath<CharacterClassData>(Data + "/Class_Warrior.asset"));
                SetRef(director,"playerRig",player);
                SetRef(director,"layout",layout);

                GameObject Plane(string id)
                {
                    var plane = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    Object.DestroyImmediate(plane.GetComponent<Collider>());
                    plane.name = id;
                    plane.layer = LayerMask.NameToLayer("Water");
                    plane.GetComponent<Renderer>().sharedMaterial = Surface(id);
                    plane.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                    return plane;
                }
                var pool = Plane("Water");
                pool.transform.SetPositionAndRotation(V3(spill.x,.036f,spill.y),Quaternion.Euler(90,0,0));
                pool.transform.localScale = V3(spill.z*2.4f,spill.w*2.4f,1);
                pool.GetComponent<Renderer>().sharedMaterial.SetVector("_Spill",spill);
                var reflection = pool.AddComponent<CisternReflection>();
                reflection.source = cam;
                var fog = Plane("Mist");
                reflection.mist = fog.transform;
                fog.transform.position = cam.transform.position + cam.transform.forward;
                fog.GetComponent<Renderer>().sharedMaterial.SetFloat("_Library",1);
                fog.transform.localScale = V3(5,3,1);
                var effects = master.AddComponent<CisternEffects>();
                effects.masonry = masonry;
                effects.candles = candles;
                effects.water = reflection;
                effects.grading = volume;
                effects.moon = moon;
                effects.toneShader = Shader.Find("Hidden/DakaDaka/Cistern/Tone");
                foreach(var asset in AssetDatabase.LoadAllAssetsAtPath(LibraryEffectsPath+".asset"))
                    EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssets();
                if (!EditorSceneManager.SaveScene(scene,LibraryEffectsPath+".unity"))
                    throw new System.IO.IOException("Library scene save failed");
                Debug.Log($"Library built with {room.GetComponentsInChildren<Light>().Length} original lights");
            }
            finally
            {
                if (!Application.isBatchMode)
                {
                    SceneManager.SetActiveScene(previous);
                    EditorSceneManager.CloseScene(scene,true);
                }
            }
        }

        static Renderer[] BuildVotives(Transform candleRoot, Material wax, Material fire)
        {
            Vector3 y = Vector3.up;
            var candles = new List<Renderer>();
            for (int i=-1;i<=1;i+=2)
            for (int k=-1;k<=1;k+=2)
            {
                Vector3 center = V3(candleRoot.position.x+i*1.52f,.018f,candleRoot.position.z+k*2.15f);
                for (int j=0;j<5;j++)
                {
                    float h = .21f + .096f*((j*3+1)%5);
                    var basePos = center + V3(i*(j%3-1)*.172f,0,k*(j/3-.5f)*.18f);
                    void Pillar(PrimitiveType shape, string id, Vector3 center, Vector3 scale, Material mat)
                    {
                        var go = GameObject.CreatePrimitive(shape);
                        Object.DestroyImmediate(go.GetComponent<Collider>());
                        go.transform.SetParent(candleRoot);
                        go.name = id; go.transform.position = center; go.transform.localScale = scale;
                        var renderer = go.GetComponent<Renderer>();
                        renderer.sharedMaterial = mat;
                        if (mat == wax) candles.Add(renderer);
                    }
                    Pillar(PrimitiveType.Cylinder,"Beeswax",basePos+y*h/2,V3(.154f,h/2,.154f),wax);
                    Pillar(PrimitiveType.Sphere,"Wick",basePos+y*(h+.056f),V3(.046f,.115f,.046f),fire);
                }
                var lamp = new GameObject("Votive light").AddComponent<Light>();
                lamp.transform.SetParent(candleRoot);
                lamp.transform.position = center+.82f*y;
                lamp.type = LightType.Point;
                lamp.color = new Color(1,.61f,.26f);
                lamp.intensity = 2.85f;
                lamp.range = 4.6f;
                lamp.gameObject.AddComponent<CryptGuideLight>();
            }
            return candles.ToArray();
        }
    }
}
