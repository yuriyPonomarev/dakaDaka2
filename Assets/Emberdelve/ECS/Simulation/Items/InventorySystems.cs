using Emberdelve.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;
using Unity.Mathematics;
using Unity.Transforms;
using ConnectionState = Emberdelve.Components.ConnectionState;

namespace Emberdelve.Simulation.Items
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(ItemStage), OrderFirst = true)]
    [Unity.Burst.BurstCompile]
    public partial struct ItemIdentitySystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<ItemUid>();

        [Unity.Burst.BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // Reserve a contiguous range for this update. Failed commands may leave gaps.
            // No ID is ever reissued, including when a stack is merged away.
            ulong count = 0;
            foreach (var grants in SystemAPI.Query<DynamicBuffer<LootGrant>>().WithNone<RivalArrival>()) count += (ulong)grants.Length;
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
            // Combat updates one live magazine. Persist it by UID before an equip, drop,
            // transfer or death can move that instance into a different container.
            foreach (var (prepared, ammo, inventory) in SystemAPI.Query<RefRW<EntryLoadout>,
                         RefRO<AmmoState>, DynamicBuffer<InventoryItem>>())
            {
                ref var entry = ref prepared.ValueRW;
                if (entry.MagazineUid == 0 || entry.Loaded == ammo.ValueRO.Loaded) continue;
                int at = InventoryTransfer.Index(inventory,entry.MagazineUid);
                if (at < 0) continue;
                inventory.ElementAt(at).Magazine = entry.Loaded = ammo.ValueRO.Loaded;
            }
            var counter = SystemAPI.GetSingleton<ItemUid>();
            ulong cursor = counter.Last - counter.Reserved;
            // Grant refuses UID zero. With no reserved identifiers every
            // attempt would fail before touching a single slot. Skip the
            // second full pass over chests, bags and floor drops in that case.
            if (counter.Reserved != 0)
            {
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
            }

            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            var queue = SystemAPI.GetSingletonBuffer<InventoryIntent>();
            var em = state.EntityManager;
            // The debit and its healing event were accepted together before any inventory requests.
            foreach (var (debits, stacks, revision) in SystemAPI.Query<DynamicBuffer<UseDebit>,
                         DynamicBuffer<InventoryItem>, RefRW<InventoryVersion>>())
            {
                foreach (var debit in debits)
                {
                    int index = InventoryTransfer.Index(stacks, debit.Uid);
                    if (--stacks.ElementAt(index).Count == 0) stacks.RemoveAt(index);
                    revision.ValueRW.Value++;
                }
                debits.Clear();
            }
            var recipes = SystemAPI.TryGetSingleton<ItemRecipes>(out var data) ? data : default;
            foreach (var (owner, entity) in SystemAPI.Query<RefRO<CorpseOwner>>().WithAll<ItemPlacement>().WithEntityAccess())
            {
                var actor = owner.ValueRO.Actor;
                if (!em.HasBuffer<InventoryItem>(actor)) continue;
                var source = em.GetBuffer<InventoryItem>(actor);
                var target = em.GetBuffer<InventoryItem>(entity);
                // Growing another buffer of the same type invalidates array enumerators. Copy each
                // complete buffer into the fresh corpse before releasing any of the actor's holdings.
                var properties = em.GetBuffer<ItemAffix>(actor);
                var pending = em.GetBuffer<LootGrant>(actor);
                target.CopyFrom(source);
                // Rivals have a single class magazine, independent of which hand is active.
                // Attach its remaining shots to the worn weapon once, never to spare loot.
                if (em.HasComponent<BotTag>(actor) && em.HasComponent<AmmoState>(actor) &&
                    em.HasComponent<CombatKitRef>(actor) && recipes.Book.IsCreated)
                {
                    uint bow = em.GetComponentData<CombatKitRef>(actor).Value.Value.Bow;
                    for (int i = 0; i < target.Length; ++i)
                    {
                        if (target[i].X != -1 || (target[i].Y != 1 && target[i].Y != 12) ||
                            recipes.Book.Value.Lookup(target[i].Item).Weapon != bow) continue;
                        target.ElementAt(i).Magazine = em.GetComponentData<AmmoState>(actor).Loaded;
                        break;
                    }
                }
                em.GetBuffer<ItemAffix>(entity).CopyFrom(properties);
                em.GetBuffer<LootGrant>(entity).CopyFrom(pending);
                source.Clear();
                properties.Clear();
                pending.Clear();
                var revision = em.GetComponentData<InventoryVersion>(actor);
                revision.Value++;
                em.SetComponentData(actor, revision);
                em.SetComponentData(entity, revision);
            }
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
                        reply.Code = Apply(em,ecb,recipes,actor,intent.Request,split,ref reply);
                    }
                    reply.BagVersion = em.GetComponentData<InventoryVersion>(actor).Value;
                }
                var rpc = ecb.CreateEntity();
                ecb.AddComponent(rpc, reply);
                ecb.AddComponent(rpc, new SendRpcCommandRequest { TargetConnection = conn });
            }
            queue.Clear();

            // A completed G on loose ammunition is already the owner's pickup intent.
            // Reuse the same reveal, identity, version and placement checks as a manual Take.
            var now = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            foreach (var (access,found,hp,actor) in SystemAPI.Query<RefRW<ContainerAccess>,
                         DynamicBuffer<SearchProgress>,RefRO<Health>>().WithEntityAccess())
            {
                var view = access.ValueRO;
                if (hp.ValueRO.Value <= 0 || view.Kind != ContainerKind.Ground ||
                    view.Target == Entity.Null || found.IsEmpty) continue;
                bool rival = SystemAPI.HasComponent<BotBrain>(actor);
                if (rival)
                {
                    var bot = SystemAPI.GetComponent<BotBrain>(actor);
                    if (!bot.Rival || bot.Target != view.Target) continue;
                }
                else if (!SystemAPI.HasComponent<GhostOwner>(actor) || !view.Opened.IsValid ||
                    view.Opened != now || found.Length != 1 || !recipes.Book.IsCreated ||
                    !recipes.Book.Value.IsAmmo(found[0].Item)) continue;
                var request = new InventoryRequest { Action = InventoryAction.Take, Source = found[0].Uid,
                    Container = view.Number, OtherVersion = view.Version, X = -1, Y = -1,
                    BagVersion = em.GetComponentData<InventoryVersion>(actor).Value };
                InventoryResult result = default;
                var code = Apply(em,ecb,recipes,actor,request,0,ref result);
                if (rival)
                {
                    ref var bot = ref SystemAPI.GetComponentRW<BotBrain>(actor).ValueRW;
                    bot.Searched |= code == InventoryCode.Applied;
                    bot.Target = Entity.Null;
                    bot.LootScan = now;
                    bot.LootScan.Add(2*SliceRoom.Hz);
                    continue;
                }
                // Suppress the loot window for a consumed parcel, including one another
                // viewer just won. A full bag keeps the remainder available for manual pickup.
                var remaining = em.GetBuffer<InventoryItem>(view.Target);
                if (remaining.IsEmpty)
                {
                    access.ValueRW = default;
                    found.Clear();
                    SystemAPI.GetBuffer<RevealedAffix>(actor).Clear();
                }
                else if (code == InventoryCode.Applied)
                {
                    access.ValueRW.Version = result.OtherVersion;
                    found.ElementAt(0).Count = remaining[0].Count;
                }
            }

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

        private static InventoryCode Drop(EntityManager em, EntityCommandBuffer ecb, Entity actor,
            in InventoryRequest cmd, DynamicBuffer<InventoryItem> items, DynamicBuffer<ItemAffix> properties)
        {
            if (cmd.Source == 0 || cmd.Target != 0 || cmd.Amount != 0 || cmd.Container != 0 ||
                cmd.OtherVersion != 0 || cmd.X != 0 || cmd.Y != 0) return InventoryCode.Invalid;
            int at = InventoryTransfer.Index(items, cmd.Source);
            if (at < 0) return InventoryCode.Missing;
            var item = items[at];
            var bag = em.GetComponentData<ContainerInfo>(actor);
            bool worn = item.X == -1 && item.Y >= 1 && item.Y <= 13;
            bool belt = item.X >= bag.Width && item.X < bag.Width + 6 && item.Y == 0;
            bool packed = item.X >= 0 && item.X < bag.Width && item.Y >= 0 && item.Y < bag.Height;
            if (bag.Kind != ContainerKind.Bag || !(packed || worn || belt) || item.Width <= 0 || item.Height <= 0)
                return InventoryCode.Invalid;
            if (em.HasComponent<ConsumableUse>(actor) && em.GetComponentData<ConsumableUse>(actor).Uid == item.Uid)
                return InventoryCode.Unavailable;
            if (worn && (item.Y <= 2 || item.Y >= 12) && em.HasComponent<WeaponState>(actor))
            {
                var hands = em.GetComponentData<WeaponState>(actor);
                if (hands.Set == (item.Y <= 2 ? 0 : 1) && (hands.Phase != AttackPhase.Idle ||
                    (em.HasComponent<DrawState>(actor) && em.GetComponentData<DrawState>(actor).Start.IsValid) ||
                    (em.HasComponent<AmmoState>(actor) && em.GetComponentData<AmmoState>(actor).ReloadEnd.IsValid)))
                    return InventoryCode.Unavailable;
            }
            var pose = em.GetComponentData<LocalTransform>(actor);
            var ground = ecb.CreateEntity();
            ecb.AddComponent(ground, new PendingDrop
                { Position = pose.Position + math.up() * .24f + math.forward(pose.Rotation) * .65f });
            item.X = item.Y = 0;
            ecb.AddBuffer<InventoryItem>(ground).Add(item);
            var affixes = ecb.AddBuffer<ItemAffix>(ground);
            InventoryTransfer.MoveAffixes(item.Uid, properties, affixes);
            items.RemoveAt(at);
            return InventoryCode.Applied;
        }

        private static bool CanEquip(EntityManager em, Entity actor, in ItemSpec spec)
        {
            if (spec.Slot != 1) return true;
            if (em.GetComponentData<WeaponState>(actor).Phase != AttackPhase.Idle) return false;
            if (em.HasBuffer<EquippableKit>(actor))
                return spec.Weapon != 0 && EquippableKit.TryFind(em.GetBuffer<EquippableKit>(actor, true),
                    spec.Weapon, out var option) && option.Visual != SliceLoadout.Fists;
            var kit = em.GetComponentData<CombatKitRef>(actor).Value;
            return spec.Weapon == kit.Value.Sword || spec.Weapon == kit.Value.Bow;
        }

        private static InventoryCode Apply(EntityManager em, EntityCommandBuffer ecb, ItemRecipes recipes, Entity actor, in InventoryRequest cmd,
            ulong split, ref InventoryResult reply)
        {
            var version = em.GetComponentData<InventoryVersion>(actor);
            if (version.Value != cmd.BagVersion) return InventoryCode.Stale;
            if (cmd.Source != 0 && em.HasComponent<EquipmentRevision>(actor) &&
                cmd.Source == em.GetComponentData<EquipmentRevision>(actor).BeltWeapon &&
                em.GetComponentData<WeaponState>(actor).Phase != AttackPhase.Idle)
                return InventoryCode.Unavailable;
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
                    uint revealed = 0;
                    foreach (var row in em.GetBuffer<SearchProgress>(actor))
                        if (row.Uid == cmd.Source) { revealed = row.Item; break; }
                    if (revealed == 0) return InventoryCode.Unavailable;
                    if (cmd.X == -1 && cmd.Y > 0 &&
                        (!recipes.Book.IsCreated || !CanEquip(em,actor,recipes.Book.Value.Lookup(revealed))))
                        return InventoryCode.Unavailable;
                    code = InventoryTransfer.Transfer(cmd,bag,contents,properties,items,affixes,recipes);
                }
                else code = InventoryTransfer.Transfer(cmd,grid,items,affixes,contents,properties);
                if (code != InventoryCode.Applied) return code;
                reply.OtherVersion = ++external.Value;
                em.SetComponentData(other,external);
                if (grid.Kind == ContainerKind.Ground && contents.IsEmpty) ecb.DestroyEntity(other);
            }
            else if (cmd.Action == InventoryAction.Drop)
                code = Drop(em,ecb,actor,cmd,items,affixes);
            else if (cmd.Action == InventoryAction.Equip || cmd.Action == InventoryAction.Belt)
            {
                int at = InventoryTransfer.Index(items,cmd.Source);
                if (at < 0) return InventoryCode.Missing;
                var spec = recipes.Book.Value.Lookup(items[at].Item);
                if (cmd.Action == InventoryAction.Equip && !CanEquip(em,actor,spec)) return InventoryCode.Unavailable;
                code = InventoryTransfer.Assign(cmd,bag,items,affixes,ref recipes.Book.Value);
            }
            else if (cmd.Action == InventoryAction.Use)
            {
                if (cmd.Container != 0 || cmd.OtherVersion != 0 || cmd.Target != 0 || cmd.Amount != 0) return InventoryCode.Invalid;
                int index = InventoryTransfer.Index(items,cmd.Source);
                if (index < 0) return InventoryCode.Missing;
                var stack = items[index];
                if (stack.X < 0 || recipes.Book.Value.Lookup(stack.Item).Heal <= 0 ||
                    stack.ProfileHigh != 0 || stack.ProfileLow != 0) return InventoryCode.Invalid;
                var hp = em.GetComponentData<Health>(actor);
                var orders = em.GetBuffer<UseOrder>(actor);
                if (hp.Value <= 0 || hp.Value >= hp.Max || !orders.IsEmpty || em.GetComponentData<ConsumableUse>(actor).Uid != 0 ||
                    em.GetComponentData<WeaponState>(actor).Phase != AttackPhase.Idle ||
                    em.GetComponentData<DrawState>(actor).Start.IsValid ||
                    em.GetComponentData<AmmoState>(actor).ReloadEnd.IsValid) return InventoryCode.Unavailable;
                orders.Add(new UseOrder { Uid = stack.Uid, Hurt = hp.Hurt, Version = version.Value + 1 });
                code = InventoryCode.Applied;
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
