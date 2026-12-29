using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DakaDaka.CryptDemo.EditorTools
{
    public static partial class CryptDemoBuilder
    {
        /// <summary>
        /// Owner (30 Nov): the fog as particles. Every bank from <see cref="MiniFogs"/> becomes a particle system of big
        /// (2-4 m), faint, slowly drifting and turning bluish puffs with a pixel-grit texture (point-filtered, like the
        /// stone), soft where they meet the floor. The bank's density sets how many puffs and how opaque they are.
        /// The demo shader's analytic fog banks are no longer fed (their code stays for the older experiments).
        /// </summary>
        /// <summary>The puff material, made once per build by <see cref="MiniFogParticles"/>.</summary>
        private static Material miniFogMat;

        private static void MiniFogParticles(Transform parent, IEnumerable<MiniModule> modules, Object container)
        {
            if (miniFogMat == null) miniFogMat = MiniFogMaterial(container);
            var mat = miniFogMat;
            MiniFogBanks(parent, modules, mat);
        }

        private static Material MiniFogMaterial(Object container)
        {
            // 32 px puff: a soft disc broken by lumpy noise, point-filtered for chunky pixels
            const int px = 32;
            var tex = new Texture2D(px, px, TextureFormat.RGBA32, false) { name = "CryptMiniMap_FogPuff", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var cols = new Color[px * px];
            for (int y = 0; y < px; y++)
                for (int x = 0; x < px; x++)
                {
                    float u = (x + 0.5f) / px * 2f - 1f, v = (y + 0.5f) / px * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float lump = 0.65f + 0.35f * Mathf.PerlinNoise(x * 0.23f + 3.1f, y * 0.23f + 7.7f) + 0.25f * (Mathf.PerlinNoise(x * 0.55f, y * 0.55f) - 0.5f);
                    float a = Mathf.Clamp01(1f - r / Mathf.Max(0.2f, lump));
                    a = a * a * (3f - 2f * a);
                    a = Mathf.Round(a * 6f) / 6f; // a few flat alpha steps: faceted, like the low-poly look
                    cols[y * px + x] = new Color(1f, 1f, 1f, a);
                }
            tex.SetPixels(cols);
            tex.Apply(false, false);
            AssetDatabase.AddObjectToAsset(tex, container);

            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var mat = new Material(shader) { name = "CryptMiniMap_FogPuff" };
            mat.SetTexture("_BaseMap", tex);
            // the raid look tints the banks to the raid's own fog (dim violet-grey, Emberdelve level fog 0.075/0.067/0.075)
            mat.SetColor("_BaseColor", miniRaidLook ? new Color(0.17f, 0.16f, 0.18f, 1f) : new Color(0.42f, 0.58f, 0.72f, 1f));
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetFloat("_SoftParticlesEnabled", 1f);
            mat.SetVector("_SoftParticleFadeParams", new Vector4(0f, 1f / 1.4f, 0f, 0f));
            mat.EnableKeyword("_SOFTPARTICLES_ON");
            mat.renderQueue = (int)RenderQueue.Transparent;
            AssetDatabase.AddObjectToAsset(mat, container);
            return mat;
        }

        private static void MiniFogBanks(Transform parent, IEnumerable<MiniModule> modules, Material mat)
        {
            var root = new GameObject("Fog (particles)");
            root.transform.SetParent(parent, false);
            int n = 0;
            foreach (MiniModule m in modules)
                foreach (CryptLightingData.Fog f in m.fogs)
                {
                    // the bank's centre sits on its floor: puffs fill the upper half of its ellipsoid
                    var go = new GameObject(m.id + " fog " + (++n));
                    go.transform.SetParent(root.transform, false);
                    go.transform.localPosition = f.centre + Vector3.up * (f.radii.y * 0.38f);
                    var ps = go.AddComponent<ParticleSystem>();
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    float area = f.radii.x * f.radii.z;
                    int count = Mathf.Clamp(Mathf.RoundToInt(area * (0.9f + f.density * 3.5f)), 8, 90);
                    float life = 16f;

                    var main = ps.main;
                    main.loop = true;
                    main.prewarm = true;
                    main.duration = life;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.8f, life * 1.2f);
                    main.startSpeed = 0f;
                    main.startSize = new ParticleSystem.MinMaxCurve(2.2f, 4.2f);
                    main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                    float alpha = Mathf.Clamp(0.06f + f.density * 0.45f, 0.06f, 0.2f);
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, alpha * 0.7f), new Color(0.85f, 0.95f, 1f, alpha));
                    main.maxParticles = count;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;

                    var emission = ps.emission;
                    emission.rateOverTime = count / life;

                    var shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.Box;
                    shape.scale = new Vector3(f.radii.x * 1.6f, f.radii.y * 0.7f, f.radii.z * 1.6f);

                    var vel = ps.velocityOverLifetime;
                    vel.enabled = true;
                    vel.space = ParticleSystemSimulationSpace.World;
                    vel.x = new ParticleSystem.MinMaxCurve(-0.09f, 0.09f);
                    vel.y = new ParticleSystem.MinMaxCurve(-0.01f, 0.025f);
                    vel.z = new ParticleSystem.MinMaxCurve(-0.09f, 0.09f);

                    var rot = ps.rotationOverLifetime;
                    rot.enabled = true;
                    rot.z = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);

                    var size = ps.sizeOverLifetime;
                    size.enabled = true;
                    size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.85f, 1f, 1.2f));

                    var col = ps.colorOverLifetime;
                    col.enabled = true;
                    var grad = new Gradient();
                    grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                                 new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
                    col.color = grad;

                    var pr = go.GetComponent<ParticleSystemRenderer>();
                    pr.renderMode = ParticleSystemRenderMode.Billboard;
                    pr.sharedMaterial = mat;
                    pr.sortMode = ParticleSystemSortMode.Distance;
                    pr.maxParticleSize = 3f;
                    pr.shadowCastingMode = ShadowCastingMode.Off;
                    pr.receiveShadows = false;
                    ps.Play(true);
                }
        }
        /// <summary>
        /// Owner (30 Nov): "местами густой синеватый туман" - dense bluish fog in places. Banks sit low, in the
        /// hollows and lower levels (pits, sunken floors, crypts) and in a few ground-floor patches, never filling a
        /// whole room; they reach about waist-to-chest height so a standing player looks across their top. Placed
        /// here, apart from the module files, by the coordinator. Local coordinates per module.
        /// </summary>
        private static void MiniFogs(MiniModule m)
        {
            switch (m.id)
            {
                case "Cemetery":
                    m.Fog(new Vector3(0f, -4.6f, 0f), new Vector3(5.4f, 4.4f, 5.4f), 0.225f, 1.3f);   // the burial pit, brimming over its rim
                    m.Fog(new Vector3(-10f, 0f, 9.5f), new Vector3(5f, 1.9f, 5f), 0.15f, 2.1f);       // NW corner under the gallery
                    m.Fog(new Vector3(10f, 0f, -10.5f), new Vector3(4.5f, 1.7f, 4.5f), 0.13f, 2.9f); // SE corner
                    break;
                case "Corridors":
                    m.Fog(new Vector3(0f, -1.6f, 2f), new Vector3(8.5f, 2.2f, 7.5f), 0.11f, 1.7f);   // the sunken chamber floor
                    m.Fog(new Vector3(0f, -4.5f, -7f), new Vector3(7f, 2.0f, 2.5f), 0.225f, 3.3f);    // the undercroft below
                    m.Fog(new Vector3(-13f, 0f, -8f), new Vector3(2.5f, 1.6f, 3f), 0.15f, 0.7f);      // west corridor mouth
                    break;
                case "Pyramid":
                    m.Fog(new Vector3(-9f, 0f, 0f), new Vector3(5f, 1.8f, 12f), 0.1f, 1.1f);         // mist round the west foot
                    m.Fog(new Vector3(9f, 0f, -6f), new Vector3(5f, 1.8f, 7f), 0.1f, 2.7f);          // and the east foot
                    m.Fog(new Vector3(12f, -4f, 0f), new Vector3(3.2f, 2.2f, 4.5f), 0.225f, 2.4f);    // the lower crypt
                    break;
                case "Library":
                    m.Fog(new Vector3(9.2f, -4f, -10.2f), new Vector3(5.5f, 2.2f, 4.5f), 0.2f, 1.9f); // the forbidden archive
                    m.Fog(new Vector3(-12f, 0f, 12f), new Vector3(4.5f, 1.9f, 4.5f), 0.15f, 2.6f);    // under the collapsed balcony
                    break;
                case "Chapel":
                    m.Fog(new Vector3(0f, 0f, -4f), new Vector3(4.2f, 1.7f, 9f), 0.11f, 1.4f);       // creeping up the nave
                    m.Fog(new Vector3(0f, -4f, 7.5f), new Vector3(5.5f, 2.2f, 6.5f), 0.2f, 3.1f);    // the crypt under the altar
                    m.Fog(new Vector3(-12f, 0f, -6f), new Vector3(3.8f, 1.8f, 4.2f), 0.14f, 0.9f);   // under the fallen gallery
                    break;
                case "PitHall":
                    m.Fog(new Vector3(0f, -6f, 0f), new Vector3(6f, 4.5f, 6f), 0.25f, 1.5f);        // the deep pit
                    m.Fog(new Vector3(-10f, 0f, -10f), new Vector3(4f, 1.6f, 4f), 0.13f, 2.8f);      // SW corner
                    break;
                case "Prison":
                    m.Fog(new Vector3(0f, -5f, 0f), new Vector3(3.5f, 3f, 3.5f), 0.3f, 1.2f);        // the oubliette
                    m.Fog(new Vector3(0f, 0f, 0f), new Vector3(8f, 1.4f, 8f), 0.08f, 2.3f);          // low mist round the cells
                    break;
                case "Torture":
                    m.Fog(new Vector3(0f, -6f, 0f), new Vector3(4.5f, 5f, 14f), 0.25f, 1.9f);        // the chasm, filled to the bridge
                    m.Fog(new Vector3(11f, 0f, -10f), new Vector3(4f, 1.5f, 4f), 0.12f, 0.8f);       // under the fallen vault
                    break;
                case "Urns":
                    m.Fog(new Vector3(6f, -3.5f, 4.9f), new Vector3(3.5f, 2.5f, 3.5f), 0.25f, 2.6f); // the burial well
                    m.Fog(new Vector3(-10f, 0f, 3f), new Vector3(4f, 1.4f, 7f), 0.1f, 1.1f);         // among the plinth rows
                    break;
                case "Vault":
                    m.Fog(new Vector3(0f, -0.6f, 0f), new Vector3(7f, 2.0f, 7f), 0.15f, 1.6f);        // round the boss in the sunken ring
                    m.Fog(new Vector3(0f, -4f, 0.2f), new Vector3(4f, 2.0f, 4.8f), 0.225f, 2.2f);     // the ossuary crypt under the sunken ring
                    break;
            }
        }
    }
}
