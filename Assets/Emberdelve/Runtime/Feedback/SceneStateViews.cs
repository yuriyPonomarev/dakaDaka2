using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberdelve.Interaction
{
    internal static class SceneStateViews
    {
        private static readonly Dictionary<ILootFocus, LootOutlinePass> Outlines = new();

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            foreach (var pass in Outlines.Values) pass?.Dispose();
            Outlines.Clear();
            SceneState.LightBound -= LampOutput.Bind;
            SceneState.LightBound += LampOutput.Bind;
            SceneState.LightChanged -= LampOutput.Change;
            SceneState.LightChanged += LampOutput.Change;
            SceneState.LidOpened -= ChestLidDriver.Open;
            SceneState.LidOpened += ChestLidDriver.Open;
            SceneState.PropBroken -= Break;
            SceneState.PropBroken += Break;
            SceneState.PortalCreated -= DescentPortalVisual.Attach;
            SceneState.PortalCreated += DescentPortalVisual.Attach;
            SceneState.FocusChanged -= Focus;
            SceneState.FocusChanged += Focus;
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
        }

        private static void Focus(ILootFocus source, bool active)
        {
            if (active) Outlines.TryAdd(source, null);
            else if (Outlines.Remove(source, out var pass)) pass?.Dispose();
        }

        private static void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            foreach (var entry in Outlines)
            {
                var root = entry.Key.TargetFor(camera.transform);
                if (!root) continue;
                var pass = entry.Value;
                if (pass == null) Outlines[entry.Key] = pass = new LootOutlinePass();
                pass.Enqueue(camera, root);
                return;
            }
        }

        private static void Break(BrokenProp change)
        {
            if (change.Intact != null) change.Intact.SetActive(false);
            if (change.Batch is CryptPropBatch batch && batch != null)
                batch.Break(change.First, change.Count, change.Sides, change.Rows, change.Direction, change.Scatter);
            if (change.Broken == null) return;
            change.Broken.SetActive(true);
            if (change.Scatter) PropDebris.ThrowBoards(change.Broken, change.Direction);
        }
    }
}
