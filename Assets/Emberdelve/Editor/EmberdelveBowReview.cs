#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Emberdelve.Data;
using Emberdelve.Player;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Edit-mode review frames of the first-person bow: the arms and the bow as the game poses them at rest, half draw, full
    /// draw and in the bow guard. Written to Logs/review/bow (frames and a contact sheet). No Play mode, nothing is saved to assets.
    /// </summary>
    public static class EmberdelveBowReview
    {
        public const string Folder = "Logs/review/bow";

        /// <summary>Batch entry for the test mirror (a batch Editor starts in an unsaved scene).</summary>
        public static void RenderBatch()
        {
            if (EditorBuildSettings.scenes.Length > 0)
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path, UnityEditor.SceneManagement.OpenSceneMode.Single);
            Render();
        }

        /// <summary>Batch entry for the handle close-ups and the first-person frames (opens the light lobby scene, not the map).</summary>
        public static void RenderRiserBatch()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Emberdelve/Scenes/Lobby.unity", UnityEditor.SceneManagement.OpenSceneMode.Single);
            RenderRiser();
            Render();
        }

        /// <summary>
        /// Close-ups of the bow's handle alone (BowRiserGeometry inside BowPresentation): from the archer, the arrow side, the
        /// target, the far side, three-quarters from above as the first-person camera sees it, the whole bow, and drawn with
        /// the arrow on the rest. Written to Logs/review/bow/riser-*.png and a sheet.
        /// </summary>
        [MenuItem("Emberdelve/Debug/Render Bow Handle Close-ups (Edit Mode)")]
        public static void RenderRiser()
        {
            if (EditorApplication.isPlaying) { Debug.LogError("[BowReview] leave Play mode first"); return; }
            WeaponData bowData = EmberdelveViewmodelPreview.FindWeapon("hollow_bow");
            if (bowData == null) { Debug.LogError("[BowReview] hollow_bow not found"); return; }
            var views = new List<(string name, Vector3 eye, Vector3 look, float fov, float draw)>
            {
                ("archer", new Vector3(0f, 0f, -.62f), new Vector3(0f, 0f, 0f), 22f, 0f),
                ("arrow-side", new Vector3(.62f, 0f, 0f), new Vector3(0f, 0f, .005f), 22f, 0f),
                ("target", new Vector3(0f, 0f, .62f), new Vector3(0f, 0f, 0f), 22f, 0f),
                ("far-side", new Vector3(-.62f, 0f, 0f), new Vector3(0f, 0f, .005f), 22f, 0f),
                ("three-quarter", new Vector3(.26f, .22f, -.48f), new Vector3(0f, 0f, 0f), 24f, 0f),
                ("window", new Vector3(.30f, .06f, -.14f), new Vector3(.01f, .02f, 0f), 16f, 0f),
                ("drawn", new Vector3(.22f, .12f, -.40f), new Vector3(.01f, .01f, 0f), 24f, 1f),
                ("whole-bow", new Vector3(2.3f, 0f, .02f), new Vector3(0f, 0f, .02f), 30f, 0f),
            };
            var files = new List<string>();
            foreach (var view in views)
            {
                string path = Folder + "/riser-" + view.name + ".png";
                var v = view;
                EmberdelveViewmodelPreview.Capture(path, 960, 960, v.fov, false, (root, camera) =>
                {
                    Vector3 at = root.position + new Vector3(0f, 1.3f, 0f);
                    BowPresentation bow = BowPresentation.Build(root, bowData);
                    bow.transform.SetPositionAndRotation(at, Quaternion.identity);
                    bow.SetDraw(v.draw);
                    camera.transform.SetPositionAndRotation(at + v.eye, Quaternion.LookRotation(v.look - v.eye, Vector3.up));
                    camera.backgroundColor = new Color(.16f, .16f, .17f);
                }, .02f);
                files.Add(path);
            }
            EmberdelveViewmodelPreview.Sheet(Folder + "/riser-sheet.png", files, 4, 480, 480);
            Mesh riser = BowRiserGeometry.Build();
            int triangles = 0;
            for (int i = 0; i < riser.subMeshCount; i++) triangles += (int)riser.GetIndexCount(i) / 3;
            Debug.Log("[BowReview] riser " + riser.vertexCount + " vertices, " + triangles + " triangles, bounds " + riser.bounds.min.ToString("F4") + " .. " + riser.bounds.max.ToString("F4"));
            Object.DestroyImmediate(riser);
        }

        [MenuItem("Emberdelve/Debug/Render Bow Review (Edit Mode)")]
        public static void Render()
        {
            if (EditorApplication.isPlaying) { Debug.LogError("[BowReview] leave Play mode first"); return; }
            WeaponData bowData = EmberdelveViewmodelPreview.FindWeapon("hollow_bow");
            if (bowData == null) { Debug.LogError("[BowReview] hollow_bow not found"); return; }

            var files = new List<string>();
            // Rest and guard; the draw from the quiver to full; a reload.
            var shots = new List<(string name, float draw, bool guard, float reload)> { ("rest", 0f, false, -1f), ("guard", 0f, true, -1f) };
            foreach (float d in new[] { 0.03f, 0.07f, 0.12f, 0.17f, 0.22f, 0.25f, 0.40f, 0.60f, 0.80f, 1f })
                shots.Add(("draw-" + Mathf.RoundToInt(d * 100f).ToString("000"), d, false, -1f));
            foreach (float r in new[] { 0.08f, 0.20f, 0.36f, 0.48f, 0.56f, 0.64f, 0.72f, 0.82f, 0.95f })
                shots.Add(("reload-" + Mathf.RoundToInt(r * 100f).ToString("000"), 0f, false, r));
            float fov = 68f;
            Emberdelve.Core.GameConfig config = AssetDatabase.LoadAssetAtPath<Emberdelve.Core.GameConfig>("Assets/Emberdelve/Data/EmberdelveGameConfig.asset");
            if (config != null) fov = config.fieldOfView;
            foreach ((string name, float draw, bool guard, float reload) shot in shots)
            {
                string path = Folder + "/" + shot.name + ".png";
                float draw = shot.draw, reload = shot.reload;
                bool guard = shot.guard;
                EmberdelveViewmodelPreview.Capture(path, 960, 540, fov, true, (root, camera) =>
                {
                    camera.transform.SetPositionAndRotation(EmberdelveViewmodelPreview.Origin + new Vector3(0f, 1.66f, 0f), Quaternion.identity);
                    WeaponViewModelSet set = WeaponViewModelSet.Load();
                    GameObject arms = (GameObject)PrefabUtility.InstantiatePrefab(set.ArmsFor("archer"));   // the bow is the archer's: its class arms
                    arms.transform.SetParent(camera.transform, false);
                    FirstPersonArmsDriver driver = arms.GetComponent<FirstPersonArmsDriver>();
                    driver.Bind(null, camera, set);
                    driver.SetWeapons(bowData, null);
                    WeaponVisualRig rig = WeaponVisualBuilder.Build(bowData, camera.transform, camera.transform);
                    driver.SetVisual(rig);
                    AnimationClip idle = AssetDatabase.LoadAssetAtPath<AnimationClip>(EmberdelveFirstPersonArms.ClipPath(FirstPersonArmsDriver.IdleState));
                    EmberdelveFirstPersonArms.PoseInstance(arms, idle, 0.3f);
                    rig.SetGuardHeld(guard);
                    rig.SetDrawProgress(draw);
                    BowPresentation bow = rig.GetComponentInChildren<BowPresentation>();
                    if (guard) driver.PoseBowGuard(camera.transform, bow);
                    else driver.PoseBow(camera.transform, bow, draw, reload);
                }, 0.05f);
                files.Add(path);
            }

            EmberdelveViewmodelPreview.Sheet(Folder + "/sheet.png", files, 4, 960, 540);
            Debug.Log("[BowReview] rendered " + files.Count + " frames to " + Folder);
        }
    }
}
#endif
