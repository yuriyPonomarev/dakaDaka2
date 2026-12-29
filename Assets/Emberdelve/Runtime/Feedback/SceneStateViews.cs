using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Emberdelve.Items;
using Emberdelve.Player;
using Emberdelve.Components;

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
            SceneState.Contacts = new SceneContacts();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            SceneState.AttachPreviewZone = target => target.AddComponent<Flow.RoyaleZoneBoundary>().Apply;
#endif
            ItemPresentation.Portrait = (GameObject prefab, IArmorSource source, out RenderTexture texture) =>
                new CharacterPortrait(prefab, source, out texture);
            ItemPresentation.Icon = id => FindItem(id)?.icon;
            ItemPresentation.Pickup = id => FindItem(id)?.worldPrefab;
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

        private static ItemVisualCatalog.Entry FindItem(string id)
        {
            var catalog = ItemVisualCatalog.Load();
            return catalog && catalog.TryGet(id, out var item) ? item : null;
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

    internal sealed class SceneContacts : ISceneContacts
    {
        public void DisableShapes(Component owner)
        {
            foreach (var shape in owner.GetComponentsInChildren<Collider>(true))
                shape.enabled = false;
        }

        public void AddSwitchTrigger(GameObject proxy, float radius)
        {
            var trigger = proxy.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = radius;
        }

        public bool IsEnabled(Component shape) => shape is Collider c && c && c.enabled;

        public void SetEnabled(Component shape, bool enabled)
        {
            if (shape is Collider c && c && c.enabled != enabled) c.enabled = enabled;
        }

        public bool IsTrigger(Component shape, bool expected) =>
            shape is Collider c && c && c.isTrigger == expected;

        public bool TryBox(Component volume, out Vector3 center, out Vector3 size)
        {
            if (volume is BoxCollider box && box)
            {
                center = box.center;
                size = box.size;
                return true;
            }
            center = size = default;
            return false;
        }

        public bool LevelBlocks(Vector3 origin, Vector3 direction, float distance, int mask) =>
            Physics.Raycast(origin, direction, out _, distance, mask, QueryTriggerInteraction.Ignore);

        public bool TryGroundStep(Vector3 from, Vector3 direction, float distance, float probeRadius,
            float probeLength, int mask, out Vector3 next)
        {
            next = from;
            if (Physics.SphereCast(from + Vector3.up * .1f, probeRadius, direction, out _, probeLength,
                mask, QueryTriggerInteraction.Ignore)) return false;
            next += direction * distance;
            if (!Physics.Raycast(next + Vector3.up * .4f, Vector3.down, out RaycastHit hit, .8f,
                mask, QueryTriggerInteraction.Ignore) || !(Mathf.Abs(hit.point.y - from.y) <= .3f)) return false;
            next.y = hit.point.y;
            return true;
        }

        public Vector3 ClosestPoint(Component target, Vector3 from)
        {
            Collider[] colliders = target.GetComponentsInChildren<Collider>(false);
            bool found = false;
            Vector3 best = target.transform.position;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider c = colliders[i];
                if (c == null || !c.enabled) continue;
                Vector3 p = c.ClosestPoint(from);
                float sqr = (p - from).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = p;
                    found = true;
                }
            }

            return found ? best : target.transform.position;
        }
    }
}
