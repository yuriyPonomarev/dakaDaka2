using System.Collections.Generic;
using Emberdelve.Components;
using Emberdelve.Interaction;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberdelve.View
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class ChestViewSystem : SystemBase
    {
        public static System.Func<string,GameObject> PickupPrefab;
        private sealed class Model
        {
            public GameObject Root;
            public Transform Hinge;
            public bool Open;
            public int Seen;
        }

        private readonly Dictionary<uint,Model> models = new();
        private readonly List<uint> expired = new();
        private int frame;
        private LootOutlinePass outline;
        private Camera ownerCamera;
        private GameObject focused;

        protected override void OnStartRunning() => RenderPipelineManager.beginCameraRendering += BeforeCamera;

        protected override void OnStopRunning()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            focused = null;
            ownerCamera = null;
            outline?.Dispose();
            outline = null;
        }

        private void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera != ownerCamera || !focused) return;
            outline ??= new LootOutlinePass();
            outline.Enqueue(camera, focused.transform);
        }

        private static Transform Hinge(Transform body)
        {
            var lid = body.Find("Lid");
            if (!lid) return null;
            var parts = lid.GetComponentsInChildren<Renderer>(true);
            if (parts.Length == 0) return null;
            // TreasureChest is authored with both origins at its foot and its front facing +Z.
            var bounds = parts[0].bounds;
            for (int i = 1; i < parts.Length; ++i) bounds.Encapsulate(parts[i].bounds);
            var pivot = new GameObject("LidHinge").transform;
            pivot.SetParent(body,false);
            pivot.position = new Vector3(bounds.center.x, bounds.min.y, bounds.min.z);
            lid.SetParent(pivot,true);
            return pivot;
        }

        private static Model Spawn(GameObject prefab,in NearbyLoot marker, bool ammunition)
        {
            var model = new Model { Open = marker.Open };
            if (!prefab) return model;
            var instance = model.Root = Object.Instantiate(prefab);
            foreach (var collider in instance.GetComponentsInChildren<Collider>()) collider.enabled = false;
            var t = instance.transform;
            bool chest = marker.Kind == ContainerKind.Chest;
            t.SetPositionAndRotation(Vector3.zero,chest ? Quaternion.identity : Quaternion.Euler(-90,0,0));
            var parts = instance.GetComponentsInChildren<Renderer>();
            if (parts.Length > 0)
            {
                var b = parts[0].bounds;
                for (int i=1;i<parts.Length;++i) b.Encapsulate(parts[i].bounds);
                // Fit the closed chest to the interaction box, keeping the lid pivot on its back edge.
                if (chest && b.size.sqrMagnitude > .0001f)
                {
                    t.localScale = Vector3.Scale(t.localScale,new Vector3(1.05f/Mathf.Max(.01f,b.size.x),
                        .85f/Mathf.Max(.01f,b.size.y),.72f/Mathf.Max(.01f,b.size.z)));
                    b = parts[0].bounds;
                    for (int i=1;i<parts.Length;++i) b.Encapsulate(parts[i].bounds);
                }
                // Keep the normal pickup clearance above the paving, plus the same
                // support offset as ProjectileRecovery for thin bolts and arrows.
                var pivot = new Vector3(b.center.x,b.min.y,b.center.z);
                float above = chest ? .43f : .226f - (ammunition ? .055f : 0f);
                t.position = (Vector3)marker.Position - Vector3.up*above - pivot;
            }
            else t.position = marker.Position;
            if (chest)
            {
                model.Hinge = Hinge(t);
                if (marker.Open) ChestLidDriver.Open(model.Hinge,true);
            }
            return model;
        }

        protected override void OnUpdate()
        {
            focused = null;
            var pool = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            if (pool == null || !pool.Chest || !SystemAPI.TryGetSingleton<ItemRecipes>(out var recipes)) return;
            ++frame;
            foreach (var markers in SystemAPI.Query<DynamicBuffer<NearbyLoot>>().WithAll<GhostOwnerIsLocal>())
            foreach (var marker in markers)
            {
                if (marker.Kind != ContainerKind.Chest && marker.Kind != ContainerKind.Ground) continue;
                if (!models.TryGetValue(marker.Number,out var model))
                {
                    var prefab = marker.Kind == ContainerKind.Chest ? pool.Chest :
                        PickupPrefab?.Invoke(recipes.Book.Value.Lookup(marker.GroundModel).Key.ToString());
                    bool ammunition = marker.Kind == ContainerKind.Ground && marker.GroundModel != 0 &&
                        (marker.GroundModel == recipes.Book.Value.Bolt || marker.GroundModel == recipes.Book.Value.Arrow);
                    models.Add(marker.Number,model = Spawn(prefab,marker,ammunition));
                }
                model.Seen = frame;
                if (marker.Open && !model.Open)
                {
                    ChestLidDriver.Open(model.Hinge,false);
                    model.Open = true;
                }
            }
            expired.Clear();
            foreach (var pair in models)
                if (pair.Value.Seen != frame)
                {
                    if (pair.Value.Root) Object.Destroy(pair.Value.Root);
                    expired.Add(pair.Key);
                }
            foreach (uint number in expired) models.Remove(number);

            ownerCamera = pool.Camera;
            foreach (var progress in SystemAPI.Query<RefRO<HoldProgress>>().WithAll<GhostOwnerIsLocal>().WithDisabled<InputLocked>())
            {
                var focus = progress.ValueRO;
                if (focus.FocusNumber == 0) continue;
                if (models.TryGetValue(focus.FocusNumber, out var model))
                    focused = model.Root;
                else if (SystemAPI.HasComponent<ViewId>(focus.FocusBody) && SystemAPI.HasComponent<ViewPrefabId>(focus.FocusBody))
                {
                    var body = pool.Instances[SystemAPI.GetComponent<ViewId>(focus.FocusBody).Value];
                    focused = body.Monster?.LootBody ?? body.Object;
                }
            }
        }

        protected override void OnDestroy()
        {
            foreach (var model in models.Values)
                if (model.Root) Object.Destroy(model.Root);
        }
    }
}
