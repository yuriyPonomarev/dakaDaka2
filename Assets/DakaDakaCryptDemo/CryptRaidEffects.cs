using System.Collections;
using System.Collections.Generic;
using Emberdelve.Flow;
using Emberdelve.Level;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DakaDaka.CryptDemo
{
    // One instance under the live modular floor. No scene scans or allocations per rendered room.
    public sealed class CryptRaidEffects : MonoBehaviour
    {
        public Material stone, wax;
        public Renderer mist;
        public Transform wetPatch;
        public Shader tone;

        readonly List<Material> instances = new();
        readonly List<Renderer> masonry = new(), candles = new(), pools = new();
        readonly Dictionary<MiniMapModuleData,Vector4> glows = new();
        MiniMapModuleData[] rooms;
        MiniMapModuleData current;
        Material haze;
        CisternReflection reflection;
        System.Action restoreLight;
        VolumeProfile profile;

        IEnumerator Start()
        {
            var director = FindFirstObjectByType<RunDirector>();
            if (!director) yield break;
            // A client can receive the plan before its local player object has spawned.
            while (director && (!director.Player || !Camera.main)) yield return null;
            if (!director) yield break;
            var moon = RenderSettings.sun;
            if (!moon)
            {
                Debug.LogWarning("Crypt lighting requires the raid sun",this);
                yield break;
            }

            rooms = transform.parent.GetComponentsInChildren<MiniMapModuleData>();
            foreach (var room in rooms) Dress(room);
            if (pools.Count == 0) yield break; // Cemetery is the guaranteed start module.

            // The first royale floor can be retired without unloading the raid scene.
            // Its temporary grading volume follows this object, while the shared sun needs restoring.
            var direction = moon.transform.rotation;
            var tint = moon.color;
            float intensity = moon.intensity, bias = moon.shadowNormalBias, strength = moon.shadowStrength;
            var shadows = moon.shadows;
            var ambient = RenderSettings.ambientLight;
            bool fog = RenderSettings.fog;
            var fall = new Vector3(-.18f,-1,-.14f).normalized;
            restoreLight = () =>
            {
                if (!moon || RenderSettings.sun != moon || moon.transform.forward != fall)
                    return;
                moon.transform.rotation = direction;
                moon.color = tint;
                moon.intensity = intensity;
                moon.shadowNormalBias = bias;
                moon.shadowStrength = strength;
                moon.shadows = shadows;
                RenderSettings.ambientLight = ambient;
                RenderSettings.fog = fog;
            };
            moon.transform.forward = fall;
            moon.color = new Color(.55f,.78f,1);
            moon.intensity = 1.48f;
            moon.shadowNormalBias = .28f;
            moon.shadowStrength = 1;
            moon.shadows = LightShadows.Soft;
            RenderSettings.fog = false;
            RenderSettings.ambientLight = new Color(.32f,.375f,.46f);
            var grading = gameObject.AddComponent<Volume>();
            grading.isGlobal = true;
            grading.priority = 10;
            profile = grading.profile;
            profile.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
            var bloom = profile.Add<Bloom>();
            bloom.threshold.Override(.74f);
            bloom.intensity.Override(.78f);
            bloom.scatter.Override(.74f);
            bloom.tint.Override(Color.white);
            profile.Add<ColorAdjustments>().postExposure.Override(0);

            haze = Copy(mist.sharedMaterial);
            mist.sharedMaterial = haze;
            mist.enabled = true;
            var water = pools[0].gameObject;
            water.SetActive(false);
            reflection = water.AddComponent<CisternReflection>();
            reflection.pools = pools.ToArray();
            reflection.mist = mist.transform;
            UseCamera(Camera.main);
            water.SetActive(true);

            var controls = gameObject.AddComponent<CisternEffects>();
            controls.director = director;
            controls.rooms = masonry.ToArray();
            controls.candles = candles.ToArray();
            controls.water = reflection;
            controls.grading = grading;
            controls.moon = moon;
            controls.toneShader = tone;
        }

        Material Copy(Material template)
        {
            var mat = new Material(template);
            instances.Add(mat);
            return mat;
        }

        void Dress(MiniMapModuleData room)
        {
            var root = room.transform;
            var mesh = root.Find("Architecture")?.GetComponent<MeshRenderer>();
            if (!mesh) return;
            var materials = mesh.sharedMaterials;
            // Same five slots as the raid baker. Preserve the props atlas and emissive flames.
            if (materials.Length != 5) return;
            var material = Copy(stone);
            var p = root.position;
            material.SetVector("_Room",new Vector4(p.x,p.z,room.wallHeight,0));
            Vector4 spill = new Vector4(0,0,-1,-1);
            if (room.moduleId == "Library")
            {
                spill = PlaceWater(room,new Vector3(1.8f,0,0));
                for (int i=-1;i<=1;i+=2)
                {
                    var lamp = new GameObject("Reading table light").AddComponent<Light>();
                    lamp.transform.SetParent(root,false);
                    lamp.transform.localPosition = new Vector3(-2,1.72f,i*3.2f);
                    lamp.gameObject.AddComponent<CryptGuideLight>();
                    lamp.type = LightType.Point;
                    lamp.color = new Color(1,.62f,.32f);
                    lamp.intensity = 3.7f;
                    lamp.range = 5;
                }
            }
            else if (room.moduleId == "Cemetery")
                spill = PlaceWater(room,new Vector3(-11,0,-4.65f));
            material.SetVector("_Spill",spill);
            materials[0] = materials[1] = materials[2] = material;
            mesh.sharedMaterials = materials;
            masonry.Add(mesh);
        }

        Vector4 PlaceWater(MiniMapModuleData room,Vector3 position)
        {
            var patch = Instantiate(wetPatch,room.transform,false);
            patch.localPosition = position;
            var p = patch.position;
            bool swapped = Mathf.Abs(patch.forward.x) > .5f;
            Vector4 footprint(float x,float z) => new Vector4(p.x,p.z,swapped ? z : x,swapped ? x : z);
            var spill = footprint(1.44f,3.8f);
            glows.Add(room,footprint(1.52f,2.15f));
            foreach (var part in patch.GetComponentsInChildren<Renderer>(true))
            {
                if (part.sharedMaterial == wax) candles.Add(part);
                if (part.gameObject.layer != LayerMask.NameToLayer("Water")) continue;
                var surface = Copy(part.sharedMaterial);
                surface.SetVector("_Spill",spill);
                part.sharedMaterial = surface;
                pools.Add(part);
            }
            patch.gameObject.SetActive(true);
            return spill;
        }

        void UseCamera(Camera cam)
        {
            reflection.source = cam;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderShadows = data.requiresDepthTexture = data.renderPostProcessing = true;
        }

        void LateUpdate()
        {
            if (!reflection) return;
            var camera = Camera.main;
            mist.enabled = camera;
            if (!camera) return;
            if (camera != reflection.source) UseCamera(camera);
            // Change the fog anchors only on crossing a room boundary.
            Vector3 eye = camera.transform.position;
            MiniMapModuleData nearest = null;
            float best = float.PositiveInfinity;
            foreach (var room in rooms)
            {
                float distance = (room.transform.position-eye).sqrMagnitude;
                if (distance < best) { nearest = room; best = distance; }
            }
            if (current == nearest) return;
            current = nearest;
            Vector4 beam = Vector4.zero;
            if (current.shafts.Length > 0)
            {
                var shaft = current.shafts[0];
                var p = current.transform.TransformPoint(shaft.centre);
                beam = new Vector4(p.x,p.y+shaft.radii.y,p.z,shaft.radii.x);
                if (current.moduleId == "Library") beam = new Vector4(p.x,6.2f,p.z,3.8f);
            }
            haze.SetVector("_Beam",beam);
            haze.SetVector("_Glow",glows.TryGetValue(current,out var glow) ? glow : new Vector4(1000,1000,0,0));
        }

        void OnDisable()
        {
            restoreLight?.Invoke();
            restoreLight = null;
        }

        void OnDestroy()
        {
            foreach (var material in instances) Destroy(material);
            if (!profile) return;
            foreach (var component in profile.components) Destroy(component);
            Destroy(profile);
        }
    }
}
