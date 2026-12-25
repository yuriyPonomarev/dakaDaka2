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
    [DefaultExecutionOrder(9000)]
    public sealed class CryptRaidEffects : MonoBehaviour
    {
        [System.Serializable]
        public struct Finish
        {
            public Material source;
            public Texture2D albedo;
            public Color tint;
        }

        public Finish[] finishes;
        public Material stone;
        public Renderer mist;
        public MeshRenderer candleCluster;
        public Shader tone;

        readonly List<Material> instances = new();
        readonly List<(Renderer mesh, Vector4 room)> masonry = new();
        readonly List<Renderer> candles = new();
        readonly Dictionary<MiniMapModuleData,Vector4> glows = new();
        MiniMapModuleData[] rooms;
        MiniMapModuleData current;
        Material haze;
        Camera source;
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
            foreach (var room in rooms) Dress(room,director.Layout);
            if (rooms.Length == 0) yield break;
            TextureProps();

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
            UseCamera(Camera.main);

            var controls = gameObject.AddComponent<CisternEffects>();
            controls.director = director;
            controls.rooms = masonry.ToArray();
            controls.raidDetail = stone.GetTexture("_Relief");
            controls.candles = candles.ToArray();
            controls.mist = mist;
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

        // The extra set dressing uses single-material primitives. Only replace known
        // untextured finishes under this floor, sharing one instance per source.
        void TextureProps()
        {
            if (finishes == null || finishes.Length == 0) return;
            var replacements = new Dictionary<Material,Material>();
            foreach (var finish in finishes)
            {
                if (!finish.source || !finish.albedo || finish.source.GetTexture("_BaseMap")) continue;
                var mat = Copy(finish.source);
                mat.SetTexture("_BaseMap",finish.albedo);
                mat.SetColor("_BaseColor",finish.tint);
                replacements[finish.source] = mat;
            }
            foreach (var mesh in transform.parent.GetComponentsInChildren<MeshRenderer>(true))
            {
                var source = mesh.sharedMaterial;
                if (source && replacements.TryGetValue(source,out var replacement))
                    mesh.sharedMaterial = replacement;
            }
        }

        void Dress(MiniMapModuleData room,DungeonLayoutData layout)
        {
            var root = room.transform;
            var mesh = root.Find("Architecture")?.GetComponent<MeshRenderer>();
            if (!mesh) return;
            // The baker assigns distinct stone maps to walls, paving and vaults.
            // Send effects through the property block without replacing any of the five slots.
            var p = root.position;
            masonry.Add((mesh,new Vector4(p.x,p.z,p.y + room.wallHeight,0)));
            if (room.moduleId == "Library")
            {
                PlaceCandles(room,layout,new Vector3(2.1f,0,0),1.82f);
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
                PlaceCandles(room,layout,new Vector3(-11.5f,0,-4.43f),1.26f);
        }

        // Position the five wax feet on level paving, clear of rubble and sunken tiles.
        void PlaceCandles(MiniMapModuleData room,DungeonLayoutData layout,Vector3 centre,float halfWidth)
        {
            const float halfDepth = 2.15f;
            var root = room.transform;
            var p = root.TransformPoint(centre);
            bool swapped = Mathf.Abs(root.forward.x) > .5f;
            glows.Add(room,new Vector4(p.x,p.z,swapped ? halfDepth : halfWidth,swapped ? halfWidth : halfDepth));
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                var local = centre + new Vector3(x*halfWidth,0,z*halfDepth);
                if (OverlapsChest(layout,root.TransformPoint(local))) continue;
                var group = Instantiate(candleCluster,root,false);
                group.transform.localPosition = local;
                group.transform.localRotation = z < 0 ? Quaternion.identity : Quaternion.Euler(0,180,0);
                candles.Add(group);
                group.gameObject.SetActive(true);
            }
        }

        static bool OverlapsChest(DungeonLayoutData layout,Vector3 point)
        {
            if (!layout || layout.chestSpawns == null) return false;
            foreach (var spec in layout.chestSpawns)
            {
                if (spec == null || !spec.lootTable) continue;
                var d = point - spec.Ground(layout);
                if (Mathf.Abs(d.y) > 1.5f) continue;
                // ChestSpawner keeps the body axis aligned. Allow for the outer wax feet and clearance.
                var half = ChestSpawner.SizeFor(spec.variant) * (.5f * ChestVisualSet.SizeScaleFor(spec.variant));
                if (Mathf.Abs(d.x) < half.x + .30f && Mathf.Abs(d.z) < half.z + .30f) return true;
            }
            return false;
        }

        void UseCamera(Camera cam)
        {
            source = cam;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderShadows = data.requiresDepthTexture = data.renderPostProcessing = true;
        }

        void LateUpdate()
        {
            if (!haze) return;
            var camera = Camera.main;
            mist.enabled = camera;
            if (!camera) return;
            if (camera != source) UseCamera(camera);
            // Keep the fullscreen fog quad in view without parenting it to the player camera.
            var t = camera.transform;
            mist.transform.SetPositionAndRotation(t.position + t.forward,t.rotation);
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
