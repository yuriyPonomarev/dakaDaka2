using Emberdelve.Components;
using Emberdelve.Rules;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using Unity.Physics;

namespace Emberdelve.Simulation.World
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(FloorAssemblyStage), OrderFirst = true)]
    public partial struct FloorPlanSystem : ISystem
    {
        private BlobAssetReference<FloorPlan> allocation;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<FloorCatalog>();
            state.RequireForUpdate<FloorSeed>();
        }

        public void OnUpdate(ref SystemState state)
        {
            var seed = SystemAPI.GetSingleton<FloorSeed>();
            if (allocation.IsCreated)
            {
                if (!SystemAPI.TryGetSingleton<FloorTransit>(out var travel) || !travel.Active ||
                    travel.Destination != allocation.Value.Message.Floor+1) return;
                seed.Floor = travel.Destination;
            }
            var catalog = SystemAPI.GetSingleton<FloorCatalog>();
            if (!FloorPlanCodec.Create(ref catalog.Value.Value, seed, out var next))
            {
                state.Enabled = false;
                throw new System.InvalidOperationException("No valid layout for the selected floor");
            }
            var root = SystemAPI.GetSingletonEntity<FloorCatalog>();
            var old = allocation;
            allocation = next;
            if (old.IsCreated)
            {
                state.EntityManager.CompleteAllTrackedJobs();
                state.EntityManager.SetComponentData(root,new FloorMap { Plan = allocation });
                old.Dispose();
            }
            else state.EntityManager.AddComponentData(root,new FloorMap { Plan = allocation });
        }

        public void OnDestroy(ref SystemState state)
        {
            if (allocation.IsCreated) allocation.Dispose();
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(FloorAssemblyStage))]
    public partial struct FloorBuildSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<FloorMap>();

        private static void Retire(EntityManager em, Entity root, bool server)
        {
            // The party keeps its entities, connection and inventory. All other floor objects expire together.
            using var rooms = em.CreateEntityQuery(typeof(RoomPlacement));
            using var props = em.CreateEntityQuery(typeof(FloorProp));
            em.DestroyEntity(rooms);
            em.DestroyEntity(props);
            if (server)
            {
                using var mobs = em.CreateEntityQuery(typeof(EnemyBrain));
                using var bots = em.CreateEntityQuery(typeof(BotTag));
                // ItemPlacement is removed when a chest, corpse or drop gets
                // its collider. Retire both pending and already placed loot.
                using var loot = em.CreateEntityQuery(typeof(ItemPlacement));
                using var placed = em.CreateEntityQuery(typeof(ContainerInfo),typeof(Interactable));
                em.DestroyEntity(mobs);
                em.DestroyEntity(bots);
                em.DestroyEntity(loot);
                em.DestroyEntity(placed);
                em.RemoveComponent<EnemySpawn>(root);
                em.RemoveComponent<EnemyPostCount>(root);
                if (em.HasBuffer<BotPatrolStop>(root)) em.RemoveComponent<BotPatrolStop>(root);
            }
            em.RemoveComponent<FloorBuilt>(root);
            em.RemoveComponent<SpawnPoint>(root);
            em.RemoveComponent<GateSites>(root);
            em.RemoveComponent<NavGrid>(root);
        }

        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.TryGetSingleton<FloorBuilt>(out var old))
            {
                if (old.Fingerprint == FloorPlanCodec.Fingerprint(SystemAPI.GetSingleton<FloorMap>().Plan.Value.Message)) return;
                Retire(state.EntityManager,SystemAPI.GetSingletonEntity<FloorBuilt>(),state.WorldUnmanaged.IsServer());
            }
            var root = SystemAPI.GetSingletonEntity<FloorMap>();
            var templates = SystemAPI.GetSingletonBuffer<RoomTemplate>(true);
            var catalog = SystemAPI.GetSingleton<FloorCatalog>();
            var map = SystemAPI.GetSingleton<FloorMap>();
            ref var plan = ref map.Plan.Value;
            int number = plan.Message.Floor;
            ref var floor = ref catalog.Value.Value.Floors[number-1];
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            var rooms = new FixedList128Bytes<Entity>();
            // NavGridBuildSystem reserves one extra barrel per cell (indices 0..8).
            int vesselIndex = plan.Cells.Length;
            for (int c = 0; c < plan.Cells.Length; ++c)
            {
                var cell = plan.Cells[c];
                var prefab = templates[floor.FirstTemplate + cell.Module].Prefab;
                var placement = SystemAPI.GetComponent<RoomPlacement>(prefab);
                if (placement.Module != floor.Modules[cell.Module].Id || placement.Floor != number)
                    throw new System.InvalidOperationException("Room template mismatch");
                var instance = ecb.Instantiate(prefab);
                rooms.Add(instance);
                if (SystemAPI.HasComponent<RoomTerrain>(prefab))
                {
                    var terrain = SystemAPI.GetComponent<RoomTerrain>(prefab);
                    ecb.AddSharedComponent(instance,new PhysicsWorldIndex());
                    ecb.AddComponent(instance,new PhysicsCollider { Value = terrain.Solid });
                }
                placement.Cell = c;
                placement.Choice = cell;
                var position = new float3(floor.Offset + c%3 * floor.Size, 0, floor.Offset + c/3 * floor.Size);
                var rotation = quaternion.RotateY(cell.Turns * math.PI * .5f);
                // Iterate in plan order on both peers, independent of chunk order.
                if (SystemAPI.HasBuffer<VesselTemplate>(prefab))
                {
                    foreach (var vessel in SystemAPI.GetBufferLookup<VesselTemplate>(true)[prefab])
                        FloorFixtures.Put(ecb,PropKind.Barrel,vesselIndex++,c,
                            position + math.rotate(rotation,vessel.Position),math.mul(rotation,vessel.Rotation),
                            vessel.Shape,vessel.Mesh);
                    ecb.RemoveComponent<VesselTemplate>(instance);
                }
                ecb.SetComponent(instance,placement);
                ecb.SetComponent(instance,LocalTransform.FromPositionRotation(position,rotation));
                ecb.SetComponent(instance,new LocalToWorld { Value = float4x4.TRS(position,rotation,new float3(1)) });
            }
            for (int c = 0; c < rooms.Length; ++c)
            {
                var links = ecb.SetBuffer<RoomLink>(rooms[c]);
                for (int d = 0; d < 4; ++d)
                    if ((plan.Cells[c].Open & (1 << d)) != 0)
                        links.Add(new RoomLink { Side = d, Other = rooms[FloorLayoutRules.Neighbor(c,d)] });
            }
            if (SystemAPI.TryGetSingleton<FloorShapes>(out var shapes))
                FloorFixtures.Seams(ecb,shapes,ref plan,ref floor);
            // Publish readiness last. Failed validation above leaves the world untouched.
            ecb.AddComponent(root,new FloorBuilt { Fingerprint = FloorPlanCodec.Fingerprint(plan.Message) });
            ecb.Playback(state.EntityManager);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(FloorAssemblyStage), OrderLast = true)]
    public partial struct FloorReadySystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<FloorBuilt>();
            state.RequireForUpdate<SliceControl>();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.HasSingleton<FloorShapes>() && !SystemAPI.HasSingleton<NavGrid>()) return;
            var choices = SystemAPI.GetSingletonBuffer<RoomLoadout>(true);
            var controls = SystemAPI.GetSingleton<SliceControl>();
            int preset = controls.Preset;
            if ((uint)preset >= (uint)choices.Length) preset = 0;
            uint id = SystemAPI.GetComponent<ClassRef>(choices[preset].Prefab).Id;
            var plan = SystemAPI.GetSingleton<FloorMap>().Plan.Value.Message;
            var built = SystemAPI.GetSingleton<FloorBuilt>();
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (_, connection) in SystemAPI.Query<RefRO<NetworkId>>()
                         .WithNone<NetworkStreamRequestDisconnect>().WithEntityAccess())
            {
                if (SystemAPI.HasComponent<FloorPlanSent>(connection) &&
                    SystemAPI.GetComponent<FloorPlanSent>(connection).Fingerprint == built.Fingerprint) continue;
                ecb.AddComponent(connection,new FloorPlanSent { Fingerprint = built.Fingerprint });
                var rpc = ecb.CreateEntity();
                ecb.AddComponent(rpc,new FloorAdmissionRpc { Version = SliceRoom.Protocol, Preset = preset, ClassId = id, Skills = controls.Skills,
                    Floor = plan.Floor, Seed = plan.Seed, Fingerprint = built.Fingerprint });
                ecb.AddComponent(rpc,new SendRpcCommandRequest { TargetConnection = connection });
                if (!SystemAPI.HasComponent<NetworkStreamInGame>(connection)) ecb.AddComponent<NetworkStreamInGame>(connection);
            }
            if (!ecb.IsEmpty) ecb.Playback(state.EntityManager);
        }
    }
}
