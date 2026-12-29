using System;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    /// <summary>Inline lighting records shared by authored rooms, map assembly and rendering.</summary>
    public static class CryptLightingData
    {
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
    }
}
