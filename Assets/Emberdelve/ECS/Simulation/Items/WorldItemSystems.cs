using Unity.Burst;
using Emberdelve.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;
using Unity.Transforms;

namespace Emberdelve.Simulation.Items
{
    // An item remains in one authoritative container throughout placement. Only the marker is public.
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SpawnStage))]
    public partial struct ItemSpawnSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<ItemRecipes>();
            state.RequireForUpdate<LootRoom>();
        }

        public void OnUpdate(ref SystemState state)
        {
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            var recipes = SystemAPI.GetSingleton<ItemRecipes>();
            var shapes = SystemAPI.GetSingleton<ItemShapes>();
            ref var room = ref SystemAPI.GetSingletonRW<LootRoom>().ValueRW;
            if (room.Serial == 0)
            {
                var chest = ecb.CreateEntity();
                ecb.AddComponent(chest, new ContainerInfo { Kind = ContainerKind.Chest, Width = 10, Height = 6 });
                ecb.AddComponent(chest, new ItemPlacement { Position = new float3(-1.35f,.43f,0) });
                ecb.AddComponent(chest, new ChestState());
                ecb.AddComponent(chest, new LootRoll { Table = recipes.Book.Value.ChestTable, Seed = room.Seed });
                ecb.AddComponent(chest, new InventoryVersion());
                ecb.AddBuffer<InventoryItem>(chest);
                ecb.AddBuffer<ItemAffix>(chest);
                ecb.AddBuffer<LootGrant>(chest);
                room.Serial = 1;
            }
            foreach (var (pending, info, entity) in SystemAPI.Query<RefRO<ItemPlacement>, RefRW<ContainerInfo>>().WithEntityAccess())
            {
                var pos = pending.ValueRO.Position;
                bool chest = info.ValueRO.Kind == ContainerKind.Chest;
                info.ValueRW.Number = ++room.Serial;
                if (chest || info.ValueRO.Kind == ContainerKind.Corpse) ecb.AddBuffer<SearchDiscovery>(entity);
                ecb.AddComponent(entity, new PhysicsCollider { Value = chest ? shapes.Chest : shapes.Parcel });
                ecb.AddSharedComponent(entity, new PhysicsWorldIndex());
                ecb.AddComponent(entity, LocalTransform.FromPosition(pos));
                ecb.AddComponent(entity, new LocalToWorld { Value = float4x4.Translate(pos) });
                ecb.AddComponent(entity, new Interactable { Reach = 3, HoldTicks = chest ? 36 : 1 });
                ecb.RemoveComponent<ItemPlacement>(entity);
            }
            if (!ecb.IsEmpty) ecb.Playback(state.EntityManager);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(ItemStage), OrderFirst = true), UpdateBefore(typeof(LootRollSystem))]
    public partial struct CorpseSpawnSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<LootRoom>();
            state.RequireForUpdate<ItemRecipes>();
        }

        public void OnUpdate(ref SystemState state)
        {
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            var recipes = SystemAPI.GetSingleton<ItemRecipes>();
            var room = SystemAPI.GetSingleton<LootRoom>();
            foreach (var (pose, id, actor) in SystemAPI.Query<RefRO<LocalTransform>, RefRO<PlayerIdentity>>()
                         .WithAll<Dead>().WithNone<CorpseCreated>().WithEntityAccess())
            {
                ecb.AddComponent<CorpseCreated>(actor);
                var corpse = ecb.CreateEntity();
                ecb.AddComponent<CorpseTag>(corpse);
                ecb.AddComponent(corpse, new CorpseOwner { Player = id.ValueRO.Value, Actor = actor });
                // The motor can still be falling. Place the one static interaction
                // volume on the level below, ignoring other actors and parcels.
                float3 feet = pose.ValueRO.Position;
                if (SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physics) &&
                    physics.CollisionWorld.CastRay(new RaycastInput
                    {
                        Start = feet + math.up() * .08f, End = feet - math.up() * 8f,
                        Filter = new CollisionFilter { BelongsTo = (uint)CollisionLayers.Body, CollidesWith = (uint)CollisionLayers.World }
                    }, out var support) && support.SurfaceNormal.y > .45f)
                    feet.y = support.Position.y;
                ecb.AddComponent(corpse, new ItemPlacement { Position = feet + math.up() * .24f });
                // Players and rivals keep their real bag, belt and worn slot coordinates.
                // Dungeon monsters have only a rolled loot grid.
                bool loadout = SystemAPI.HasComponent<ContainerInfo>(actor);
                var bag = loadout ? SystemAPI.GetComponent<ContainerInfo>(actor) : default;
                ecb.AddComponent(corpse, new ContainerInfo { Kind = ContainerKind.Corpse, HasLoadout = loadout,
                    Width = loadout ? bag.Width : 10, Height = loadout ? bag.Height : 6 });
                ecb.AddComponent(corpse, new InventoryVersion());
                ecb.AddBuffer<InventoryItem>(corpse);
                ecb.AddBuffer<ItemAffix>(corpse);
                ecb.AddBuffer<LootGrant>(corpse);
                if (SystemAPI.HasComponent<EnemyTag>(actor))
                {
                    int floor = SystemAPI.HasComponent<FloorResident>(actor) ? SystemAPI.GetComponent<FloorResident>(actor).Floor : 0;
                    ecb.AddComponent(corpse, new LootRoll { Table = recipes.Book.Value.EnemyTable,
                        Seed = LootRoll.SourceSeed(room.Seed, floor, LootSource.Monster, id.ValueRO.Value) });
                }
            }
            if (!ecb.IsEmpty) ecb.Playback(state.EntityManager);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(ItemStage), OrderLast = true), UpdateAfter(typeof(InventoryCommandSystem))]
    [BurstCompile]
    public partial struct DropSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<PendingDrop>();

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // Complete the parcel from the committed stack even if its owner has
            // disconnected. ItemSpawnSystem gives it a number and a collider.
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (drop,items,ground) in SystemAPI.Query<RefRO<PendingDrop>,DynamicBuffer<InventoryItem>>().WithEntityAccess())
            {
                var item = items[0];
                ecb.AddComponent(ground,new ContainerInfo { Kind = ContainerKind.Ground, Width = item.Width, Height = item.Height });
                ecb.AddComponent(ground,new ItemPlacement { Position = drop.ValueRO.Position });
                ecb.AddComponent(ground,new InventoryVersion { Value = 1 });
                ecb.AddBuffer<LootGrant>(ground);
                ecb.RemoveComponent<PendingDrop>(ground);
            }
            ecb.Playback(state.EntityManager);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(InteractionStage), OrderLast = true)]
    public partial struct PickupSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            foreach (var events in SystemAPI.Query<DynamicBuffer<InteractionDone>>())
                for (int i = events.Length - 1; i >= 0; --i)
                {
                    var target = events[i].Target;
                    if (SystemAPI.HasComponent<ContainerInfo>(target) && !SystemAPI.HasComponent<ChestState>(target))
                        events.RemoveAt(i); // InventoryCommandSystem commits eligible pickups after the server reveal.
                }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SpawnStage)), UpdateAfter(typeof(ItemSpawnSystem))]
    [BurstCompile]
    public partial struct NearbyLootSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            using var markers = new NativeList<NearbyLoot>(Allocator.Temp);
            var contents = SystemAPI.GetBufferLookup<InventoryItem>(true);
            foreach (var (info, pos, entity) in SystemAPI.Query<RefRO<ContainerInfo>, RefRO<LocalTransform>>()
                         .WithAll<Interactable>().WithEntityAccess())
            {
                uint model = 0;
                if (info.ValueRO.Kind == ContainerKind.Ground)
                {
                    if (!contents.TryGetBuffer(entity,out var items) || items.IsEmpty) continue;
                    model = items[0].Item;
                }
                markers.Add(new NearbyLoot { Kind = info.ValueRO.Kind, Number = info.ValueRO.Number, GroundModel = model,
                    Position = pos.ValueRO.Position, Open = SystemAPI.HasComponent<ChestState>(entity)
                        && SystemAPI.GetComponent<ChestState>(entity).Open });
            }
            foreach (var (pose, nearby) in SystemAPI.Query<RefRO<LocalTransform>, DynamicBuffer<NearbyLoot>>().WithNone<BotTag>())
            {
                nearby.Clear();
                foreach (var marker in markers)
                    // Static chests must already be present when a long sightline opens.
                    // Only their shell and lid state are public, never the contents.
                    if (marker.Kind == ContainerKind.Chest || math.distancesq(pose.ValueRO.Position, marker.Position) <= 144)
                        nearby.Add(marker);
            }
        }
    }
}
