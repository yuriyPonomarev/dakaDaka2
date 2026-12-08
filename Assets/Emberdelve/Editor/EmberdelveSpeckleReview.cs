using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Emberdelve.Data;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Review of the facet speckle (FacetSpeckle.hlsl, owner 8 Dec 2026) on every surface shader: checks that the speckled shaders
    /// compile, then renders each shot twice, with the materials' own _Speckle and with _Speckle 0 (in memory only), into
    /// &lt;shot&gt;_on.png / &lt;shot&gt;_off.png. Shots: rooms of the first build scene (from its lamp boxes), the enemy visuals and the
    /// held weapons in a studio 500 m out (clear of the scene and of float noise).
    /// Batch (mirror only): -executeMethod Emberdelve.EditorTools.EmberdelveSpeckleReview.RenderBatch -spkOut dir [-spkSize WxH]
    /// </summary>
    public static class EmberdelveSpeckleReview
    {
        static readonly string[] Shaders =
        {
            "Emberdelve/Lit Speckle", "DakaDaka/Crypt Demo/Faceted Surface", "DakaDaka/Crypt Study/Faceted Stone and Cloth",
            "DakaDaka/Low Poly Character", "Emberdelve/Dungeon World Stone", "Emberdelve/Dungeon World Stone Relief", "Emberdelve/Dungeon Vertex Colour",
        };

        public static void RenderBatch()
        {
            string folder = Arg("-spkOut") ?? "Logs/review/speckle-everywhere";
            string[] size = (Arg("-spkSize") ?? "960x540").Split('x');
            int width = int.Parse(size[0]), height = int.Parse(size[1]);
            Directory.CreateDirectory(folder);
            int errors = CheckShaders();

            var config = AssetDatabase.LoadAssetAtPath<Emberdelve.Core.GameConfig>("Assets/Emberdelve/Data/EmberdelveGameConfig.asset");
            float fov = config != null ? config.fieldOfView : 68f;
            if (EditorBuildSettings.scenes.Length > 0) EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path, OpenSceneMode.Single);
            var switched = new List<ScriptableRendererFeature>();
            EmberdelveViewmodelPreview.SwitchOffRetro(switched);
            try
            {
                Rooms(folder, width, height, fov);
                Studio(folder, width, height);
            }
            finally
            {
                for (int i = 0; i < switched.Count; i++) if (switched[i] != null) switched[i].SetActive(true);
            }
            Debug.Log("[SpeckleReview] done: " + folder + ", shader errors " + errors);
        }

        static int CheckShaders()
        {
            int errors = 0;
            foreach (string name in Shaders)
            {
                Shader shader = Shader.Find(name);
                if (shader == null) { Debug.LogError("[SpeckleReview] missing shader " + name); errors++; continue; }
                ShaderMessage[] messages = ShaderUtil.GetShaderMessages(shader);
                bool error = ShaderUtil.ShaderHasError(shader);
                Debug.Log("[SpeckleReview] shader " + name + ": " + (error ? "ERROR" : "ok") + ", " + messages.Length + " messages, passes " + shader.passCount
                    + ", _Speckle " + (shader.FindPropertyIndex("_Speckle") >= 0 ? "yes" : "NO"));
                foreach (ShaderMessage m in messages) Debug.Log("[SpeckleReview]   " + m.severity + " " + m.file + ":" + m.line + " " + m.message);
                if (error || shader.FindPropertyIndex("_Speckle") < 0) errors++;
            }
            int speckled = 0, lit = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.Contains("/Archive/")) continue;
                Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null || material.shader == null) continue;
                if (material.HasProperty("_Speckle")) speckled++;
                else if (material.shader.name == "Universal Render Pipeline/Lit") { lit++; Debug.Log("[SpeckleReview] still URP Lit: " + path); }
            }
            Debug.Log("[SpeckleReview] materials with _Speckle " + speckled + ", still URP Lit " + lit);
            return errors;
        }

        /// <summary>
        /// The scene's map assembled in edit mode (seed 20261208, not live: no monsters, nothing saved), then up to four rooms: an
        /// overview from the edge of a lamp box towards its centre and a close look at the nearest wall, eye 1.66 m over the floor,
        /// the scene's lamps streamed to the eye and a point light where the player's torch burns.
        /// </summary>
        static void Rooms(string folder, int width, int height, float fov)
        {
            var assembler = UnityEngine.Object.FindFirstObjectByType<DakaDaka.CryptDemo.MiniMapAssembler>();
            if (assembler == null) { Debug.LogError("[SpeckleReview] no MiniMapAssembler in " + SceneManager.GetActiveScene().path); return; }
            Debug.Log("[SpeckleReview] assembled: " + assembler.Assemble(20261208, false));
            Physics.SyncTransforms();
            DakaDaka.CryptDemo.CryptDemoLamps.Lamp[] all = assembler.stream != null ? assembler.stream.allLamps : new DakaDaka.CryptDemo.CryptDemoLamps.Lamp[0];
            Debug.Log("[SpeckleReview] scene " + SceneManager.GetActiveScene().path + ", lamps " + all.Length);
            var used = new List<Vector3>();
            int shot = 0;
            for (int i = 0; i < all.Length && shot < 4; i++)
            {
                Vector3 centre = (all[i].boxMin + all[i].boxMax) * .5f;
                Vector3 boxSize = all[i].boxMax - all[i].boxMin;
                if (boxSize.x < 4f || boxSize.z < 4f || boxSize.x > 40f || boxSize.z > 40f) continue;
                bool seen = false;
                foreach (Vector3 u in used) seen |= (u - centre).sqrMagnitude < 64f;
                if (seen) continue;
                Vector3 lamp = all[i].position;
                Vector3 out2 = new Vector3(lamp.x - centre.x, 0f, lamp.z - centre.z);
                if (out2.sqrMagnitude < .25f) out2 = new Vector3(boxSize.x, 0f, 0f) * .5f;
                Vector3 eye = centre + out2.normalized * Mathf.Min(out2.magnitude, .3f * Mathf.Min(boxSize.x, boxSize.z));
                if (!Physics.Raycast(new Vector3(eye.x, all[i].boxMax.y - .1f, eye.z), Vector3.down, out RaycastHit floorHit, boxSize.y + 2f)) continue;
                float floorY = floorHit.point.y;
                eye.y = floorY + 1.66f;
                Vector3 look = new Vector3(centre.x - eye.x, 0f, centre.z - eye.z);
                if (look.sqrMagnitude < .01f) look = Vector3.forward;
                Quaternion rotation = Quaternion.LookRotation(look.normalized) * Quaternion.Euler(10f, 0f, 0f);
                used.Add(centre);
                if (assembler.stream != null) assembler.stream.Select(eye);
                else if (assembler.lamps != null) assembler.lamps.Apply();
                string name = "room" + shot;
                Debug.Log("[SpeckleReview] " + name + " lamp " + i + " eye " + eye.ToString("F2") + " centre " + centre.ToString("F2") + " box " + boxSize.ToString("F1"));
                List<GameObject> mobs = shot == 0 ? PlaceMobs(eye, rotation, floorY) : null;   // the mobs stand in the first room, 3.2 m ahead
                Pair(folder, name, width, height, fov, eye, rotation);
                if (mobs != null)
                {
                    Transform warrior = mobs.Count > 1 ? mobs[1].transform : null;
                    if (warrior != null)
                    {
                        Vector3 chest = warrior.position + Vector3.up * 1.25f;
                        Vector3 close = chest + (new Vector3(eye.x, chest.y, eye.z) - chest).normalized * 1.1f;
                        Pair(folder, name + "_mob_close", width, height, fov, close, Quaternion.LookRotation(chest - close));
                    }
                    foreach (GameObject m in mobs) UnityEngine.Object.DestroyImmediate(m);
                }
                // the nearest wall in eight directions, seen from 1.4 m at 30 degrees off its normal
                RaycastHit best = default;
                float bestDistance = float.MaxValue;
                for (int d = 0; d < 8; d++)
                {
                    Vector3 dir = Quaternion.Euler(0f, d * 45f, 0f) * Vector3.forward;
                    if (Physics.Raycast(eye, dir, out RaycastHit hit, 14f) && Mathf.Abs(hit.normal.y) < .3f && hit.distance > 1.6f && hit.distance < bestDistance) { best = hit; bestDistance = hit.distance; }
                }
                if (bestDistance < float.MaxValue)
                {
                    Vector3 side = Vector3.Cross(Vector3.up, best.normal).normalized;
                    Vector3 from = best.point + best.normal * 1.2f + side * .7f;
                    Pair(folder, name + "_wall", width, height, fov, from, Quaternion.LookRotation(best.point - from));
                }
                shot++;
            }
            assembler.Clear();
        }

        static List<GameObject> PlaceMobs(Vector3 eye, Quaternion view, float floorY)
        {
            var list = new List<GameObject>();
            Vector3 forward = view * Vector3.forward;
            forward.y = 0f;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            string[] variants = { "Minion", "Warrior", "Mage", EnemyData.ArcherVisual };
            for (int i = 0; i < variants.Length; i++)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EmberdelveEnemyVisualFactory.PrefabPath(variants[i]));
                if (prefab == null) { Debug.Log("[SpeckleReview] no enemy visual " + variants[i]); continue; }
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                instance.transform.SetPositionAndRotation(new Vector3(eye.x, floorY, eye.z) + forward * 3.2f + right * ((i - 1.5f) * 1.05f), Quaternion.LookRotation(-forward));
                Pose(instance, variants[i]);
                list.Add(instance);
            }
            return list;
        }

        static void Pose(GameObject instance, string variantName)
        {
            EmberdelveEnemyVisualFactory.Variant variant = EmberdelveEnemyVisualFactory.Find(variantName);
            Animator animator = instance.GetComponentInChildren<Animator>();
            AnimationClip clip = variant != null ? EmberdelveEnemyVisualFactory.FindClip(variant.Idle) : null;
            if (clip != null && animator != null) EmberdelveFirstPersonArms.Evaluate(animator, clip, clip.length * .3f);
        }

        /// <summary>The enemy visuals and the held weapons under a key and a fill light, 500 m out.</summary>
        static void Studio(string folder, int width, int height)
        {
            var set = Emberdelve.Player.WeaponViewModelSet.Load();
            foreach (bool speckle in new[] { true, false })
            {
                var saved = speckle ? null : SpeckleOff();
                try
                {
                    EmberdelveViewmodelPreview.Capture(Path.Combine(folder, "studio_mobs_" + (speckle ? "on" : "off") + ".png"), width, height, 30f, true, (root, camera) =>
                    {
                        string[] variants = { "Minion", "Warrior", "Mage", EnemyData.ArcherVisual };
                        for (int i = 0; i < variants.Length; i++)
                        {
                            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EmberdelveEnemyVisualFactory.PrefabPath(variants[i]));
                            if (prefab == null) continue;
                            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                            instance.transform.SetParent(root, false);
                            instance.transform.localPosition = new Vector3((i - 1.5f) * 1.0f, 0f, 0f);
                            instance.transform.localRotation = Quaternion.identity;
                            Pose(instance, variants[i]);
                        }
                        camera.transform.localPosition = new Vector3(0f, 1.3f, 5.6f);
                        camera.transform.localRotation = Quaternion.Euler(6f, 180f, 0f);
                        root.position = new Vector3(500f, 0f, 500f);
                    });
                    EmberdelveViewmodelPreview.Capture(Path.Combine(folder, "studio_weapons_" + (speckle ? "on" : "off") + ".png"), width, height, 30f, true, (root, camera) =>
                    {
                        int n = set != null && set.entries != null ? set.entries.Length : 0;
                        int placed = 0;
                        for (int i = 0; i < n && placed < 8; i++)
                        {
                            GameObject prefab = set.entries[i] != null ? set.entries[i].prefab : null;
                            if (prefab == null) continue;
                            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                            instance.transform.SetParent(root, false);
                            instance.transform.localPosition = new Vector3((placed - 3.5f) * .32f, .25f, 0f);
                            instance.transform.localRotation = Quaternion.Euler(0f, 90f, 90f);
                            placed++;
                        }
                        camera.transform.localPosition = new Vector3(0f, .85f, 2.6f);
                        camera.transform.localRotation = Quaternion.Euler(8f, 180f, 0f);
                        root.position = new Vector3(500f, 0f, 500f);
                    });
                }
                finally { if (saved != null) Restore(saved); }
            }
        }

        static void Pair(string folder, string name, int width, int height, float fov, Vector3 eye, Quaternion rotation)
        {
            Shoot(Path.Combine(folder, name + "_on.png"), width, height, fov, eye, rotation);
            var saved = SpeckleOff();
            try { Shoot(Path.Combine(folder, name + "_off.png"), width, height, fov, eye, rotation); }
            finally { Restore(saved); }
        }

        static void Shoot(string path, int width, int height, float fov, Vector3 eye, Quaternion rotation)
        {
            var go = new GameObject("SpeckleReviewCamera");
            try
            {
                Camera camera = go.AddComponent<Camera>();
                camera.fieldOfView = fov;
                camera.nearClipPlane = .02f;
                camera.farClipPlane = 120f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                go.transform.SetPositionAndRotation(eye, rotation);
                // the player's held torch (HandheldTorchVisual: 4.5 at 12 m) where the crypt shaders put it
                var torch = new GameObject("SpeckleReviewTorch").AddComponent<Light>();
                torch.transform.SetParent(go.transform, false);
                torch.transform.localPosition = new Vector3(-.30f, .118f, .26f);
                torch.type = LightType.Point;
                torch.color = new Color(1f, .62f, .36f);
                torch.intensity = Emberdelve.Player.HandheldTorchVisual.LightIntensity;
                torch.range = Emberdelve.Player.HandheldTorchVisual.LightRange;
                torch.enabled = SceneManager.GetActiveScene().path.Length > 0;
                var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                RenderTexture.active = null;
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(texture);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        static Dictionary<Material, float> SpeckleOff()
        {
            var saved = new Dictionary<Material, float>();
            foreach (Material m in Resources.FindObjectsOfTypeAll<Material>())
                if (m != null && m.HasProperty("_Speckle")) { saved[m] = m.GetFloat("_Speckle"); m.SetFloat("_Speckle", 0f); }
            return saved;
        }

        static void Restore(Dictionary<Material, float> saved)
        {
            foreach (var pair in saved) if (pair.Key != null) pair.Key.SetFloat("_Speckle", pair.Value);
        }

        static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
