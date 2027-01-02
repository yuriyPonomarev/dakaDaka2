using System;
using DakaDaka.CryptDemo;
using UnityEngine;

namespace Emberdelve.View
{
    /// <summary>The J panel of the raid floors. It owns the panel, the cursor while it is open and the amount of the floor mist.
    /// Floor 1 has more effects. They read their values from the same panel after every change.</summary>
    public sealed class FloorEffectsMenu : MonoBehaviour
    {
        private FloorMist mist;
        private CursorLockMode previousLock;
        private bool previousCursor, open, closeRequested;

        public ISceneEffectsPanel Panel { get; private set; }
        /// <summary>The player has changed a value.</summary>
        public event Action Changed;

        public void Bind(Camera camera, FloorMist floorMist, EffectsPanelKind kind)
        {
            mist = floorMist;
            Panel = SceneEffectsPanels.Create(transform, Apply, () => closeRequested = true, kind);
            var canvas = Panel.Canvas;
            if (Application.isBatchMode || camera.targetTexture)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = camera.nearClipPlane + .06f;
            }
            canvas.enabled = false;
            Apply();
        }

        private void Apply()
        {
            mist.Amount = Panel.Value(Effect.FloorMist) / 100f;
            Changed?.Invoke();
        }

        /// <summary>Opens and closes the panel. True while it is open.</summary>
        public bool Menu(bool available, bool toggle, bool dismiss)
        {
            if (Panel == null || !Panel.Canvas) return false;
            Panel.SetAvailable(available);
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
                Panel.Show(true);
            }
            return open;
        }

        private void Close()
        {
            if (!open) return;
            open = false;
            Cursor.lockState = previousLock;
            Cursor.visible = previousCursor;
            if (Panel.Canvas) Panel.Show(false);
        }

        private void OnDisable()
        {
            Close();
            Panel?.Save();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) Panel?.Save();
        }
    }
}
