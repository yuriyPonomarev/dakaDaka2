using Emberdelve.Components;
using Unity.Entities;
using Unity.NetCode;
using ConnectionState = Emberdelve.Components.ConnectionState;

namespace Emberdelve.Net
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup),OrderLast = true),UpdateBefore(typeof(GhostSendSystem))]
    public partial struct FloorRelevancySystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<NavGrid>();
            state.RequireForUpdate<GhostRelevancy>();
        }

        public void OnUpdate(ref SystemState state)
        {
            state.EntityManager.CompleteDependencyBeforeRW<GhostRelevancy>();
            ref var filter = ref SystemAPI.GetSingletonRW<GhostRelevancy>().ValueRW;
            filter.GhostRelevancyMode = GhostRelevancyMode.SetIsRelevant;
            var pairs = filter.GhostRelevancySet;
            pairs.Clear();
            foreach (var member in SystemAPI.Query<RefRO<ConnectionState>>().WithAll<NetworkStreamInGame>())
            foreach (var (resident,ghost) in SystemAPI.Query<RefRO<FloorResident>,RefRO<GhostInstance>>())
            {
                if (resident.ValueRO.Floor != member.ValueRO.Floor || ghost.ValueRO.ghostId <= 0) continue;
                pairs.TryAdd(new RelevantGhostForConnection(member.ValueRO.Player,ghost.ValueRO.ghostId),1);
            }
        }
    }
}
