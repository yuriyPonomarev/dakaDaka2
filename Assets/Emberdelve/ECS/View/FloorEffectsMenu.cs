using Emberdelve.View;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    /// <summary>The J panel of the floors without <see cref="CryptRaidEffects"/>. It holds the floor mist only.</summary>
    public sealed class FloorEffectsMenu : MonoBehaviour
    {
        private ISceneEffectsPanel panel;
        private FloorMist mist;
        private CursorLockMode previousLock;
        private bool previousCursor, open, closeRequested;

        public void Bind(Camera camera, FloorMist floorMist)
        {
            mist = floorMist;
            panel = CisternEffects.CreatePanel(transform, Apply, () => closeRequested = true, false, false, true);
            if (Application.isBatchMode || camera.targetTexture)
            {
                panel.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
                panel.Canvas.worldCamera = camera;
                panel.Canvas.planeDistance = camera.nearClipPlane + .06f;
            }
            panel.Canvas.enabled = false;
            Apply();
        }

        private void Apply() => mist.Amount = panel.Value(Effect.Fog) / 100f;

        public bool Menu(bool available, bool toggle, bool dismiss)
        {
            if (panel == null || !panel.Canvas) return false;
            panel.SetAvailable(available);
            if (closeRequested || !available || dismiss || toggle && open)
            {
                closeRequested = false;
                Close();
            }
            else if (toggle)
            {
                previousLock = Cursor.lockState;
                previousCursor = Cursor.visible;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                open = true;
                panel.Show(true);
            }
            return open;
        }

        private void Close()
        {
            if (!open) return;
            open = false;
            Cursor.lockState = previousLock;
            Cursor.visible = previousCursor;
            if (panel.Canvas) panel.Show(false);
        }

        private void OnDisable()
        {
            Close();
            panel?.Save();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) panel?.Save();
        }
    }
}
