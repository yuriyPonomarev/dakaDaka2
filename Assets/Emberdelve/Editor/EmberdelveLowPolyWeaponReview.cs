#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Review renders of the low-poly weapons (Tools/Art/LowPolyWeapons -> SourceArt/Original/LowPolyWeapons/*.json) with the
    /// real DakaDaka/Low Poly Character material (LowPolyPlayer.mat), in Edit Mode; nothing is imported or saved to assets.
    /// Every view is drawn in two lights: "studio" (URP key, fill and rim with a flat ambient: the shader's path outside the
    /// crypt) and "torch" (only the torch the player carries, the crypt ambient and haze: the first-person look). The lineup
    /// puts the Warrior's right gauntlet (the look being matched) beside the weapons at one scale.
    /// Batch: -executeMethod Emberdelve.EditorTools.EmberdelveLowPolyWeaponReview.RenderBatch [-lpwOut dir] [-lpwOnly id,id]
    /// </summary>
    public static class EmberdelveLowPolyWeaponReview
    {
        const string Source = "SourceArt/Original/LowPolyWeapons";
        const string WarriorParts = "SourceArt/Original/LowPolyPlayers/Warrior_parts.json";
        const string DefaultOut = "Logs/review/lowpoly-weapons-20261207/unity";
        const int Supersample = 2;
        const float CameraDistance = 0.9f;     // the torch is fixed to the camera: about the distance of a held weapon

        static readonly string[] Order = { "short_sword", "arming_sword", "rapier", "two_handed_sword", "warden_maul", "kite_shield", "pitch_torch", "crossbow" };

        // close-up target height (along the weapon, m) and view height (m), as Tools/Art/LowPolyWeapons/build.py
        static readonly Dictionary<string, Vector2> Close = new Dictionary<string, Vector2>
        {
            { "short_sword", new Vector2(.02f, .30f) }, { "arming_sword", new Vector2(0f, .32f) }, { "rapier", new Vector2(.02f, .36f) },
            { "two_handed_sword", new Vector2(.06f, .52f) }, { "warden_maul", new Vector2(.90f, .36f) }, { "pitch_torch", new Vector2(.46f, .30f) },
        };

        static readonly Color StudioBackground = new Color(.135f, .135f, .145f);
        static readonly Color TorchBackground = new Color(.035f, .038f, .045f);

        [Serializable]
        class PartsFile
        {
            public string format;
            public string weapon;
            public Part[] parts;
        }

        [Serializable]
        class Part
        {
            public string name;
            public float[] v, n, c, a, g;
            public int[] t;
        }

        struct View
        {
            public string name;
            public float azimuth, elevation, viewSize;   // viewSize: the larger side of the frame, in metres
            public int width, height;
            public Vector3 target;
        }

        public static void RenderBatch()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            string only = Arg("-lpwOnly");
            Render(Arg("-lpwOut") ?? DefaultOut, only != null ? new HashSet<string>(only.Split(',')) : null);
        }

        [MenuItem("Emberdelve/Debug/Render Low-Poly Weapons (Edit Mode)")]
        public static void RenderMenu()
        {
            if (EditorApplication.isPlaying) { Debug.LogError("[LowPolyWeaponReview] leave Play mode first"); return; }
            Render(DefaultOut, null);
        }

        static void Render(string folder, HashSet<string> only)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(EmberdelveLowPolyClassVisuals.MaterialPath);
            if (material == null) throw new InvalidOperationException("missing " + EmberdelveLowPolyClassVisuals.MaterialPath);
            string tiles = Path.Combine(folder, "tiles");
            Directory.CreateDirectory(tiles);
            var lineStudio = new List<string>();
            var lineTorch = new List<string>();
            if (only == null || only.Contains("gauntlet"))
            {
                // the gauntlet alone at the close-ups' scale (0.32 m frames), for the facet size and tone
                Mesh g = Gauntlet();
                var studio = new List<string>();
                var torch = new List<string>();
                foreach (float az in new[] { 200f, 120f, 300f })
                {
                    var view = new View { name = "g" + az, azimuth = az, elevation = 16f, width = 1000, height = 1000, viewSize = .32f, target = g.bounds.center };
                    studio.Add(Shot(Path.Combine(tiles, "gauntlet_" + az + "_studio.png"), g, material, view, false));
                    torch.Add(Shot(Path.Combine(tiles, "gauntlet_" + az + "_torch.png"), g, material, view, true));
                }
                Compose(Path.Combine(folder, "gauntlet.png"), new List<List<string>> { studio, torch });
                UnityEngine.Object.DestroyImmediate(g);
            }
            if (only == null)
            {
                Mesh gauntlet = Gauntlet();
                var view = new View { name = "line", azimuth = 200f, elevation = 8f, viewSize = 1.52f, target = new Vector3(0f, .52f, 0f), height = 1064 };
                Vector3 size = gauntlet.bounds.size;       // turned 200 degrees: the depth shows too
                view.width = Mathf.Max(300, Mathf.RoundToInt((size.x * .94f + size.z * .34f) * 700f * 1.25f) + 80);
                lineStudio.Add(Shot(Path.Combine(tiles, "line_gauntlet_studio.png"), gauntlet, material, view, false));
                lineTorch.Add(Shot(Path.Combine(tiles, "line_gauntlet_torch.png"), gauntlet, material, view, true));
                UnityEngine.Object.DestroyImmediate(gauntlet);
            }

            foreach (string id in Order)
            {
                if (only != null && !only.Contains(id)) continue;
                string path = Path.Combine(Source, id + ".json");
                if (!File.Exists(path)) { Debug.LogError("[LowPolyWeaponReview] missing " + path); continue; }
                Mesh mesh = Build(id, JsonUtility.FromJson<PartsFile>(File.ReadAllText(path)).parts, null);
                Bounds b = mesh.bounds;
                Debug.Log("[LowPolyWeaponReview] " + id + " " + mesh.triangles.Length / 3 + " triangles, bounds " + b.min.ToString("F3") + " .. " + b.max.ToString("F3"));
                var studio = new List<string>();
                var torch = new List<string>();
                foreach (View view in Views(id, b))
                {
                    studio.Add(Shot(Path.Combine(tiles, id + "_" + view.name + "_studio.png"), mesh, material, view, false));
                    torch.Add(Shot(Path.Combine(tiles, id + "_" + view.name + "_torch.png"), mesh, material, view, true));
                }
                Compose(Path.Combine(folder, id + ".png"), new List<List<string>> { studio, torch });
                if (id != "crossbow")
                {
                    var line = new View
                    {
                        name = "line", azimuth = id == "kite_shield" ? 200f : 20f, elevation = 8f, viewSize = 1.52f, height = 1064,
                        target = new Vector3(b.center.x, id == "kite_shield" ? b.min.y + .72f : .52f, b.center.z),
                        width = Mathf.RoundToInt(Mathf.Max(b.size.x, .06f) * 700f * 1.25f) + 40,
                    };
                    lineStudio.Add(Shot(Path.Combine(tiles, "line_" + id + "_studio.png"), mesh, material, line, false));
                    lineTorch.Add(Shot(Path.Combine(tiles, "line_" + id + "_torch.png"), mesh, material, line, true));
                }
                UnityEngine.Object.DestroyImmediate(mesh);
            }

            if (only == null) Compose(Path.Combine(folder, "lineup.png"), new List<List<string>> { lineStudio, lineTorch });
            Directory.Delete(tiles, true);
            Debug.Log("[LowPolyWeaponReview] done: " + folder);
        }

        const string HeldScene = "Assets/DakaDakaCryptDemo/CryptDemoMasonry.unity";

        /// <summary>The Warrior's first-person shots: the game weapons put in the hands (main, off hand), the low-poly models drawn in their place.</summary>
        static readonly (string name, string main, string off, string model, string offModel, bool guard)[] HeldShots =
        {
            ("short_sword", "ashen_short_sword", null, "short_sword", null, true),
            ("arming_sword", "arming_sword", null, "arming_sword", null, true),
            ("rapier", "ember_rapier", null, "rapier", null, true),
            ("two_handed_sword", "two_handed_sword", null, "two_handed_sword", null, true),
            ("warden_maul", "warden_maul", null, "warden_maul", null, true),
            ("kite_shield", "arming_sword", "emberbulwark_shield", "arming_sword", "kite_shield", true),
            ("pitch_torch", "pitch_torch", null, "pitch_torch", null, false),
            ("crossbow", "ember_crossbow", null, "crossbow", null, false),
        };

        /// <summary>Procedural crossbow parts the fitted model covers (as <c>CrossbowAppearance.Covered</c>).</summary>
        static readonly string[] CrossbowCovered = { "Crossbow_Stock", "Crossbow_Limb", "Crossbow_Limb_Center", "Crossbow_Trigger", "BoltRailLeft", "BoltRailRight", "LatchPlate", "TillerPin" };

        /// <summary>
        /// The low-poly weapons in the Warrior's hands, first person, in the low-poly crypt (CryptDemoMasonry: its lamps, haze and the
        /// player's torch) from the demo player's eye. The game's own path dresses the class arms (WeaponViewModelSet.ArmsFor("warrior"),
        /// SetWeapons, the rest and guard poses of EmberdelveViewmodelPreview.PoseArms, the crossbow's rig and PoseCrossbow); then the held
        /// models stop rendering and the low-poly mesh is drawn in the same transform (same grip origin and frame, see weapons.py).
        /// Batch: -executeMethod Emberdelve.EditorTools.EmberdelveLowPolyWeaponReview.RenderHeldBatch [-lpwOut dir] [-lpwOnly name,name]
        /// [-lpwScene path] [-lpwEye x,y,z,yaw[,pitch]]
        /// </summary>
        public static void RenderHeldBatch()
        {
            string only = Arg("-lpwOnly");
            HashSet<string> shots = only != null ? new HashSet<string>(only.Split(',')) : null;
            // -lpwRebuild 1 (mirror only): first rebuilds the low-poly class bodies and their first-person arms and installs them as the
            // warrior's and archer's arms, as the class body reviews do; without it ArmsFor("warrior") is the plate gauntlets (URP Lit)
            if (Arg("-lpwRebuild") != null) RebuildClassArms();
            string at = Arg("-lpwAt");
            if (at != null)
            {
                // -lpwAt metres (comma-separated for several, each into at-<m>): the review rig of RenderHeldStudio, that far from the world
                // origin; -lpwGameScene 1 first opens the first build scene, as the class body reviews do (its CryptDemoLamps set the crypt
                // globals); -lpwSize WxH (default 960x540)
                if (Arg("-lpwGameScene") != null && EditorBuildSettings.scenes.Length > 0)
                    EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path, OpenSceneMode.Single);
                else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                string[] size = (Arg("-lpwSize") ?? "960x540").Split('x');
                string[] distances = at.Split(',');
                string root = Arg("-lpwOut") ?? DefaultOut + "/held-studio";
                // -lpwSpeckle s1,s2,... renders every distance once per strength (LowPolyPlayer.mat _Speckle, in memory only),
                // into at-<m>-s<s>; -lpwSpeckleCell sets _SpeckleCell; "d:s" pairs a distance with one strength
                string speckle = Arg("-lpwSpeckle");
                var passes = new List<(string d, string s)>();
                foreach (string d in distances)
                {
                    if (d.Contains(":")) { passes.Add((d.Split(':')[0], d.Split(':')[1])); continue; }
                    if (speckle == null) passes.Add((d, null));
                    else foreach (string s in speckle.Split(',')) passes.Add((d, s));
                }
                var player = AssetDatabase.LoadAssetAtPath<Material>(EmberdelveLowPolyClassVisuals.MaterialPath);
                if (Arg("-lpwSpeckleCell") != null) player.SetFloat("_SpeckleCell", float.Parse(Arg("-lpwSpeckleCell"), System.Globalization.CultureInfo.InvariantCulture));
                foreach (var (d, s) in passes)
                {
                    if (s != null) player.SetFloat("_Speckle", float.Parse(s, System.Globalization.CultureInfo.InvariantCulture));
                    Debug.Log("[LowPolyWeaponReview] pass at " + d + " m, speckle " + player.GetFloat("_Speckle") + ", cell " + player.GetFloat("_SpeckleCell"));
                    RenderHeldStudio(passes.Count > 1 ? Path.Combine(root, "at-" + d + (s != null ? "-s" + s : "")) : root, shots,
                        float.Parse(d, System.Globalization.CultureInfo.InvariantCulture), int.Parse(size[0]), int.Parse(size[1]));
                }
                return;
            }
            EditorSceneManager.OpenScene(Arg("-lpwScene") ?? HeldScene, OpenSceneMode.Single);
            RenderHeld(Arg("-lpwOut") ?? DefaultOut + "/held", shots, Arg("-lpwEye"));
        }

        /// <summary>The class body reviews' first step: EmberdelveLowPolyClassVisuals.BuildBatch, then EmberdelveClassBodyArms.Build(true)
        /// (reached by reflection: that builder is another work in progress). Writes assets, so mirror runs only.</summary>
        static void RebuildClassArms()
        {
            EmberdelveLowPolyClassVisuals.BuildBatch();
            Type builder = null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                if ((builder = assembly.GetType("Emberdelve.EditorTools.EmberdelveClassBodyArms")) != null) break;
            if (builder == null) throw new InvalidOperationException("EmberdelveClassBodyArms is not in this project");
            object report = builder.GetMethod("Build", new[] { typeof(bool) }).Invoke(null, new object[] { true });
            Debug.Log("[LowPolyWeaponReview] class arms rebuilt\n" + report + "\nwarrior arms: "
                + AssetDatabase.GetAssetPath(Emberdelve.Player.WeaponViewModelSet.Load().ArmsFor("warrior")));
        }

        static void RenderHeld(string folder, HashSet<string> only, string eyeArg)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(EmberdelveLowPolyClassVisuals.MaterialPath);
            if (material == null) throw new InvalidOperationException("missing " + EmberdelveLowPolyClassVisuals.MaterialPath);
            Emberdelve.Player.WeaponViewModelSet set = Emberdelve.Player.WeaponViewModelSet.Load();
            GameObject armsPrefab = set.ArmsFor("warrior");
            if (armsPrefab == null) throw new InvalidOperationException("no warrior class arms in the WeaponViewModelSet");

            GameObject camObject = GameObject.Find("MainCamera");
            Camera camera = camObject != null ? camObject.GetComponent<Camera>() : Camera.main;
            if (camera == null) throw new InvalidOperationException("no camera in " + SceneManager.GetActiveScene().path);
            // the demo player's camera keeps its settings (post, clear); the player rig it rides on goes (its body stands at the lens)
            Vector3 eye = camera.transform.position;
            Vector3 ahead = camera.transform.forward;
            float yaw = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg, pitch = 0f;
            camera.transform.SetParent(null, true);
            // the demo's own hands stop rendering; their torch (the light the player carries) stays
            foreach (Renderer r in camera.GetComponentsInChildren<Renderer>(true)) if (!(r is ParticleSystemRenderer)) r.enabled = false;
            GameObject player = GameObject.Find("Player_Rig");
            if (player != null) player.SetActive(false);
            if (!string.IsNullOrEmpty(eyeArg))
            {
                string[] e = eyeArg.Split(',');
                eye = new Vector3(float.Parse(e[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(e[1], System.Globalization.CultureInfo.InvariantCulture),
                    float.Parse(e[2], System.Globalization.CultureInfo.InvariantCulture));
                yaw = float.Parse(e[3], System.Globalization.CultureInfo.InvariantCulture);
                if (e.Length > 4) pitch = float.Parse(e[4], System.Globalization.CultureInfo.InvariantCulture);
            }
            camera.transform.SetPositionAndRotation(eye, Quaternion.Euler(pitch, yaw, 0f));
            var config = AssetDatabase.LoadAssetAtPath<Emberdelve.Core.GameConfig>("Assets/Emberdelve/Data/EmberdelveGameConfig.asset");
            camera.fieldOfView = config != null ? config.fieldOfView : 68f;
            camera.nearClipPlane = .05f;
            Debug.Log("[LowPolyWeaponReview] held: eye " + eye.ToString("F2") + " yaw " + yaw.ToString("F1") + " pitch " + pitch.ToString("F1") + " fov " + camera.fieldOfView);
            foreach (MonoBehaviour b in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (b != null && b.GetType().Name == "CryptDemoLamps") b.GetType().GetMethod("Apply")?.Invoke(b, null);

            string tiles = Path.Combine(folder, "tiles");
            Directory.CreateDirectory(tiles);
            var switched = new List<ScriptableRendererFeature>();
            EmberdelveViewmodelPreview.SwitchOffRetro(switched);
            try
            {
                foreach (var shot in HeldShots)
                {
                    if (only != null && !only.Contains(shot.name)) continue;
                    var frames = new List<string>();
                    foreach (float guard in shot.guard ? new[] { 0f, 1f } : new[] { 0f })
                    {
                        string path = Path.Combine(tiles, "held_" + shot.name + (guard > .5f ? "_guard" : "_rest") + ".png");
                        HeldFrame(path, camera, set, armsPrefab, material, shot, guard, 1280 * Supersample, 720 * Supersample);
                        frames.Add(path);
                    }
                    Compose(Path.Combine(folder, "held_" + shot.name + ".png"), new List<List<string>> { frames });
                }
            }
            finally
            {
                for (int i = 0; i < switched.Count; i++) if (switched[i] != null) switched[i].SetActive(true);
            }
            Directory.Delete(tiles, true);
            Debug.Log("[LowPolyWeaponReview] held done: " + folder);
        }

        static void HeldFrame(string path, Camera camera, Emberdelve.Player.WeaponViewModelSet set, GameObject armsPrefab, Material material,
            (string name, string main, string off, string model, string offModel, bool guard) shot, float guard, int width, int height)
        {
            GameObject arms = null, visual = null;
            var meshes = new List<Mesh>();
            try
            {
                arms = Dress(camera, set, armsPrefab, material, shot, guard, meshes, out visual);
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
            finally
            {
                if (arms != null) UnityEngine.Object.DestroyImmediate(arms);
                if (visual != null) UnityEngine.Object.DestroyImmediate(visual);
                foreach (Mesh m in meshes) if (m != null) UnityEngine.Object.DestroyImmediate(m);
            }
        }

        /// <summary>
        /// The Warrior's class arms under <paramref name="camera"/>, dressed and posed the game's way, with the held models replaced by the
        /// low-poly meshes (added to <paramref name="meshes"/>). <paramref name="visual"/>: the crossbow's weapon rig, when one is built.
        /// </summary>
        static GameObject Dress(Camera camera, Emberdelve.Player.WeaponViewModelSet set, GameObject armsPrefab, Material material,
            (string name, string main, string off, string model, string offModel, bool guard) shot, float guard, List<Mesh> meshes, out GameObject visual)
        {
            visual = null;
            var arms = (GameObject)PrefabUtility.InstantiatePrefab(armsPrefab);
            arms.transform.SetParent(camera.transform, false);
            var driver = arms.GetComponent<Emberdelve.Player.FirstPersonArmsDriver>();
            driver.Bind(null, camera, set);
            Emberdelve.Data.WeaponData main = EmberdelveViewmodelPreview.FindWeapon(shot.main);
            Emberdelve.Data.WeaponData off = shot.off != null ? EmberdelveViewmodelPreview.FindWeapon(shot.off) : null;
            if (main == null) throw new InvalidOperationException("weapon " + shot.main + " not found");
            driver.SetWeapons(main, off);
            if (main.IsRanged)
            {
                Emberdelve.Player.WeaponVisualRig rig = Emberdelve.Player.WeaponVisualBuilder.Build(main, camera.transform, camera.transform);
                visual = rig.gameObject;
                driver.SetVisual(rig);
                AnimationClip idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(EmberdelveFirstPersonArms.ClipPath(Emberdelve.Player.FirstPersonArmsDriver.IdleState));
                EmberdelveFirstPersonArms.PoseInstance(arms, idle, .3f);
                rig.SetCrossbowState(true, false, 0f);
                driver.PoseCrossbow(camera.transform, rig.transform, false, 0f, guard > .5f);
                Transform fitted = Find(rig.transform, "Crossbow_Model");
                Transform stock = Find(rig.transform, "Crossbow_Stock");
                Transform frame = fitted != null ? fitted.parent : stock != null ? stock.parent : null;
                if (frame == null) throw new InvalidOperationException("no crossbow frame under " + rig.name);
                if (fitted != null) Hide(fitted, frame, shot.model);
                for (int i = 0; i < frame.childCount; i++)
                {
                    Transform child = frame.GetChild(i);
                    Renderer r = Array.IndexOf(CrossbowCovered, child.name) >= 0 ? child.GetComponent<Renderer>() : null;
                    if (r != null) r.enabled = false;
                }
                meshes.Add(Attach(frame, shot.model, material));
            }
            else
            {
                EmberdelveViewmodelPreview.PoseArms(arms, driver, camera, null, -1f, guard);
                meshes.Add(Swap(arms.transform, "Held_" + shot.main, shot.model, material));
                if (shot.off != null) meshes.Add(Swap(arms.transform, "Held_" + shot.off, shot.offModel, material));
            }
            return arms;
        }

        /// <summary>
        /// The held shots in the review rig the owner's gauntlet screenshot came from (EmberdelveViewmodelPreview.Capture): the scene
        /// <paramref name="at"/> m from the world origin on both axes (Capture: 4000), stone floor, its warm key and cool fill, URP lights
        /// (no crypt globals), one rendered pixel per image pixel. The faceted look of LowPolyCharacter.shader there: the flat normal comes
        /// from screen derivatives of the world position, which at 4000 m are quantised to about half a millimetre, so every pixel's
        /// facet tilts a little (the hammered grain). Supersampling would average it away, so none is used.
        /// </summary>
        static void RenderHeldStudio(string folder, HashSet<string> only, float at, int width, int height)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(EmberdelveLowPolyClassVisuals.MaterialPath);
            if (material == null) throw new InvalidOperationException("missing " + EmberdelveLowPolyClassVisuals.MaterialPath);
            Emberdelve.Player.WeaponViewModelSet set = Emberdelve.Player.WeaponViewModelSet.Load();
            GameObject armsPrefab = set.ArmsFor("warrior");
            if (armsPrefab == null) throw new InvalidOperationException("no warrior class arms in the WeaponViewModelSet");
            var config = AssetDatabase.LoadAssetAtPath<Emberdelve.Core.GameConfig>("Assets/Emberdelve/Data/EmberdelveGameConfig.asset");
            float fov = config != null ? config.fieldOfView : 68f;
            bool scene = !string.IsNullOrEmpty(SceneManager.GetActiveScene().path);
            if (!scene) foreach (string g in new[] { "_CryptTorch", "_CryptLampCount", "_CryptPoolCount", "_CryptShaftCount", "_CryptFogCount" }) Shader.SetGlobalFloat(g, 0f);
            Material floorMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Emberdelve/Art/Materials/Stone_Floor.mat");
            Debug.Log("[LowPolyWeaponReview] held studio at " + at + " m, " + width + "x" + height + ", fov " + fov + ", scene " + SceneManager.GetActiveScene().path
                + ", globals torch " + Shader.GetGlobalFloat("_CryptTorch") + " lamps " + Shader.GetGlobalFloat("_CryptLampCount") + " pools " + Shader.GetGlobalFloat("_CryptPoolCount")
                + " fogs " + Shader.GetGlobalFloat("_CryptFogCount"));

            string tiles = Path.Combine(folder, "tiles");
            Directory.CreateDirectory(tiles);
            foreach (var shot in HeldShots)
            {
                if (only != null && !only.Contains(shot.name)) continue;
                var frames = new List<string>();
                foreach (float guard in shot.guard ? new[] { 0f, 1f } : new[] { 0f })
                {
                    string path = Path.Combine(tiles, "held_" + shot.name + (guard > .5f ? "_guard" : "_rest") + ".png");
                    var meshes = new List<Mesh>();
                    if (scene)
                    {
                        // exactly the class body reviews' path: Capture's rig at 4000 m (floor, lights, near 0.02), then the whole rig moved
                        EmberdelveViewmodelPreview.Capture(path, width, height, fov, true, (root, camera) =>
                        {
                            camera.transform.SetPositionAndRotation(EmberdelveViewmodelPreview.Origin + new Vector3(0f, 1.66f, 0f), Quaternion.identity);
                            Dress(camera, set, armsPrefab, material, shot, guard, meshes, out GameObject _);
                            root.position = new Vector3(at, 0f, at);
                        }, .02f);
                        foreach (Mesh m in meshes) if (m != null) UnityEngine.Object.DestroyImmediate(m);
                        frames.Add(path);
                        continue;
                    }
                    CaptureHere(path, width, height, (root, camera) =>
                    {
                        root.position = new Vector3(at, 0f, at);
                        // EmberdelveViewmodelPreview.Capture's floor, lights and camera
                        GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
                        plane.transform.SetParent(root, false);
                        plane.transform.localScale = new Vector3(4f, 1f, 4f);
                        UnityEngine.Object.DestroyImmediate(plane.GetComponent<Collider>());
                        if (floorMaterial != null) plane.GetComponent<Renderer>().sharedMaterial = floorMaterial;
                        Light key = root.Find("Key").GetComponent<Light>();
                        key.color = new Color(1f, .74f, .5f);
                        key.intensity = 1.5f;
                        key.transform.rotation = Quaternion.Euler(35f, 200f, 0f);
                        Light fill = root.Find("Fill").GetComponent<Light>();
                        fill.color = new Color(.55f, .62f, .85f);
                        fill.intensity = .55f;
                        fill.transform.rotation = Quaternion.Euler(25f, 20f, 0f);
                        camera.fieldOfView = fov;
                        camera.backgroundColor = new Color(.06f, .06f, .07f);
                        camera.nearClipPlane = .02f;
                        camera.farClipPlane = 80f;
                        camera.transform.SetPositionAndRotation(root.position + new Vector3(0f, 1.66f, 0f), Quaternion.identity);
                        Dress(camera, set, armsPrefab, material, shot, guard, meshes, out GameObject _);
                    });
                    foreach (Mesh m in meshes) if (m != null) UnityEngine.Object.DestroyImmediate(m);
                    frames.Add(path);
                }
                Compose(Path.Combine(folder, "held_" + shot.name + ".png"), new List<List<string>> { frames }, 1);
            }
            Directory.Delete(tiles, true);
            Debug.Log("[LowPolyWeaponReview] held studio done: " + folder);
        }

        /// <summary>The held model named <paramref name="held"/> stops rendering; the low-poly mesh <paramref name="id"/> is drawn in its transform.</summary>
        static Mesh Swap(Transform root, string held, string id, Material material)
        {
            Transform t = Find(root, held);
            if (t == null) throw new InvalidOperationException(held + " not under " + root.name);
            Hide(t, t, id);
            return Attach(t, id, material);
        }

        /// <summary>Hides the renderers under <paramref name="model"/> (not particles) and logs the model's extent in <paramref name="space"/>.</summary>
        static void Hide(Transform model, Transform space, string id)
        {
            var min = Vector3.one * float.MaxValue;
            var max = Vector3.one * float.MinValue;
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || IsFire(r.transform, model)) continue;   // the torch keeps its flame
                r.enabled = false;                                     // the guard arrow too: a review frame shows the model
                if (r.name == "Guard_Direction_Marker") continue;
                MeshFilter f = r.GetComponent<MeshFilter>();
                Mesh m = f != null ? f.sharedMesh : r is SkinnedMeshRenderer s ? s.sharedMesh : null;
                if (m == null) continue;
                Bounds b = m.bounds;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 corner = new Vector3((k & 1) != 0 ? b.max.x : b.min.x, (k & 2) != 0 ? b.max.y : b.min.y, (k & 4) != 0 ? b.max.z : b.min.z);
                    Vector3 p = space.InverseTransformPoint(r.transform.TransformPoint(corner));
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
            }
            Debug.Log("[LowPolyWeaponReview] held " + id + ": the game model spans " + min.ToString("F3") + " .. " + max.ToString("F3"));
        }

        static bool IsFire(Transform t, Transform model)
        {
            for (; t != null && t != model; t = t.parent)
            {
                string n = t.name.ToLowerInvariant();
                if (n.Contains("flame") || n.StartsWith("embers") || n.Contains("smoke")) return true;   // not "emberbulwark"
            }
            return false;
        }

        static Mesh Attach(Transform parent, string id, Material material)
        {
            string path = Path.Combine(Source, id + ".json");
            Mesh mesh = Build(id, JsonUtility.FromJson<PartsFile>(File.ReadAllText(path)).parts, null);
            Debug.Log("[LowPolyWeaponReview] held " + id + ": the low-poly model spans " + mesh.bounds.min.ToString("F3") + " .. " + mesh.bounds.max.ToString("F3"));
            var go = new GameObject("LowPoly_" + id);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return mesh;
        }

        static Transform Find(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        static List<View> Views(string id, Bounds b)
        {
            var views = new List<View>();
            Vector3 c = b.center;
            if (id == "crossbow")
            {
                float s = Mathf.Max(b.size.x, b.size.z) * 1.1f;
                views.Add(new View { name = "top", azimuth = 90f, elevation = 80f, width = 900, height = 738, viewSize = s, target = c });
                views.Add(new View { name = "side", azimuth = 90f, elevation = 3f, width = 900, height = 378, viewSize = s, target = c });
                views.Add(new View { name = "q", azimuth = 130f, elevation = 28f, width = 900, height = 738, viewSize = s, target = c });
                return views;
            }
            if (id == "kite_shield")
            {
                float s = b.size.y * 1.08f;
                views.Add(new View { name = "front", azimuth = 180f, elevation = 4f, width = 560, height = 900, viewSize = s, target = c });
                views.Add(new View { name = "edge", azimuth = 90f, elevation = 4f, width = 300, height = 900, viewSize = s, target = c });
                views.Add(new View { name = "back", azimuth = 0f, elevation = 4f, width = 560, height = 900, viewSize = s, target = c });
                views.Add(new View { name = "q", azimuth = 150f, elevation = 16f, width = 560, height = 900, viewSize = s, target = c });
                return views;
            }
            float size = b.size.y * 1.06f;
            views.Add(new View { name = "front", azimuth = 0f, elevation = 3f, width = 380, height = 1000, viewSize = size, target = c });
            views.Add(new View { name = "edge", azimuth = 90f, elevation = 3f, width = 240, height = 1000, viewSize = size, target = c });
            views.Add(new View { name = "q", azimuth = 35f, elevation = 14f, width = 380, height = 1000, viewSize = size, target = c });
            if (Close.TryGetValue(id, out Vector2 close))
                views.Add(new View { name = "close", azimuth = 30f, elevation = 16f, width = 750, height = 1000, viewSize = close.y, target = new Vector3(0f, close.x, 0f) });
            return views;
        }

        /// <summary>One orthographic frame at <see cref="Supersample"/> times the size; the lights turn with the camera.</summary>
        static string Shot(string path, Mesh mesh, Material material, View view, bool torch)
        {
            int w = view.width * Supersample, h = view.height * Supersample;
            string[] counts = { "_CryptLampCount", "_CryptPoolCount", "_CryptShaftCount", "_CryptFogCount" };
            float oldTorch = Shader.GetGlobalFloat("_CryptTorch");
            var oldCounts = new float[counts.Length];
            for (int i = 0; i < counts.Length; i++) oldCounts[i] = Shader.GetGlobalFloat(counts[i]);
            try
            {
                Action<Transform, Camera> populate = (root, camera) =>
                {
                    root.position = Vector3.zero;     // facets come from screen derivatives of the world position: stay near the origin
                    var go = new GameObject("Weapon");
                    go.transform.SetParent(root, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;

                    float a = view.azimuth * Mathf.Deg2Rad, e = view.elevation * Mathf.Deg2Rad;
                    var offset = new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), -Mathf.Cos(a) * Mathf.Cos(e));
                    Quaternion look = Quaternion.LookRotation(-offset, Vector3.up);
                    camera.transform.SetPositionAndRotation(view.target + offset * CameraDistance, look);
                    camera.orthographic = true;
                    camera.orthographicSize = view.width <= view.height ? view.viewSize * .5f : view.viewSize * .5f * view.height / view.width;
                    camera.nearClipPlane = .01f;
                    camera.farClipPlane = 6f;
                    camera.backgroundColor = torch ? TorchBackground : StudioBackground;

                    // studio: warm key from the viewer's upper left, cool fill from the right, a rim from behind
                    Light key = root.Find("Key").GetComponent<Light>();
                    Light fill = root.Find("Fill").GetComponent<Light>();
                    var rimObject = new GameObject("Rim");
                    rimObject.transform.SetParent(root, false);
                    Light rim = rimObject.AddComponent<Light>();
                    rim.type = LightType.Directional;
                    Aim(key, look, new Vector3(.45f, -.62f, .64f), new Color(1f, .93f, .84f), 1.55f);
                    Aim(fill, look, new Vector3(-.70f, -.20f, .68f), new Color(.66f, .74f, .92f), .55f);
                    Aim(rim, look, new Vector3(-.25f, -.45f, -.86f), new Color(1f, .97f, .92f), .85f);
                    foreach (Light l in new[] { key, fill, rim }) { l.enabled = !torch; l.shadows = LightShadows.None; }
                    var sh = new SphericalHarmonicsL2();
                    sh.AddAmbientLight(new Color(.20f, .21f, .23f));
                    RenderSettings.ambientMode = AmbientMode.Flat;
                    RenderSettings.ambientLight = new Color(.20f, .21f, .23f);
                    RenderSettings.ambientProbe = sh;

                    // torch: the shader's crypt path (CryptDemoLamps' globals) with only the player's torch
                    Shader.SetGlobalFloat("_CryptTorch", torch ? 1f : 0f);
                    foreach (string count in counts) Shader.SetGlobalFloat(count, 0f);
                };
                // a batch Editor sits in an empty untitled scene (RenderBatch), which cannot take an additive preview scene
                if (string.IsNullOrEmpty(SceneManager.GetActiveScene().path)) CaptureHere(path, w, h, populate);
                else EmberdelveViewmodelPreview.Capture(path, w, h, 30f, false, populate, .01f);
            }
            finally
            {
                Shader.SetGlobalFloat("_CryptTorch", oldTorch);
                for (int i = 0; i < counts.Length; i++) Shader.SetGlobalFloat(counts[i], oldCounts[i]);
            }
            return path;
        }

        /// <summary><see cref="EmberdelveViewmodelPreview.Capture"/> in the active (empty) scene: the same rig, removed afterwards.</summary>
        static void CaptureHere(string path, int width, int height, Action<Transform, Camera> populate)
        {
            var root = new GameObject("LowPolyWeaponReview");
            var switched = new List<ScriptableRendererFeature>();
            try
            {
                foreach (string name in new[] { "Key", "Fill" })
                {
                    var light = new GameObject(name);
                    light.transform.SetParent(root.transform, false);
                    light.AddComponent<Light>().type = LightType.Directional;
                }
                var camObject = new GameObject("PreviewCamera");
                camObject.transform.SetParent(root.transform, false);
                Camera camera = camObject.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                populate(root.transform, camera);
                EmberdelveViewmodelPreview.SwitchOffRetro(switched);
                var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, texture.EncodeToPNG());
                RenderTexture.active = null;
                camera.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(texture);
            }
            finally
            {
                for (int i = 0; i < switched.Count; i++) if (switched[i] != null) switched[i].SetActive(true);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static void Aim(Light light, Quaternion camera, Vector3 travel, Color color, float intensity)
        {
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.LookRotation(camera * travel.normalized, camera * Vector3.up);
            light.color = color;
            light.intensity = intensity;
        }

        /// <summary>The weapon's parts as one mesh: corner vertices, face normals, sRGB colour + kind/10, UV1 = grain coordinate.</summary>
        static Mesh Build(string name, Part[] parts, Func<Part, int, bool> keepTriangle)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var colors = new List<Color>();
            var grain = new List<Vector3>();
            var tris = new List<int>();
            foreach (Part p in parts)
            {
                var remap = new Dictionary<int, int>();
                for (int k = 0; k + 2 < p.t.Length; k += 3)
                {
                    if (keepTriangle != null && !keepTriangle(p, k)) continue;
                    for (int j = 0; j < 3; j++)
                    {
                        int i = p.t[k + j];
                        if (!remap.TryGetValue(i, out int to))
                        {
                            to = verts.Count;
                            remap[i] = to;
                            verts.Add(new Vector3(p.v[i * 3], p.v[i * 3 + 1], p.v[i * 3 + 2]));
                            normals.Add(new Vector3(p.n[i * 3], p.n[i * 3 + 1], p.n[i * 3 + 2]));
                            colors.Add(new Color(p.c[i * 3], p.c[i * 3 + 1], p.c[i * 3 + 2], p.a[i]));
                            float[] g = p.g != null && p.g.Length == p.v.Length ? p.g : p.v;
                            grain.Add(new Vector3(g[i * 3], g[i * 3 + 1], g[i * 3 + 2]));
                        }
                        tris.Add(to);
                    }
                }
            }
            var mesh = new Mesh { name = name, indexFormat = verts.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(1, grain);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>The Warrior's right gauntlet plates at their rest pose, centred 0.30 m up; the grain stays on the rest position.</summary>
        static Mesh Gauntlet()
        {
            var file = JsonUtility.FromJson<PartsFile>(File.ReadAllText(WarriorParts));
            Part plates = Array.Find(file.parts, p => p.name == "GauntletPlates");
            if (plates == null) throw new InvalidOperationException("GauntletPlates not in " + WarriorParts);
            Mesh mesh = Build("Gauntlet", new[] { plates }, (p, k) => p.v[p.t[k] * 3] >= .2f);
            var verts = new List<Vector3>();
            mesh.GetVertices(verts);
            Vector3 shift = new Vector3(0f, .30f, 0f) - mesh.bounds.center;
            for (int i = 0; i < verts.Count; i++) verts[i] += shift;
            mesh.SetVertices(verts);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Rows of frames, each frame shrunk by <paramref name="shrink"/> (default <see cref="Supersample"/>), tops aligned, padded with the row's background.</summary>
        static void Compose(string path, List<List<string>> rows, int shrink = Supersample)
        {
            var loaded = new List<List<Texture2D>>();
            int width = 0, height = 0;
            foreach (List<string> row in rows)
            {
                var line = new List<Texture2D>();
                int w = 0, h = 0;
                foreach (string f in row)
                {
                    Texture2D t = Shrink(f, shrink);
                    line.Add(t);
                    w += t.width;
                    h = Mathf.Max(h, t.height);
                }
                loaded.Add(line);
                width = Mathf.Max(width, w);
                height += h;
            }
            var px = new Color32[width * height];
            int top = height;
            foreach (List<Texture2D> line in loaded)
            {
                int h = 0;
                foreach (Texture2D t in line) h = Mathf.Max(h, t.height);
                int bottom = top - h;
                Color32 pad = line.Count > 0 ? line[0].GetPixel(0, 0) : new Color32(0, 0, 0, 255);
                for (int y = bottom; y < top; y++) for (int x = 0; x < width; x++) px[y * width + x] = pad;
                int left = 0;
                foreach (Texture2D t in line)
                {
                    Color32[] src = t.GetPixels32();
                    int y0 = top - t.height;
                    for (int y = 0; y < t.height; y++) Array.Copy(src, y * t.width, px, (y0 + y) * width + left, t.width);
                    left += t.width;
                    UnityEngine.Object.DestroyImmediate(t);
                }
                top = bottom;
            }
            var sheet = new Texture2D(width, height, TextureFormat.RGBA32, false);
            sheet.SetPixels32(px);
            sheet.Apply();
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
        }

        static Texture2D Shrink(string file, int factor)
        {
            var big = new Texture2D(2, 2, TextureFormat.RGB24, false);
            big.LoadImage(File.ReadAllBytes(file));
            if (factor <= 1) return big;
            big.filterMode = FilterMode.Bilinear;
            int w = big.width / factor, h = big.height / factor;
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0);
            Graphics.Blit(big, rt);
            RenderTexture.active = rt;
            var small = new Texture2D(w, h, TextureFormat.RGB24, false);
            small.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            small.Apply();
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.DestroyImmediate(big);
            return small;
        }

        static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
#endif
