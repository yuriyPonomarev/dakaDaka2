using UnityEngine;

namespace DakaDaka.LowPolyTest
{
    /// <summary>Flickers a fire light and stretches its flame meshes.</summary>
    public sealed class LowPolyFlicker : MonoBehaviour
    {
        public Light fire;
        public Transform[] tongues;
        public float amount = 0.25f;
        public float rate = 7f;

        private float baseIntensity;
        private Vector3[] baseScales;
        private float seed;

        void Awake()
        {
            seed = Random.value * 100f;
            if (fire != null) baseIntensity = fire.intensity;
            baseScales = new Vector3[tongues != null ? tongues.Length : 0];
            for (int i = 0; i < baseScales.Length; i++) baseScales[i] = tongues[i].localScale;
        }

        void Update()
        {
            float t = Time.time * rate + seed;
            float n = Mathf.PerlinNoise(t, 0.37f) - 0.5f;
            if (fire != null) fire.intensity = baseIntensity * (1f + n * 2f * amount);
            for (int i = 0; i < baseScales.Length; i++)
            {
                float k = Mathf.PerlinNoise(t * 1.3f, i * 1.7f + 3f) - 0.5f;
                Vector3 s = baseScales[i];
                tongues[i].localScale = new Vector3(s.x * (1f - k * 0.3f), s.y * (1f + k * 0.7f), s.z * (1f - k * 0.3f));
            }
        }
    }
}
