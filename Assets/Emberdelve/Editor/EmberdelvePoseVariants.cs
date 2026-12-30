#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Player;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Stills of candidate one-handed sword poses, posed through the first-person driver at the game's field of view: the ready
    /// pose (the earlier one, the reference's stance, the one between) and the one-handed blade guard (the earlier high "ox" ward,
    /// the reference's flat blade across the view, the one between), the guard with the combat eye dropped as the game shows it.
    /// The owner picked the "between" pair on 6 Dec 2026 (now the game's constants, drawn here as "_c"; the guard's tip later
    /// dropped from 16 to 30 degrees so the blade covers the chest against arrows). Nothing here changes the
    /// game's poses. Reference numbers: Tasks/DARKER_PLAYER_ANIMATION_REFERENCE_20261205.md, sections 3, 5.
    /// Batch: -executeMethod Emberdelve.EditorTools.EmberdelvePoseVariants.RenderBatch (test mirror only).
    /// </summary>
    public static class EmberdelvePoseVariants
    {
        public const string Folder = "Logs/review/pose-variants";
        private const int Width = 960, Height = 540;

        private struct Variant
        {
            public string Name; public Vector3 Hand; public Quaternion Rotation; public bool Guard;
            public Variant(string name, Vector3 hand, Quaternion rotation, bool guard) { Name = name; Hand = hand; Rotation = rotation; Guard = guard; }
        }

        private static Variant[] Variants() => new[]
        {
            new Variant("ready_a_earlier", new Vector3(0.25f, -0.36f, 0.52f), Quaternion.Euler(-28f, -8f, 0f), false),
            new Variant("ready_b_reference", new Vector3(0.22f, -0.28f, 0.40f), Quaternion.Euler(-78f, -20f, 0f), false),
            new Variant("ready_c_chosen", FirstPersonArmsDriver.SwordReadyHand, FirstPersonArmsDriver.SwordReadyRotation, false),
            new Variant("guard_a_earlier", new Vector3(0.24f, -0.02f, 0.42f), Quaternion.Euler(30f, -14f, 0f), true),
            new Variant("guard_b_reference", new Vector3(0.30f, 0.03f, 0.31f), Quaternion.Euler(3f, -60f, 0f), true),
            new Variant("guard_c_chosen", GuardBladePose.GuardHandPosition, GuardBladePose.GuardBladeRotation, true),
            // Guard C as first picked, tip at 16 degrees: the blade ran at face height and left the chest 0.40 m from a frontal
            // arrow, so the owner had the tip dropped to the earlier 30 (the game's constant now, "guard_c_chosen").
            new Variant("guard_c_first_pick_tip16", GuardBladePose.GuardHandPosition, Quaternion.Euler(16f, -38f, 0f), true),
        };

        public static void RenderBatch()
        {
            if (EditorBuildSettings.scenes.Length > 0)
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path, UnityEditor.SceneManagement.OpenSceneMode.Single);
            Render();
        }

        [MenuItem("Emberdelve/Debug/Render Sword Pose Variants (Edit Mode)")]
        public static void Render()
        {
            if (EditorApplication.isPlaying) { Debug.LogError("[PoseVariants] leave Play mode first"); return; }
            WeaponData sword = EmberdelveViewmodelPreview.FindWeapon("arming_sword");
            if (sword == null) { Debug.LogError("[PoseVariants] no arming_sword"); return; }
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            Directory.CreateDirectory(Folder);
            GameConfig config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Emberdelve/Data/EmberdelveGameConfig.asset");
            float fov = config != null ? config.fieldOfView : 68f;
            foreach (Variant v in Variants())
            {
                Vector3 eye = v.Guard ? CombatEyeMotion.Guard(1f, false, false) : Vector3.zero;
                Variant shown = v;
                EmberdelveViewmodelPreview.Capture(Folder + "/" + v.Name + ".png", Width, Height, fov, true, (root, camera) =>
                {
                    camera.transform.SetPositionAndRotation(EmberdelveViewmodelPreview.Origin + new Vector3(0f, 1.66f, 0f) + eye, Quaternion.identity);
                    GameObject back = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    back.transform.SetParent(root, false);
                    back.transform.localPosition = new Vector3(0f, 1.5f, 3.5f);
                    back.transform.localScale = new Vector3(8f, 3f, 0.3f);
                    Collider collider = back.GetComponent<Collider>();
                    if (collider != null) Object.DestroyImmediate(collider);
                    Material wall = AssetDatabase.LoadAssetAtPath<Material>("Assets/Emberdelve/Art/Materials/Stone_Wall.mat");
                    if (wall != null) back.GetComponent<Renderer>().sharedMaterial = wall;

                    WeaponViewModelSet set = WeaponViewModelSet.Load();
                    GameObject arms = (GameObject)PrefabUtility.InstantiatePrefab(set.armsPrefab);
                    arms.transform.SetParent(camera.transform, false);
                    FirstPersonArmsDriver driver = arms.GetComponent<FirstPersonArmsDriver>();
                    driver.Bind(null, camera, set);
                    driver.SetWeapons(sword, null);
                    EmberdelveFirstPersonArms.PoseInstance(arms, AssetDatabase.LoadAssetAtPath<AnimationClip>(EmberdelveFirstPersonArms.ClipPath(FirstPersonArmsDriver.IdleState)), 0.3f);
                    driver.SetBlock(false);
                    // Every candidate goes through the same shown-pose path (a still of the hand and blade), so they differ only in the pose.
                    var view = new FirstPersonArmsDriver.SwingView { Valid = true, Hand = shown.Hand, Rotation = shown.Rotation, Weight = 0f };
                    driver.Pose(camera.transform, camera, FirstPersonArmsDriver.PatternRest, WeaponVisualRig.ReadyRotation, 0f, Vector3.zero, Vector3.zero,
                        swingBlend: 1f, strikeBlend: 0f, shieldLower: 0f, swingTrail: 0f, swingView: view);
                }, 0.05f);
            }
            Debug.Log("[PoseVariants] " + Variants().Length + " stills in " + Folder);
        }
    }
}
#endif
