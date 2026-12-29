using Emberdelve.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;
using ConnectionState = Emberdelve.Components.ConnectionState;

namespace Emberdelve.Simulation.Raid
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(RaidStage)),UpdateAfter(typeof(FloorFlowSystem))]
    public partial struct RaidResultSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<RaidSettings>();
            state.RequireForUpdate<LaunchRequest>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var raid = SystemAPI.GetSingleton<RaidState>();
            var launch = SystemAPI.GetSingleton<LaunchRequest>();
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (ack,origin,rpc) in SystemAPI.Query<RefRO<ResultAck>,RefRO<ReceiveRpcCommandRequest>>().WithEntityAccess())
            {
                ecb.DestroyEntity(rpc);
                var peer = origin.ValueRO.SourceConnection;
                if (SystemAPI.HasComponent<ResultSent>(peer) &&
                    ack.ValueRO.Number == SystemAPI.GetComponent<ResultSent>(peer).Result.Number)
                    ecb.AddComponent<ResultAccepted>(peer);
            }
            if (raid.Finished)
            {
                var tick = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
                var clock = SystemAPI.GetSingleton<RaidClock>();
                foreach (var (member,peer) in SystemAPI.Query<RefRO<ConnectionState>>()
                             .WithAll<NetworkStreamInGame>().WithNone<ResultSent>().WithEntityAccess())
                {
                    var actor = member.ValueRO.Character;
                    bool alive = SystemAPI.HasComponent<Health>(actor) && SystemAPI.GetComponent<Health>(actor).Value > 0;
                    var result = new RunResultData { Number = launch.RaidNumber, Player = member.ValueRO.Player,
                        Floor = clock.Floor, Outcome = alive ? raid.Phase : RaidPhase.Defeated,
                        ElapsedTicks = clock.RaidStarted.IsValid ? tick.TicksSince(clock.RaidStarted) : 0 };
                    // Items are already owner-only ghosts. Settlement reads the authoritative inventory.
                    var summary = new ResultSent();
                    if (result.Outcome == RaidPhase.Extracted)
                    {
                        summary.Ammo = SystemAPI.GetComponent<AmmoState>(actor);
                        if (SystemAPI.HasComponent<EntryLoadout>(actor))
                        {
                            var prepared = SystemAPI.GetComponent<EntryLoadout>(actor);
                            summary.BowReserve = prepared.BowReserve;
                            summary.CrossbowReserve = prepared.CrossbowReserve;
                        }
                        summary.WeaponSet = SystemAPI.GetComponent<ActiveWeapon>(actor).Set;
                        var stacks = ecb.AddBuffer<ExtractedStack>(peer);
                        var properties = ecb.AddBuffer<ExtractedStat>(peer);
                        foreach (var affix in state.EntityManager.GetBuffer<ItemAffix>(actor,true))
                            properties.Add(new ExtractedStat { Value = affix });
                        foreach (var item in state.EntityManager.GetBuffer<InventoryItem>(actor,true))
                        {
                            stacks.Add(new ExtractedStack { Value = item });
                            ++result.Stacks;
                            result.Units += item.Count;
                        }
                    }
                    summary.Result = result;
                    ecb.AddComponent(peer,summary);
                    var message = ecb.CreateEntity();
                    ecb.AddComponent(message,result);
                    ecb.AddComponent(message,new SendRpcCommandRequest { TargetConnection = peer });
                }
            }
            if (!ecb.IsEmpty) ecb.Playback(state.EntityManager);
        }
    }
}
