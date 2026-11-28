using UnityEditor;
using UnityEngine;

namespace DakaDaka.TestKit.EditorTools
{
    /// <summary>
    /// Editor menu for the test kit: the per-machine switch, and every mode and view as a menu item, so the kit
    /// can be driven with the mouse when a key does not reach the game.
    /// </summary>
    public static class TestKitMenu
    {
        private const string Root = "DakaDaka/Test Kit/";
        private const string EnabledPath = Root + "Enabled in Play";

        [MenuItem(EnabledPath, false, 0)]
        private static void Toggle()
        {
            bool on = PlayerPrefs.GetInt(TestKit.EnabledKey, 1) != 0;
            PlayerPrefs.SetInt(TestKit.EnabledKey, on ? 0 : 1);
            PlayerPrefs.Save();
            Debug.Log("[TestKit] " + (on ? "disabled" : "enabled") + " for the next Play session on this machine.");
        }

        [MenuItem(EnabledPath, true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(EnabledPath, PlayerPrefs.GetInt(TestKit.EnabledKey, 1) != 0);
            return true;
        }

        private static bool Running() { return Application.isPlaying && TestKit.Instance != null; }

        [MenuItem(Root + "Panel (F1)", false, 20)] private static void Panel() { TestKit.Instance.TogglePanel(); }
        [MenuItem(Root + "Panel (F1)", true)] private static bool PanelValidate() { return Running(); }

        [MenuItem(Root + "Free Mode (F2)", false, 21)] private static void Free() { TestKit.Instance.ToggleFree(); }
        [MenuItem(Root + "Free Mode (F2)", true)] private static bool FreeValidate() { if (Running()) Menu.SetChecked(Root + "Free Mode (F2)", TestKit.Instance.Free.Active); return Running(); }

        [MenuItem(Root + "Combat Mode (F3)", false, 22)] private static void Combat() { TestKit.Instance.ToggleCombat(); }
        [MenuItem(Root + "Combat Mode (F3)", true)] private static bool CombatValidate() { if (Running()) Menu.SetChecked(Root + "Combat Mode (F3)", TestKit.Instance.Combat.Active); return Running(); }

        [MenuItem(Root + "Debug Mode (F4)", false, 23)] private static void Debugging() { TestKit.Instance.ToggleDebug(); }
        [MenuItem(Root + "Debug Mode (F4)", true)] private static bool DebuggingValidate() { if (Running()) Menu.SetChecked(Root + "Debug Mode (F4)", TestKit.Instance.Debugging.Active); return Running(); }

        [MenuItem(Root + "God Mode (Alt+G)", false, 24)] private static void God() { TestKit.Instance.ToggleGod(); }
        [MenuItem(Root + "God Mode (Alt+G)", true)] private static bool GodValidate() { if (Running()) Menu.SetChecked(Root + "God Mode (Alt+G)", TestKit.Instance.Free.KeepHealth); return Running(); }

        [MenuItem(Root + "View/First Person (F5)", false, 40)] private static void First() { TestKit.Instance.Say(TestKit.Instance.SetView(TestKitView.FirstPerson)); }
        [MenuItem(Root + "View/First Person (F5)", true)] private static bool FirstValidate() { return Running(); }
        [MenuItem(Root + "View/Third Person (F6)", false, 41)] private static void Third() { TestKit.Instance.Say(TestKit.Instance.SetView(TestKitView.ThirdPerson)); }
        [MenuItem(Root + "View/Third Person (F6)", true)] private static bool ThirdValidate() { return Running(); }
        [MenuItem(Root + "View/Free Camera (F7)", false, 42)] private static void FreeCamera() { TestKit.Instance.Say(TestKit.Instance.SetView(TestKitView.FreeCamera)); }
        [MenuItem(Root + "View/Free Camera (F7)", true)] private static bool FreeCameraValidate() { return Running(); }

        [MenuItem(Root + "Next Render Mode (F9)", false, 60)] private static void Render() { TestKit.Instance.NextRender(); }
        [MenuItem(Root + "Next Render Mode (F9)", true)] private static bool RenderValidate() { return Running(); }
        [MenuItem(Root + "Next Collider Group (F10)", false, 61)] private static void Colliders() { TestKit.Instance.NextColliders(); }
        [MenuItem(Root + "Next Collider Group (F10)", true)] private static bool CollidersValidate() { return Running(); }
    }
}
