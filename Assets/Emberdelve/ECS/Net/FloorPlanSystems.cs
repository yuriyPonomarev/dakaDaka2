using Emberdelve.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;

namespace Emberdelve.Net
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup)), UpdateAfter(typeof(FloorAssemblyStage))]
    public partial struct FloorPlanSendSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<FloorBuilt>();

        public void OnUpdate(ref SystemState state)
        {
            var message = SystemAPI.GetSingleton<FloorMap>().Plan.Value.Message;
            var built = SystemAPI.GetSingleton<FloorBuilt>();
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (_, connection) in SystemAPI.Query<RefRO<NetworkId>>()
                         .WithNone<NetworkStreamRequestDisconnect>().WithEntityAccess())
            {
                if (SystemAPI.HasComponent<FloorPlanSent>(connection) &&
                    SystemAPI.GetComponent<FloorPlanSent>(connection).Fingerprint == built.Fingerprint) continue;
                if (SystemAPI.HasSingleton<PreparedRaid>() && !SystemAPI.HasComponent<Emberdelve.Components.ConnectionState>(connection) &&
                    !SystemAPI.HasComponent<EntryLoadout>(connection)) continue;
                var rpc = ecb.CreateEntity();
                ecb.AddComponent(rpc,message);
                ecb.AddComponent(rpc,new SendRpcCommandRequest { TargetConnection = connection });
                ecb.AddComponent(connection,new FloorPlanSent { Fingerprint = built.Fingerprint });
            }
            if (!ecb.IsEmpty) ecb.Playback(state.EntityManager);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup)), UpdateAfter(typeof(GhostSimulationSystemGroup)), UpdateBefore(typeof(FloorAssemblyStage))]
    public partial struct FloorPlanReceiveSystem : ISystem
    {
        private BlobAssetReference<FloorPlan> allocation;

        public void OnCreate(ref SystemState state) => state.RequireForUpdate<FloorCatalog>();

        public void OnUpdate(ref SystemState state)
        {
            var root = SystemAPI.GetSingletonEntity<FloorCatalog>();
            var catalog = SystemAPI.GetSingleton<FloorCatalog>();
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (message, origin, rpc) in SystemAPI.Query<RefRO<FloorPlanMessage>,RefRO<ReceiveRpcCommandRequest>>()
                         .WithEntityAccess())
            {
                ecb.DestroyEntity(rpc);
                var connection = origin.ValueRO.SourceConnection;
                if (!SystemAPI.HasComponent<NetworkId>(connection)) continue;
                if (allocation.IsCreated &&
                    FloorPlanCodec.Fingerprint(message.ValueRO) == FloorPlanCodec.Fingerprint(allocation.Value.Message)) continue;
                if ((allocation.IsCreated && message.ValueRO.Floor != allocation.Value.Message.Floor+1) ||
                    !FloorPlanCodec.Decode(ref catalog.Value.Value,message.ValueRO,out var next))
                {
                    ecb.AddComponent<NetworkStreamRequestDisconnect>(connection);
                    continue;
                }
                if (allocation.IsCreated)
                {
                    state.EntityManager.CompleteAllTrackedJobs();
                    allocation.Dispose();
                }
                allocation = next;
                ecb.AddComponent(root,new FloorMap { Plan = allocation });
            }
            if (!ecb.IsEmpty) ecb.Playback(state.EntityManager);
        }

        public void OnDestroy(ref SystemState state)
        {
            if (allocation.IsCreated) allocation.Dispose();
        }
    }
}
