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
                fx.stone = Surface("Stone");
                fx.stone.SetTexture("_Relief",map);
                fx.tone = Shader.Find("Hidden/DakaDaka/Cistern/Tone");
                fx.wax = Surface("Wax");
                var fire = Surface("Embers","Universal Render Pipeline/Unlit");
                fire.SetColor("_BaseColor",new Color(12,3.2f,.32f));

                Renderer Quad(string name,Transform parent,Vector3 scale)
                {
                    var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    Object.DestroyImmediate(q.GetComponent<Collider>());
                    q.name = name;
                    q.layer = LayerMask.NameToLayer("Water");
                    q.transform.SetParent(parent,false);
                    q.transform.localScale = scale;
                    var renderer = q.GetComponent<Renderer>();
                    renderer.sharedMaterial = Surface(name);
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    return renderer;
                }

                fx.mist = Quad("Mist",go.transform,V3(5,3,1));
                fx.mist.sharedMaterial.SetFloat("_Raid",1);
                fx.mist.enabled = false;
                fx.wetPatch = new GameObject("Votives").transform;
                fx.wetPatch.SetParent(go.transform,false);
                var surface = Quad("Water",fx.wetPatch,V3(1.44f*2.4f,3.8f*2.4f,1));
                surface.transform.localPosition = V3(0,.036f,0);
                surface.transform.localRotation = Quaternion.Euler(90,0,0);
                BuildVotives(fx.wetPatch,fx.wax,fire);
                fx.wetPatch.gameObject.SetActive(false);

                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path+".asset"))
                    EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssets();
                if (!PrefabUtility.SaveAsPrefabAsset(go,path+".prefab"))
                    throw new System.IO.IOException("Raid effects prefab save failed");
                Debug.Log("Raid effects built");
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
