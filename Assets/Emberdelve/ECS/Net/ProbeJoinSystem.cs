using Emberdelve.Components;
using Unity.Burst;
using Unity.Entities;
using Unity.NetCode;

namespace Emberdelve.Net
{
    // Only the probe SubScene can enable this handshake. Real raid admission belongs to a later step.
    [BurstCompile]
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(EndSimulationEntityCommandBufferSystem))]
    public partial struct ProbeJoinSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<BootstrapProbe>();
            state.RequireForUpdate<LaunchRequest>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.GetSingleton<LaunchRequest>().Mode != LaunchMode.Loopback) return;
            var commands = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>()
                .CreateCommandBuffer(state.WorldUnmanaged);
            uint revision = SystemAPI.GetSingleton<BootstrapProbe>().Revision;
            if (state.WorldUnmanaged.IsClient())
            {
                foreach (var (_, connection) in SystemAPI.Query<RefRO<NetworkId>>()
                    .WithAll<NetworkStreamConnection>().WithNone<NetworkStreamInGame>().WithEntityAccess())
                {
                    var ready = commands.CreateEntity();
                    commands.AddComponent(ready, new ProbeReadyRpc { Revision = revision });
                    commands.AddComponent(ready, new SendRpcCommandRequest { TargetConnection = connection });
                    commands.AddComponent<NetworkStreamInGame>(connection);
                }
                return;
            }

            foreach (var (ready, sender, rpc) in SystemAPI.Query<RefRO<ProbeReadyRpc>, RefRO<ReceiveRpcCommandRequest>>()
                .WithEntityAccess())
            {
                var connection = sender.ValueRO.SourceConnection;
                if (ready.ValueRO.Revision == revision && SystemAPI.HasComponent<NetworkId>(connection)
                    && !SystemAPI.HasComponent<NetworkStreamInGame>(connection))
                    commands.AddComponent<NetworkStreamInGame>(connection);
                commands.DestroyEntity(rpc);
            }
        }
    }
}
