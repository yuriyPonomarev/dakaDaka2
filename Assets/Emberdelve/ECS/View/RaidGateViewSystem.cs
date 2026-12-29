using Emberdelve.Components;
using Emberdelve.Interaction;
using Emberdelve.Rules;
using Unity.Entities;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.View
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class RaidGateViewSystem : SystemBase
    {
        public delegate bool ApplyBoundary(Vector2 center, float radius, float viewerHeight);
        public static System.Func<GameObject, ApplyBoundary> AttachBoundary;

        private GameObject root;
        private Material surface;
        private ApplyBoundary applyBoundary;
        private readonly GameObject[] gates = new GameObject[3];
        private int floor;

        protected override void OnCreate()
        {
            RequireForUpdate<GateSites>();
            RequireForUpdate<NavGrid>();
            RequireForUpdate<FloorMap>();
        }

        protected override void OnStopRunning()
        {
            if (root) root.SetActive(false);
        }

        protected override void OnDestroy()
        {
            if (root) Object.Destroy(root);
            if (surface) Object.Destroy(surface);
        }

        protected override void OnUpdate()
        {
            var camera = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool?.Camera;
            if (!camera || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                if (root) root.SetActive(false);
                return;
            }
            var grid = SystemAPI.GetSingleton<NavGrid>();
            var sites = SystemAPI.GetSingleton<GateSites>();
            var map = SystemAPI.GetSingleton<FloorMap>();
            RaidSnapshot data = default;
            float viewerHeight = 0;
            bool alive = false;
            foreach (var (owner, pose, health) in SystemAPI.Query<RefRO<RaidSnapshot>, RefRO<LocalTransform>, RefRO<Health>>()
                         .WithAll<GhostOwnerIsLocal>())
            {
                data = owner.ValueRO;
                viewerHeight = pose.ValueRO.Position.y;
                alive = health.ValueRO.Value > 0;
            }
            if (data.Phase != RaidPhase.Running || data.Floor != map.Plan.Value.Message.Floor)
            {
                if (root) root.SetActive(false);
                return;
            }
            if (!root)
            {
                root = new GameObject("Raid portals");
                surface = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                var boundary = new GameObject("Owner_ZoneBoundary");
                boundary.transform.SetParent(root.transform, false);
                applyBoundary = AttachBoundary?.Invoke(boundary);
            }
            root.SetActive(true);
            // Match ZoneSystem's XZ center. The curtain follows the owner on stairs even at a constant radius.
            float center = grid.Origin+grid.Width*grid.Pitch*.5f;
            applyBoundary?.Invoke(new Vector2(center, center), alive ? data.Radius : 0f, viewerHeight);
            bool exit = data.Floor == RaidProgressRules.FinalFloor;
            bool approach = data.Held > 0;
            for (int i = 0; i < gates.Length; ++i)
            {
                if (i >= data.Gates)
                {
                    if (gates[i]) gates[i].SetActive(false);
                    continue;
                }
                if (!gates[i])
                {
                    gates[i] = DescentPortalVisual.Create(root.transform,"Portal "+(i+1),surface,2);
                    gates[i].GetComponent<Collider>().enabled = false;
                }
                if (floor != data.Floor || !gates[i].activeSelf || gates[i].transform.localPosition == Vector3.zero)
                {
                    gates[i].SetActive(true);
                    gates[i].transform.position = (Vector3)grid.Center(sites.Cell(i))+Vector3.up*1.1f;
                    if (exit) gates[i].GetComponent<DescentPortalVisual>().ShowExit();
                }
                approach |= (gates[i].transform.position-camera.transform.position).sqrMagnitude <= 100f;
            }
            if (!exit && approach) World.GetExistingSystemManaged<RoomViewSystem>()?.ApproachGate(data.Floor);
            floor = data.Floor;
        }
    }
}
