using Emberdelve.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;
using ConnectionState = Emberdelve.Components.ConnectionState;

namespace Emberdelve.Simulation.Items
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(ItemStage), OrderFirst = true)]
    public partial struct ItemIdentitySystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<ItemUid>();

        public void OnUpdate(ref SystemState state)
        {
            // Reserve a contiguous range for this update. Failed commands may leave gaps.
            // No ID is ever reissued, including when a stack is merged away.
            ulong count = 0;
            foreach (var grants in SystemAPI.Query<DynamicBuffer<LootGrant>>()) count += (ulong)grants.Length;
            foreach (var intent in SystemAPI.GetSingletonBuffer<InventoryIntent>(true))
                if (intent.Validation == InventoryCode.Applied && intent.Request.Action == InventoryAction.Split) ++count;
            ref var counter = ref SystemAPI.GetSingletonRW<ItemUid>().ValueRW;
            counter.Reserved = count <= ulong.MaxValue - counter.Last ? count : 0;
            counter.Last += counter.Reserved;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(ItemStage), OrderLast = true), UpdateAfter(typeof(LootSearchSystem))]
    public partial struct InventoryCommandSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<ItemUid>();

        private static ulong Next(ref ulong cursor, ulong last) => cursor < last ? ++cursor : 0;

        public void OnUpdate(ref SystemState state)
        {
            var counter = SystemAPI.GetSingleton<ItemUid>();
            ulong cursor = counter.Last - counter.Reserved;
            foreach (var (grants, items, affixes, grid, version) in SystemAPI.Query<DynamicBuffer<LootGrant>,
                         DynamicBuffer<InventoryItem>, DynamicBuffer<ItemAffix>, RefRO<ContainerInfo>, RefRW<InventoryVersion>>())
            {
                int filled = 0;
                foreach (var grant in grants)
                {
                    if (!InventoryTransfer.Grant(grid.ValueRO,items,affixes,grant,Next(ref cursor,counter.Last))) break;
                    ++filled;
                    version.ValueRW.Value++;
                }
                if (filled > 0) grants.RemoveRange(0, filled);
            }

            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            var queue = SystemAPI.GetSingletonBuffer<InventoryIntent>();
            var em = state.EntityManager;
            foreach (var intent in queue)
            {
                var conn = intent.Connection;
                if (!em.HasComponent<NetworkStreamConnection>(conn) || !em.HasComponent<NetworkStreamInGame>(conn) ||
                    !em.HasComponent<ConnectionState>(conn)) continue;
                var actor = intent.Actor;
                var reply = new InventoryResult { Sequence = intent.Request.Sequence, Code = intent.Validation };
                if (actor == Entity.Null || em.GetComponentData<ConnectionState>(conn).Character != actor ||
                    !em.HasComponent<GhostOwner>(actor) || !em.HasComponent<NetworkId>(conn) ||
                    em.GetComponentData<GhostOwner>(actor).NetworkId != em.GetComponentData<NetworkId>(conn).Value ||
                    !em.HasComponent<Health>(actor) || em.GetComponentData<Health>(actor).Value <= 0)
                    reply.Code = InventoryCode.Unauthorized;
                else
                {
                    if (reply.Code == InventoryCode.Applied)
                    {
                        ulong split = intent.Request.Action == InventoryAction.Split ? Next(ref cursor,counter.Last) : 0;
                        reply.Code = Apply(em,actor,intent.Request,split,ref reply);
                    }
                    reply.BagVersion = em.GetComponentData<InventoryVersion>(actor).Value;
                }
                var rpc = ecb.CreateEntity();
                ecb.AddComponent(rpc, reply);
                ecb.AddComponent(rpc, new SendRpcCommandRequest { TargetConnection = conn });
            }
            queue.Clear();

            var leaving = SystemAPI.GetSingletonBuffer<BagDeparture>();
            foreach (var departure in leaving)
            {
                var actor = departure.Actor;
                if (!em.Exists(actor)) continue;
                // Keep custody independent of the now reusable player slot. No ghost, no public inventory.
                var bag = ecb.CreateEntity();
                ecb.AddComponent(bag, new RetainedBag { Player = departure.Player });
                ecb.AddComponent(bag, em.GetComponentData<ContainerInfo>(actor));
                ecb.AddComponent(bag, em.GetComponentData<InventoryVersion>(actor));
                ecb.AddBuffer<InventoryItem>(bag).CopyFrom(em.GetBuffer<InventoryItem>(actor));
                ecb.AddBuffer<ItemAffix>(bag).CopyFrom(em.GetBuffer<ItemAffix>(actor));
                ecb.AddBuffer<LootGrant>(bag).CopyFrom(em.GetBuffer<LootGrant>(actor));
                ecb.DestroyEntity(actor);
            }
            leaving.Clear();
            if (!ecb.IsEmpty) ecb.Playback(em);
        }

        private static InventoryCode Apply(EntityManager em, Entity actor, in InventoryRequest cmd,
            ulong split, ref InventoryResult reply)
        {
            var version = em.GetComponentData<InventoryVersion>(actor);
            if (version.Value != cmd.BagVersion) return InventoryCode.Stale;
            var bag = em.GetComponentData<ContainerInfo>(actor);
            var items = em.GetBuffer<InventoryItem>(actor);
            var affixes = em.GetBuffer<ItemAffix>(actor);
            InventoryCode code;
            if (cmd.Action == InventoryAction.Take || cmd.Action == InventoryAction.Store)
            {
                var access = em.GetComponentData<ContainerAccess>(actor);
                var other = access.Target;
                if (cmd.Container == 0 || cmd.Container != access.Number || other == actor ||
                    !em.HasComponent<ContainerInfo>(other) || em.GetComponentData<InteractionTarget>(actor).Value != other)
                    return InventoryCode.Unauthorized;
                var grid = em.GetComponentData<ContainerInfo>(other);
                if (grid.Kind == ContainerKind.Bag || grid.Number != cmd.Container ||
                    (cmd.Action == InventoryAction.Store && grid.Kind != ContainerKind.Chest))
                    return InventoryCode.Unauthorized;
                var external = em.GetComponentData<InventoryVersion>(other);
                reply.OtherVersion = external.Value;
                if (external.Value != cmd.OtherVersion) return InventoryCode.Stale;
                var contents = em.GetBuffer<InventoryItem>(other);
                var properties = em.GetBuffer<ItemAffix>(other);
                if (cmd.Action == InventoryAction.Take)
                {
                    bool revealed = false;
                    foreach (var row in em.GetBuffer<SearchProgress>(actor))
                        if (row.Uid == cmd.Source) { revealed = true; break; }
                    if (!revealed) return InventoryCode.Unavailable;
                    code = InventoryTransfer.Transfer(cmd,bag,contents,properties,items,affixes);
                }
                else code = InventoryTransfer.Transfer(cmd,grid,items,affixes,contents,properties);
                if (code != InventoryCode.Applied) return code;
                reply.OtherVersion = ++external.Value;
                em.SetComponentData(other,external);
            }
            else code = InventoryTransfer.Within(cmd,bag,items,affixes,split);
            if (code == InventoryCode.Applied)
            {
                version.Value++;
                em.SetComponentData(actor,version);
            }
            return code;
        }
    }
}
