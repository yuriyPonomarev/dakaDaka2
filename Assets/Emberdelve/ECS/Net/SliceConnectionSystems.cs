using Emberdelve.Components;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using ConnectionState = Emberdelve.Components.ConnectionState;

namespace Emberdelve.Net
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(AdmissionStage), OrderFirst = true)]
    public partial struct DisconnectSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceRoom>();
        public void OnUpdate(ref SystemState state)
        {
            var events = SystemAPI.GetSingletonBuffer<RosterChange>();
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (member, connection) in SystemAPI.Query<RefRO<ConnectionState>>()
                         .WithNone<NetworkStreamConnection>().WithEntityAccess())
            {
                if (state.EntityManager.Exists(member.ValueRO.Character))
                    SystemAPI.GetSingletonBuffer<BagDeparture>().Add(new BagDeparture
                        { Actor = member.ValueRO.Character, Player = member.ValueRO.Player });
                events.Add(new RosterChange { Player = member.ValueRO.Player });
                ecb.RemoveComponent<ConnectionState>(connection);
            }
            ecb.Playback(state.EntityManager);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(AdmissionStage)), UpdateAfter(typeof(DisconnectSystem))]
    public partial struct RpcReceiveSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceRoom>();
        public void OnUpdate(ref SystemState state)
        {
            var ready = SystemAPI.GetSingletonBuffer<FloorReady>();
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (data, origin, rpc) in SystemAPI.Query<RefRO<FloorAdmissionRpc>, RefRO<ReceiveRpcCommandRequest>>()
                         .WithEntityAccess())
            {
                ready.Add(new FloorReady { Connection = origin.ValueRO.SourceConnection, Request = data.ValueRO });
                ecb.DestroyEntity(rpc);
            }
            ecb.Playback(state.EntityManager);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(AdmissionStage)), UpdateAfter(typeof(RpcReceiveSystem))]
    public partial struct ConnectApprovalSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceRoom>();
        public void OnUpdate(ref SystemState state)
        {
            var ready = SystemAPI.GetSingletonBuffer<FloorReady>();
            if (ready.IsEmpty) return;
            var choices = SystemAPI.GetSingletonBuffer<RoomLoadout>(true);
            int taken = 0;
            foreach (var member in SystemAPI.Query<RefRO<ConnectionState>>()) taken |= 1 << member.ValueRO.Slot;
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            using var seen = new NativeHashSet<Entity>(ready.Length, Allocator.Temp);
            foreach (var entry in ready)
            {
                var conn = entry.Connection;
                if (!SystemAPI.HasComponent<NetworkId>(conn) || !seen.Add(conn)) continue;
                if (SystemAPI.HasComponent<ConnectionState>(conn))
                {
                    var existing = SystemAPI.GetComponent<ConnectionState>(conn);
                    if (entry.Request.Floor != existing.Floor+1 || entry.Request.Preset != existing.Preset ||
                        entry.Request.Skills != existing.Skills ||
                        !SystemAPI.TryGetSingleton<FloorMap>(out var active) ||
                        !FloorPlanCodec.Matches(active.Plan.Value.Message,entry.Request) ||
                        !SystemAPI.HasComponent<FloorPlanSent>(conn) ||
                        SystemAPI.GetComponent<FloorPlanSent>(conn).Fingerprint != entry.Request.Fingerprint) continue;
                    existing.Floor = entry.Request.Floor;
                    SystemAPI.SetComponent(conn,existing);
                    continue;
                }
                if ((SystemAPI.TryGetSingleton<RaidState>(out var raid) && raid.Finished) ||
                    (SystemAPI.HasSingleton<PreparedRaid>() && !SystemAPI.HasComponent<EntryLoadout>(conn)) ||
                    (SystemAPI.TryGetSingleton<FloorTransit>(out var transfer) && transfer.Active) ||
                    taken == 3 || !SystemAPI.HasComponent<FloorPlanSent>(conn) ||
                    SystemAPI.GetComponent<FloorPlanSent>(conn).Fingerprint != entry.Request.Fingerprint ||
                    !SystemAPI.TryGetSingleton<FloorMap>(out var map) ||
                    !FloorPlanCodec.Matches(map.Plan.Value.Message, entry.Request) ||
                    (uint)entry.Request.Preset >= (uint)choices.Length ||
                    entry.Request.ClassId != SystemAPI.GetComponent<ClassRef>(choices[entry.Request.Preset].Prefab).Id)
                {
                    ecb.AddComponent<NetworkStreamRequestDisconnect>(conn);
                    continue;
                }
                var profile = SystemAPI.GetComponent<CombatKitRef>(choices[entry.Request.Preset].Prefab).Value;
                // Two inherent abilities per class, followed by the shared pool.
                if (!Rules.SkillNetLimits.ValidKit(entry.Request.Skills,
                    profile.Value.Abilities.Length-2,profile.Value.PassiveIds.Length))
                {
                    ecb.AddComponent<NetworkStreamRequestDisconnect>(conn);
                    continue;
                }
                int slot = (taken & 1) == 0 ? 0 : 1;
                taken |= 1 << slot;
                ecb.AddComponent(conn, new ConnectionState { Floor = entry.Request.Floor, Slot = slot,
                    Preset = entry.Request.Preset, Skills = entry.Request.Skills, Player = SystemAPI.GetComponent<NetworkId>(conn).Value });
                ecb.AddComponent<NetworkStreamInGame>(conn);
            }
            ready.Clear();
            ecb.Playback(state.EntityManager);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(AdmissionStage)), UpdateAfter(typeof(ConnectApprovalSystem))]
    public partial struct PlayerJoinSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceRoom>();
        public void OnUpdate(ref SystemState state)
        {
            var requests = SystemAPI.GetSingletonBuffer<SpawnRequest>();
            foreach (var (member, target, conn) in SystemAPI.Query<RefRO<ConnectionState>, RefRW<CommandTarget>>()
                         .WithAll<NetworkStreamInGame>().WithEntityAccess())
            {
                var actor = member.ValueRO.Character;
                if (actor == Entity.Null)
                    requests.Add(new SpawnRequest { Connection = conn, Id = member.ValueRO.Player, Slot = member.ValueRO.Slot, Preset = member.ValueRO.Preset });
                else target.ValueRW.targetEntity = actor;
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(AdmissionStage)), UpdateAfter(typeof(ConnectApprovalSystem))]
    public partial struct IntentGateSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceRoom>();
        public void OnUpdate(ref SystemState state)
        {
            var tick = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (request, source, rpc) in SystemAPI.Query<RefRO<InventoryRequest>, RefRO<ReceiveRpcCommandRequest>>()
                         .WithEntityAccess())
            {
                ecb.DestroyEntity(rpc);
                var conn = source.ValueRO.SourceConnection;
                if (!SystemAPI.HasComponent<ConnectionState>(conn)) continue;
                var member = SystemAPI.GetComponent<ConnectionState>(conn);
                if (!SystemAPI.HasComponent<NetworkStreamInGame>(conn)) continue;
                var code = InventoryCode.Applied;
                if (request.ValueRO.Sequence <= member.LastIntent) code = InventoryCode.Duplicate;
                else
                {
                    // A rejected number cannot become executable by retrying after the rate limit.
                    member.LastIntent = request.ValueRO.Sequence;
                    if (member.LastRequest.IsValid && tick.TicksSince(member.LastRequest) < 6)
                        code = InventoryCode.Throttled;
                    else member.LastRequest = tick;
                    SystemAPI.SetComponent(conn, member);
                }
                if (SystemAPI.TryGetSingleton<RaidState>(out var raid) && (raid.Finished || raid.Phase == RaidPhase.Transit))
                    code = InventoryCode.Unavailable;
                if (code != InventoryCode.Applied) SystemAPI.GetSingletonRW<SliceMetrics>().ValueRW.Rejected++;
                SystemAPI.GetSingletonBuffer<InventoryIntent>().Add(new InventoryIntent
                {
                    Connection = conn, Actor = member.Character, Request = request.ValueRO, Validation = code
                });
            }
            ecb.Playback(state.EntityManager);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial struct InventoryReplySystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceRoom>();
        public void OnUpdate(ref SystemState state)
        {
            var replies = SystemAPI.GetSingletonBuffer<InventoryReply>();
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (result, rpc) in SystemAPI.Query<RefRO<InventoryResult>>()
                         .WithAll<ReceiveRpcCommandRequest>().WithEntityAccess())
            {
                if (replies.Length >= 32) replies.RemoveAt(0);
                replies.Add(new InventoryReply { Result = result.ValueRO });
                ecb.DestroyEntity(rpc);
            }
            ecb.Playback(state.EntityManager);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [BurstCompile, UpdateInGroup(typeof(CommandStage))]
    public partial struct CommandSanitizeSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            bool closed = state.WorldUnmanaged.IsServer() &&
                SystemAPI.TryGetSingleton<RaidState>(out var raid) && (raid.Finished || raid.Phase == RaidPhase.Transit);
            foreach (var command in SystemAPI.Query<RefRW<PlayerCommand>>().WithAll<Simulate>())
            {
                ref var cmd = ref command.ValueRW;
                if (closed) { cmd = new PlayerCommand { Aim = cmd.Aim }; }
                if (!math.all(math.isfinite(cmd.Move))) cmd.Move = default;
                cmd.Move = math.clamp(cmd.Move, -1f, 1f);
                if (math.lengthsq(cmd.Move) > 1f) cmd.Move = math.normalize(cmd.Move);
                if (!math.all(math.isfinite(cmd.Aim))) cmd.Aim = default;
                cmd.Aim = new float2(cmd.Aim.x % 360f, math.clamp(cmd.Aim.y, -85f, 85f));
            }
        }
    }
}
