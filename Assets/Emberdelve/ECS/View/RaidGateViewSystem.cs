using Emberdelve.Components;
using Emberdelve.Interaction;
using Emberdelve.Rules;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.View
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class RaidGateViewSystem : SystemBase
    {
        private GameObject root;
        private Material surface;
        private LineRenderer ring;
        private readonly GameObject[] gates = new GameObject[3];
        private int floor;
        private float radius;

        protected override void OnCreate()
        {
            RequireForUpdate<GateSites>();
            RequireForUpdate<NavGrid>();
        }

        protected override void OnDestroy()
        {
            if (root) Object.Destroy(root);
            if (surface) Object.Destroy(surface);
        }

        protected override void OnUpdate()
        {
            var camera = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool?.Camera;
            if (!camera || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var grid = SystemAPI.GetSingleton<NavGrid>();
            var sites = SystemAPI.GetSingleton<GateSites>();
            var map = SystemAPI.GetSingleton<FloorMap>();
            RaidSnapshot data = default;
            foreach (var owner in SystemAPI.Query<RefRO<RaidSnapshot>>().WithAll<GhostOwnerIsLocal>()) data = owner.ValueRO;
            if (data.Phase != RaidPhase.Running || data.Floor != map.Plan.Value.Message.Floor)
            {
                if (root) root.SetActive(false);
                return;
            }
            if (!root)
            {
                root = new GameObject("Raid portals");
                surface = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                ring = root.AddComponent<LineRenderer>();
                ring.sharedMaterial = surface;
                ring.loop = true;
                ring.positionCount = 128;
                ring.widthMultiplier = .12f;
                var tint = new MaterialPropertyBlock();
                tint.SetColor("_BaseColor",new Color(.6f,.2f,1.8f));
                ring.SetPropertyBlock(tint);
            }
            root.SetActive(true);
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
            if (floor == data.Floor && Mathf.Abs(radius-data.Radius) < .05f) return;
            floor = data.Floor;
            radius = data.Radius;
            float center = grid.Origin+grid.Width*grid.Pitch*.5f;
            for (int i = 0; i < ring.positionCount; ++i)
            {
                float angle = 2*Mathf.PI*i/ring.positionCount;
                ring.SetPosition(i,new Vector3(center+Mathf.Cos(angle)*radius,camera.transform.position.y-.75f,
                    center+Mathf.Sin(angle)*radius));
            }
        }
    }
}
