using Emberdelve.Feedback;
using Emberdelve.Level;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        // Keep the shaders and packed map referenced in player builds, independently of demo scenes.
        [MenuItem("DakaDaka/Crypt Demo/Build Raid Effects")]
        public static void BuildRaidEffects()
        {
            const string path = "Assets/Emberdelve/Resources/Emberdelve/CryptRaidEffects";
            var map = CisternMap();
            AssetDatabase.CreateAsset(map,path+".asset");
            Material Surface(string name, string shader = null)
            {
                var mat = new Material(Shader.Find(shader ?? "DakaDaka/Cistern/"+name)) { name = name };
                AssetDatabase.AddObjectToAsset(mat,map);
                return mat;
            }
            var go = new GameObject("CryptRaidEffects");
            try
            {
                var fx = go.AddComponent<CryptRaidEffects>();
                fx.details = RaidRoomDetails();
                fx.rubble = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/MiniMapModules_Raid/Plug_Rubble.prefab");
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(Root + "/CryptMiniMap_RaidLook_Generated.asset"))
                    if (asset is Material dust && dust.name == "CryptMiniMap_Raid_Dust") fx.dust = dust;
                CryptRaidEffects.Finish Finish(string material, string texture, Color tint) => new()
                {
                    source = AssetDatabase.LoadAssetAtPath<Material>("Assets/Emberdelve/Art/"+material+".mat"),
                    albedo = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/"+texture),
                    tint = tint
                };
                fx.finishes = new[]
                {
                    Finish("Materials/Iron_Dark",
                        "Emberdelve/Art/Materials/FirstPerson/PlateGauntlet_Iron.png",new Color(0.127f,0.128f,0.136f)),
                    Finish("Materials/Loot_Coin",
                        "Emberdelve/Art/Materials/FirstPerson/VelvetGlove_Gold.png",new Color(0.655f,0.518f,0.274f)),
                    Finish("Generated/PrimitiveProps/Materials/PH_Bone",
                        "DakaDakaCryptDemo/CryptBone.png",new Color(0.72f,0.73f,0.695f)),
                    Finish("Generated/PrimitiveProps/Materials/PH_Cloth",
                        "Emberdelve/Art/Models/Original/BellKeeper/FuneraryLinen.png",new Color(0.285f,0.095f,0.08f)),
                    Finish("Generated/PrimitiveProps/Materials/PH_ClothDark",
                        "Emberdelve/Art/Models/Original/BellKeeper/FuneraryLinen.png",new Color(0.119f,0.107f,0.095f)),
                    Finish("Generated/PrimitiveProps/Materials/PH_Rust",
                        "Emberdelve/Art/Materials/Undead/Undead_Rust.png",new Color(1f,0.96f,0.93f)),
                };
                fx.stone = Surface("Stone");
                fx.stone.SetTexture("_Relief",map);
                fx.tone = Shader.Find("Hidden/DakaDaka/Cistern/Tone");
                var wax = RaidVertexMaterial("Wax", null);
                var fire = RaidVertexMaterial("Embers", null, true);
                fire.SetFloat("_FlameScale",.115f);
                fire.SetFloat("_FlameGlow",3.4f);
                AssetDatabase.AddObjectToAsset(wax,map);
                AssetDatabase.AddObjectToAsset(fire,map);

                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.DestroyImmediate(quad.GetComponent<Collider>());
                quad.name = "ContactShading";
                quad.transform.SetParent(go.transform,false);
                quad.transform.localScale = V3(5,3,1);
                fx.contactShading = quad.GetComponent<Renderer>();
                fx.contactShading.shadowCastingMode = ShadowCastingMode.Off;
                fx.contactShading.sharedMaterial = Surface("ContactShading","DakaDaka/Cistern/Mist");
                fx.contactShading.sharedMaterial.SetFloat("_FogAmount",0);
                fx.contactShading.enabled = false;

                var mesh = RaidCandleCluster();
                AssetDatabase.AddObjectToAsset(mesh,map);
                var group = new GameObject("Pillar candles");
                group.SetActive(false);
                group.transform.SetParent(go.transform,false);
                group.AddComponent<MeshFilter>().sharedMesh = mesh;
                fx.candleCluster = group.AddComponent<MeshRenderer>();
                fx.candleCluster.sharedMaterials = new[] { wax, fire };

                var lamp = new GameObject("Votive light").AddComponent<Light>();
                lamp.transform.SetParent(group.transform,false);
                lamp.transform.localPosition = Vector3.up * .78f;
                lamp.type = LightType.Point;
                lamp.color = new Color(1,.61f,.26f);
                lamp.intensity = 2.85f;
                lamp.range = 4.6f;
                lamp.gameObject.AddComponent<CryptGuideLight>();
                lamp.gameObject.AddComponent<TorchFlicker>();

                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path+".asset"))
                    EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssets();
                if (!PrefabUtility.SaveAsPrefabAsset(go,path+".prefab"))
                    throw new System.IO.IOException("Raid effects prefab save failed");
                Debug.Log("Raid effects built");
            }
            finally { Object.DestroyImmediate(go); }
        }

        // Original votive dimensions with the library wax atlas and separately animated flame tips.
        // Bake one shared mesh with just the two occupied slots, independent of the layout RNG.
        static Mesh RaidCandleCluster()
        {
            var saved = (raidStyle, miniRaidLook, masonryStyle, currentMat, lastPickSlot, lastPickPal, lastPickColor);
            try
            {
                raidStyle = miniRaidLook = true;
                masonryStyle = false;
                var g = new Geo();
                MiniOwnRandom(2512, () =>
                {
                    void Candle(float x, float z, float height)
                    {
                        // KitWax flares the foot by 7%. Keep the original 154 mm diameter at the floor.
                        var foot = V3(x,-.004f,z);
                        KitWax(g,foot,height+.004f,.077f/1.07f,12,Pick(KitWaxPal),true);
                        KitFlame(g,V3(x,height+.004f,z),.115f,.023f,false,1,false);
                    }
                    Candle(-.172f, .09f, .402f);
                    Candle(     0, .09f, .594f);
                    Candle( .172f, .09f, .498f);
                    Candle(-.086f,-.09f, .306f);
                    Candle( .086f,-.09f, .210f);
                });
                var mesh = g.ToMesh("Pillar candles");
                mesh.subMeshCount = 2;
                mesh.SetTriangles(g.tm[RaidPropSlot],0);
                mesh.SetTriangles(g.tm[RaidFlameSlot],1);
                return mesh;
            }
            finally
            {
                (raidStyle, miniRaidLook, masonryStyle, currentMat, lastPickSlot, lastPickPal, lastPickColor) = saved;
            }
        }
    }
}
