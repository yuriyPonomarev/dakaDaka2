using Emberdelve.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;

namespace Emberdelve.App
{
    // Do not dispose a world from its own update. The launcher drains these receipts in LateUpdate.
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup)),UpdateAfter(typeof(GhostSimulationSystemGroup))]
    public partial struct RaidTeardownSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<RaidReceipt>();

        public void OnUpdate(ref SystemState state)
        {
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            ref var receipt = ref SystemAPI.GetSingletonRW<RaidReceipt>().ValueRW;
            foreach (var (data,source,rpc) in SystemAPI.Query<RefRO<RunResultData>,RefRO<ReceiveRpcCommandRequest>>().WithEntityAccess())
            {
                ecb.DestroyEntity(rpc);
                var peer = source.ValueRO.SourceConnection;
                var result = data.ValueRO;
                if (result.Number == 0 || !SystemAPI.HasComponent<NetworkId>(peer) ||
                    SystemAPI.GetComponent<NetworkId>(peer).Value != result.Player ||
                    (result.Outcome != RaidPhase.Extracted && result.Outcome != RaidPhase.Expired &&
                    result.Outcome != RaidPhase.Defeated)) continue;
                if (receipt.Result.Number == 0) receipt.Result = result;
                if (receipt.Result.Number != result.Number) continue;
                var ack = ecb.CreateEntity();
                ecb.AddComponent(ack,new ResultAck { Number = result.Number });
                ecb.AddComponent(ack,new SendRpcCommandRequest { TargetConnection = peer });
            }
            if (!ecb.IsEmpty) ecb.Playback(state.EntityManager);
        }
    }
}
