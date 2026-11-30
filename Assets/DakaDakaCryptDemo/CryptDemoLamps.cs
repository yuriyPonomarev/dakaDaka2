using System;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    /// <summary>
    /// Feeds the demo surface shader its lamps, warm haze pools and cool light shafts. The shader has no shadows,
    /// so each lamp carries the box of the space it belongs to and lights nothing outside it.
    /// </summary>
    [ExecuteAlways]
    public sealed class CryptDemoLamps : MonoBehaviour
    {
        public const int MaxLamps = 24, MaxPools = 8, MaxShafts = 4, MaxFogs = 6;

        [Serializable]
        public struct Lamp
        {
            public Vector3 position;
            public Vector3 tint;
            public float falloff;
            [Tooltip("Flicker seed; 0 keeps the lamp steady.")] public float flicker;
            public Vector3 boxMin, boxMax;
        }

        [Serializable]
        public struct Pool
        {
            public Vector3 centre, radii;
            public float strength, flicker;
        }

        [Serializable]
        public struct Shaft
        {
            public Vector3 centre, radii;
            public Vector2 slope;
            public float strength;
        }

        /// <summary>A dense bank of cool bluish fog: hides what lies behind it and glows faintly cold; drifts if seeded.</summary>
        [Serializable]
        public struct Fog
        {
            public Vector3 centre, radii;
            public float density;
            [Tooltip("Drift seed; 0 keeps the bank still.")] public float drift;
        }

        public Lamp[] lamps = new Lamp[0];
        public Pool[] pools = new Pool[0];
        public Shaft[] shafts = new Shaft[0];
        public Fog[] fogs = new Fog[0];
        public bool playerTorch = true;

        private readonly Vector4[] lampPos = new Vector4[MaxLamps], lampTint = new Vector4[MaxLamps], lampMin = new Vector4[MaxLamps], lampMax = new Vector4[MaxLamps];
        private readonly Vector4[] poolPos = new Vector4[MaxPools], poolRadii = new Vector4[MaxPools];
        private readonly Vector4[] shaftPos = new Vector4[MaxShafts], shaftRadii = new Vector4[MaxShafts], shaftSlope = new Vector4[MaxShafts];
        private readonly Vector4[] fogPos = new Vector4[MaxFogs], fogRadii = new Vector4[MaxFogs];

        void OnEnable() { Apply(); }
        void Update() { Apply(); }

        void OnDisable()
        {
            Shader.SetGlobalFloat("_CryptLampCount", 0);
            Shader.SetGlobalFloat("_CryptPoolCount", 0);
            Shader.SetGlobalFloat("_CryptShaftCount", 0);
            Shader.SetGlobalFloat("_CryptFogCount", 0);
            Shader.SetGlobalFloat("_CryptTorch", 0);
        }

        public void Apply()
        {
            int n = Mathf.Min(lamps.Length, MaxLamps);
            for (int i = 0; i < n; i++)
            {
                Lamp l = lamps[i];
                lampPos[i] = new Vector4(l.position.x, l.position.y, l.position.z, l.falloff);
                lampTint[i] = new Vector4(l.tint.x, l.tint.y, l.tint.z, l.flicker);
                lampMin[i] = l.boxMin;
                lampMax[i] = l.boxMax;
            }
            int p = Mathf.Min(pools.Length, MaxPools);
            for (int i = 0; i < p; i++)
            {
                poolPos[i] = new Vector4(pools[i].centre.x, pools[i].centre.y, pools[i].centre.z, pools[i].flicker);
                poolRadii[i] = new Vector4(pools[i].radii.x, pools[i].radii.y, pools[i].radii.z, pools[i].strength);
            }
            int s = Mathf.Min(shafts.Length, MaxShafts);
            for (int i = 0; i < s; i++)
            {
                shaftPos[i] = shafts[i].centre;
                shaftRadii[i] = new Vector4(shafts[i].radii.x, shafts[i].radii.y, shafts[i].radii.z, shafts[i].strength);
                shaftSlope[i] = new Vector4(shafts[i].slope.x, shafts[i].slope.y, 0, 0);
            }
            Shader.SetGlobalVectorArray("_CryptLampPos", lampPos);
            Shader.SetGlobalVectorArray("_CryptLampTint", lampTint);
            Shader.SetGlobalVectorArray("_CryptLampMin", lampMin);
            Shader.SetGlobalVectorArray("_CryptLampMax", lampMax);
            Shader.SetGlobalFloat("_CryptLampCount", n);
            Shader.SetGlobalVectorArray("_CryptPoolPos", poolPos);
            Shader.SetGlobalVectorArray("_CryptPoolRadii", poolRadii);
            Shader.SetGlobalFloat("_CryptPoolCount", p);
            Shader.SetGlobalVectorArray("_CryptShaftPos", shaftPos);
            Shader.SetGlobalVectorArray("_CryptShaftRadii", shaftRadii);
            Shader.SetGlobalVectorArray("_CryptShaftSlope", shaftSlope);
            Shader.SetGlobalFloat("_CryptShaftCount", s);
            int f = fogs == null ? 0 : Mathf.Min(fogs.Length, MaxFogs);
            for (int i = 0; i < f; i++)
            {
                fogPos[i] = new Vector4(fogs[i].centre.x, fogs[i].centre.y, fogs[i].centre.z, fogs[i].drift);
                fogRadii[i] = new Vector4(fogs[i].radii.x, fogs[i].radii.y, fogs[i].radii.z, fogs[i].density);
            }
            Shader.SetGlobalVectorArray("_CryptFogPos", fogPos);
            Shader.SetGlobalVectorArray("_CryptFogRadii", fogRadii);
            Shader.SetGlobalFloat("_CryptFogCount", f);
            Shader.SetGlobalFloat("_CryptTorch", playerTorch ? 1f : 0f);
        }
    }
}
