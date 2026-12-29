#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Interaction;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    internal static class PreviewRooms
    {
        internal static void Show(Transform root, MiniMapPlan plan, IRoomGeometry[] rooms, Transform plugs)
        {
            if (CryptRoomSight.Install(root, plan, rooms, plugs) == null) return;
            var effects = Resources.Load<GameObject>("Emberdelve/CryptRaidEffects");
            if (effects) Object.Instantiate(effects, root, false);
            else Debug.LogWarning("Crypt raid effects prefab missing", root);
        }

        internal static void Light(Transform root, CryptDemoLamps lamps, CryptMiniMapLamps stream,
            CryptLightingData.Lamp[] allLamps, CryptLightingData.Pool[] pools, CryptLightingData.Shaft[] shafts)
        {
            lamps.lamps = (CryptLightingData.Lamp[])allLamps.Clone();
            stream.allLamps = allLamps;
            stream.allPools = pools;
            stream.allShafts = shafts;
            stream.allFogs = new CryptLightingData.Fog[0];
            var urp = new GameObject("URP lights").transform;
            urp.SetParent(root, false);
            foreach (var l in allLamps)
            {
                var light = new GameObject("URP light").AddComponent<Light>();
                light.transform.SetParent(urp, false);
                light.transform.position = l.position;
                light.type = LightType.Point;
                float peak = Mathf.Max(0.001f, Mathf.Max(l.tint.x, Mathf.Max(l.tint.y, l.tint.z)));
                light.color = new Color(l.tint.x / peak, l.tint.y / peak, l.tint.z / peak);
                light.intensity = 3f * peak;
                light.range = 9f;
                light.shadows = LightShadows.None;
            }
        }
    }
}
#endif
