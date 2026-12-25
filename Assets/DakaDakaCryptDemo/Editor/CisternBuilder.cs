using Emberdelve.AI;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Feedback;
using Emberdelve.Flow;
using Emberdelve.Level;
using Emberdelve.Player;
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
        const string CisternPath = Root + "/Cistern";

        [MenuItem("DakaDaka/Crypt Demo/Build Cistern")]
        public static void BuildCistern()
        {
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                Application.isBatchMode ? NewSceneMode.Single : NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                masonryStyle = true;
                masonryWallsOnly = masonryUrpLook = raidStyle = false;
                MResetRandom();
                lastPickSlot = -1;
                rng = new System.Random(2512);
                var layout = ScriptableObject.CreateInstance<DungeonLayoutData>();
                layout.name = layout.levelName = "Cistern";
                layout.gridWidth = 12;
                layout.gridHeight = 14;
                layout.cellSize = 1;
                layout.origin = V3(-6,0,-7);
                layout.rooms.Add(new RoomSpec { minCell = Vector2Int.zero, maxCell = new Vector2Int(11,13) });
                layout.playerStartCell = new Vector2Int(6,1);
                layout.playerSpawns.Add(layout.playerStartCell);
                var template = AssetDatabase.LoadAssetAtPath<DungeonLayoutData>(Data + "/DungeonLayout_AshenHalls.asset").chestSpawns[0];
                layout.chestSpawns.Add(new ChestSpawnSpec {
                    cell = new Vector2Int(3,4), offset = new Vector2(-.65f,-.5f), elevation = .025f,
                    seed = 2512, yaw = 180, lootTable = template.lootTable,
                    bodyMaterial = template.bodyMaterial, lidMaterial = template.lidMaterial });
                AssetDatabase.CreateAsset(layout, CisternPath + ".asset");
                T Keep<T>(T obj, string title) where T : Object
                {
                    obj.name = title;
                    AssetDatabase.AddObjectToAsset(obj, layout);
                    return obj;
                }
                Material Surface(string id) => Keep(new Material(Shader.Find("DakaDaka/Cistern/" + id)), id);
                var config = Keep(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameConfig>(Data + "/EmberdelveGameConfig.asset")), "Training");
                config.enableRaidCountdown = false;
                config.objectiveText = "Цистерна  •  Бессмертие игрока и бота";
                var stone = Surface("Stone");
                stone.SetTexture("_Relief", Keep(CisternMap(), "Normals RG • roughness B • AO A"));
                var wax = Surface("Wax");
                var fire = Keep(new Material(Shader.Find("Universal Render Pipeline/Unlit")), "Embers");
                fire.SetColor("_BaseColor", new Color(12, 3.2f, .32f));
                var room = new GameObject("Cistern • 12 × 14 m").transform;
                int level = LayerMask.NameToLayer(GameConfig.LevelLayerName);
                void SolidBox(string id, Vector3 pos, Vector3 size)
                {
                    var go = new GameObject(id) { layer = level };
                    go.transform.SetParent(room);
                    go.transform.position = pos;
                    go.AddComponent<BoxCollider>().size = size;
                }
                var g = new Geo();
                Vector3 x = Vector3.right, y = Vector3.up, z = Vector3.forward;
                // Recessed mortar closes bevel corners and prevents moonlight through the joints.
                void Mortar(Vector3 p,Vector3 u,Vector3 v,Vector3 face)
                    => g.Quad(p,p+u,p+u+v,p+v,face,C(24,22,20));
                Mortar(V3(-6.15f,-.21f,-7.15f),x*12.3f,z*14.3f,y);
                void Paving(float a, float b, float w, float d, float h = 0)
                {
                    MSkin(g,V3(a,h,b),x,z,y,w,d,1.1f,.9f,Floor,null);
                    SolidBox("Paving", V3(a+w/2,h-.08f,b+d/2),V3(w,.2f,d));
                }
                Paving(-6,-7,12,4);
                Paving(-6,3,12,4);
                Paving(-6,-3,4,6);
                Paving(2,-3,4,6);
                Paving(-2,-3,4,6,-.095f);
                for (int i=0;i<4;i++)
                {
                    var q = Quaternion.Euler(0,90*i,0);
                    float w = i%2==0 ? 12 : 14, d = i%2==0 ? 7 : 6;
                    Vector3 origin = q * V3(-w/2,0,d);
                    Mortar(q*V3(-w/2-.15f,-.21f,d+.14f),q*x*(w+.3f),y*5.74f,q*-z);
                    MSkin(g,origin,q*x,y,q*-z,w,5.4f,.9f,.45f,Ashlar,null);
                    SolidBox("Wall",q*V3(0,2.7f,d+.1f),i%2==0 ? V3(w,5.4f,.25f) : V3(.25f,5.4f,w));
                    for (int j=-1;j<=1;j++)
                    {
                        float center = j * w / 3;
                        float r = w / 8;
                        MRing(g,origin,q*x,y,q*-z,new Arch(w/2+center,r,2.7f),Trim,.34f,.23f);
                        for (int side=-1;side<=1;side+=2)
                        {
                            var mid = q * V3(center + side*(r+.17f),1.35f,d-.1f);
                            var half = i%2==0 ? V3(.17f,1.35f,.14f) : V3(.14f,1.35f,.17f);
                            Box(g,mid-half,mid+half,Pick(Trim));
                            SolidBox("Jamb",mid,half*2);
                        }
                    }
                }
                // Skylight with cross ribs, open to the moon.
                void Roof(float a,float b,float w,float d)
                {
                    MSkin(g,V3(a,5.4f,b),x,z,-y,w,d,1.1f,.9f,Web,null);
                    Mortar(V3(a,5.52f,b),x*w,z*d,-y);
                }
                Roof(-6,-7,12,5); Roof(-6,4,12,3);
                Roof(-6,-2,5,6); Roof(4,-2,2,6);
                for (int i=-1;i<=3;i+=2)
                    Box(g,V3(-1.1f,5.12f,i-.12f),V3(4.1f,5.39f,i+.12f),Pick(Trim));
                Mesh mesh = Keep(g.ToMesh("Cistern"), "Ashlar");
                var masonry = Prop(room, "Masonry", mesh,stone,Vector3.zero,Quaternion.identity).GetComponent<Renderer>();
                masonry.shadowCastingMode = ShadowCastingMode.TwoSided;

                GameObject Dress(string id, Vector3 p)
                {
                    var src = AssetDatabase.LoadAssetAtPath<GameObject>(RaidProps+"/PH_"+id+".prefab");
                    var item = (GameObject)PrefabUtility.InstantiatePrefab(src, room);
                    item.transform.SetPositionAndRotation(p, Quaternion.Euler(0,180,0));
                    PrefabUtility.RecordPrefabInstancePropertyModifications(item.transform);
                    return item;
                }
                Dress("RobedStatue",V3(0,.02f,6.1f));
                SolidBox("Statue",V3(0,1.5f,6.1f),V3(1.3f,3,1.1f));
                Dress("UrnCluster", V3(-4.9f,.02f,-2.35f));
                Dress("RubblePile",V3(4.9f,.02f,5.8f));
                Light Lamp(string id, Vector3 p, Color tint, float power, float radius)
                {
                    var l = new GameObject(id).AddComponent<Light>();
                    l.transform.position = p;
                    l.type = LightType.Point;
                    l.color = tint; l.range = radius; l.intensity = power;
                    return l;
                }
                var candles = new System.Collections.Generic.List<Renderer>();
                for (int i=-1;i<=1;i+=2)
                {
                    var p = V3(i*2.7f,.02f,4.65f);
                    var basket = Dress("IronBrazier",p);
                    foreach(var part in basket.GetComponentsInChildren<MeshRenderer>())
                        if (part.name.StartsWith("Coal"))
                        {
                            part.sharedMaterial = fire;
                            PrefabUtility.RecordPrefabInstancePropertyModifications(part);
                        }
                    SolidBox("Brazier",p+.5f*y,V3(.78f,1,.78f));
                    Lamp("Brazier",p+1.3f*y,new Color(1,.55f,.21f),11,7);
                    for (int j=0;j<5;j++)
                    {
                        float h = .32f + .12f*((j*3)%5);
                        var basePos = V3(i*(2.32f+.22f*(j%3)),.016f,-1.7f+.25f*(j/3));
                        void Pillar(PrimitiveType shape, string id, Vector3 center, Vector3 scale, Material mat)
                        {
                            var go = GameObject.CreatePrimitive(shape);
                            Object.DestroyImmediate(go.GetComponent<Collider>());
                            go.transform.SetParent(room);
                            go.name = id; go.transform.position = center; go.transform.localScale = scale;
                            var renderer = go.GetComponent<Renderer>();
                            renderer.sharedMaterial = mat;
                            if (mat == wax) candles.Add(renderer);
                        }
                        Pillar(PrimitiveType.Cylinder,"Beeswax",basePos+y*h/2,V3(.154f,h/2,.154f),wax);
                        Pillar(PrimitiveType.Sphere,"Wick",basePos+y*(h+.056f),V3(.046f,.115f,.046f),fire);
                    }
                    Lamp("Votives",V3(i*2.55f,.93f,-1.6f),new Color(1,.63f,.28f),3.7f,4.8f);
                }
                Lamp("Cool entrance fill",V3(-3.3f,2.1f,-4.25f),new Color(.47f,.71f,1),2.2f,5);
                var moon = Lamp("Moon • soft shadows",V3(3,6,2),new Color(.55f,.78f,1),2.15f,30);
                moon.type = LightType.Directional;
                moon.transform.forward = V3(-.34f,-1,-.38f);
                moon.shadows = LightShadows.Soft; moon.shadowNormalBias = .28f;
                RenderSettings.sun = moon;
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(.32f,.375f,.46f);
                RenderSettings.fog = false;

                var profile = Keep(ScriptableObject.CreateInstance<VolumeProfile>(), "Cistern HDR");
                var bloom = Keep(profile.Add<Bloom>(), "Bloom");
                bloom.threshold.Override(.74f); bloom.intensity.Override(1.05f); bloom.scatter.Override(.74f);
                Keep(profile.Add<Tonemapping>(),"ACES").mode.Override(TonemappingMode.ACES);
                var volume = new GameObject("Bloom + ACES").AddComponent<Volume>();
                volume.isGlobal = true; volume.sharedProfile = profile;

                var master = new GameObject("Training");
                SetRef(master.AddComponent<LocalCombatAuthority>(),"config",config);
                master.AddComponent<HudController>();
                master.AddComponent<FeedbackDirector>();
                var director = master.AddComponent<RunDirector>();
                var duel = master.AddComponent<CisternDuel>();
                duel.fighter = AssetDatabase.LoadAssetAtPath<CharacterClassData>(Data + "/Class_Warrior.asset");
                duel.player = BuildPlayer(config,V3(-.48f,.14f,-5.7f),out var cam);
                duel.bot = BuildPlayer(config,V3(3.55f,.14f,3.5f),out var other);
                duel.bot.name = "Sparring bot";
                duel.bot.transform.rotation = Quaternion.Euler(0,180,0);
                other.enabled = false; other.tag = "Untagged";
                other.GetComponent<AudioListener>().enabled = false;
                Object.DestroyImmediate(other.transform.Find("Demo_TorchLight").gameObject);
                Object.DestroyImmediate(cam.transform.Find("Demo_TorchLight").gameObject);
                cam.backgroundColor = new Color(.105f,.18f,.24f);
                cam.farClipPlane = 40;
                cam.fieldOfView = 68;
                var extra = cam.GetUniversalAdditionalCameraData();
                extra.renderShadows = extra.requiresDepthTexture = extra.renderPostProcessing = true;
                extra.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                SetRef(director,"config",config);
                SetRef(director,"fallbackClass",duel.fighter);
                SetRef(director,"playerRig",duel.player);
                SetRef(director,"layout",layout);
                var nav = Keep(ScriptableObject.CreateInstance<NavGridData>(), "Navigation");
                nav.width = 12; nav.height = 14; nav.cellSize = 1; nav.origin = layout.origin;
                nav.mask = new string('.',168);
                Physics.SyncTransforms();
                NavGridSurface.Bake(nav,room,1<<level);
                var enemy = EnemyAgent.CreateForFloor(
                    AssetDatabase.LoadAssetAtPath<EnemyData>(Data+"/Enemy_SkeletonAxeman.asset"),nav,config,director,
                    new GameObject("Sentinel").transform,V3(-3.5f,.03f,2.5f),
                    Resources.Load<GameObject>("Emberdelve/NetEnemyVisuals/EnemyVisual_SkeletonAxeman"),"Axeman");
                enemy.transform.rotation = Quaternion.Euler(0,155,0);
                if (!enemy.GetComponent<HealthComponent>()) enemy.gameObject.AddComponent<HealthComponent>();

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
                pool.transform.SetPositionAndRotation(V3(0,-.021f,0),Quaternion.Euler(90,0,0));
                pool.transform.localScale = V3(4,6,1);
                var reflection = pool.AddComponent<CisternReflection>();
                reflection.source = cam;
                var fog = Plane("Mist");
                reflection.mist = fog.transform;
                fog.transform.position = cam.transform.position + z;
                fog.transform.localScale = V3(5,3,1);
                var effects = master.AddComponent<CisternEffects>();
                effects.masonry = masonry;
                effects.candles = candles.ToArray();
                effects.water = reflection;
                effects.grading = volume;
                effects.moon = moon;
                effects.toneShader = Shader.Find("Hidden/DakaDaka/Cistern/Tone");
                foreach(var asset in AssetDatabase.LoadAllAssetsAtPath(CisternPath+".asset"))
                    EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssets();
                if (!EditorSceneManager.SaveScene(scene,CisternPath+".unity"))
                    throw new System.IO.IOException("Cistern scene save failed");
                Debug.Log($"Cistern built: {mesh.triangles.Length/3} masonry triangles");
            }
            finally
            {
                masonryStyle = false;
                if (!Application.isBatchMode)
                {
                    SceneManager.SetActiveScene(previous);
                    EditorSceneManager.CloseScene(scene,true);
                }
            }
        }

        // Tileable multi-scale height field. Store tangent gradients, roughness and cavity in one linear map.
        static Texture2D CisternMap()
        {
            const int n = 256;
            var map = new Texture2D(n,n,TextureFormat.RGBA32,true,true);
            float[,] heights = new float[n,n];
            for (int j=0;j<n;j++)
                for(int i=0;i<n;i++)
                {
                    float u = (float)i/n,v = (float)j/n;
                    for(int f=4;f<=128;f*=2)
                    {
                        float P(float a,float b) => Mathf.PerlinNoise(99+a*f,87+b*f);
                        heights[i,j] += Mathf.Lerp(Mathf.Lerp(P(u,v),P(u-1,v),u),
                            Mathf.Lerp(P(u,v-1),P(u-1,v-1),u),v)/Mathf.Sqrt(f);
                    }
                }
            for (int j=0;j<n;j++)
                for(int i=0;i<n;i++)
                {
                    float H(int x,int y) => heights[(i+x+n)%n,(j+y+n)%n];
                    var normal = new Vector3(H(-1,0)-H(1,0),H(0,-1)-H(0,1),.29f).normalized;
                    float cavity = (H(-3,0)+H(3,0)+H(0,-3)+H(0,3))*.25f-H(0,0);
                    map.SetPixel(i,j,new Color(.5f+.5f*normal.x,.5f+.5f*normal.y,
                        Mathf.Clamp(.66f+H(0,0)-.75f,.25f,.96f),Mathf.Clamp01(1-4*cavity)));
                }
            map.Apply();
            return map;
        }
    }
}
