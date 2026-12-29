using Unity.Burst;
using Emberdelve.Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace Emberdelve.Simulation.World
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(InteractionStage))]
    [BurstCompile]
    public partial struct DoorSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            foreach (var (events,user) in SystemAPI.Query<DynamicBuffer<InteractionDone>>().WithEntityAccess())
            for (int i = events.Length-1; i >= 0; --i)
            {
                var target = events[i].Target;
                if (SystemAPI.HasComponent<PassageLever>(target))
                {
                    events.RemoveAt(i);
                    if (SystemAPI.HasComponent<BotBrain>(user)) continue;
                    var lever = SystemAPI.GetComponent<PassageLever>(target);
                    lever.Open = true;
                    SystemAPI.SetComponent(target,lever);
                    continue;
                }
                if (!SystemAPI.HasComponent<DoorLatch>(target)) continue;
                var latch = SystemAPI.GetComponent<DoorLatch>(target);
                events.RemoveAt(i);
                if (latch.Open)
                {
                    // Bots request "open". Two requests in one tick must not re-latch it.
                    if (SystemAPI.HasComponent<BotBrain>(user)) continue;
                    bool occupied = false;
                    var door = SystemAPI.GetComponent<LocalTransform>(target);
                    foreach (var actor in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<PlayerIdentity>())
                    {
                        var local = math.abs(door.InverseTransformPoint(actor.ValueRO.Position));
                        if (local.x < 1.27f && local.z < .46f && local.y < 2) { occupied = true; break; }
                    }
                    if (occupied) continue;
                }
                latch.Open = !latch.Open;
                SystemAPI.SetComponent(target,latch);
            }
            // Once raised, the stone never closes. Crossing the hot threshold deals
            // the same 12 damage per target every 1.5 seconds as the crypt seal.
            foreach (var (lever,frame,burns) in SystemAPI.Query<RefRO<PassageLever>,RefRO<LocalTransform>,DynamicBuffer<PassageBurn>>())
            {
                if (!lever.ValueRO.Open || (SystemAPI.TryGetSingleton<FloorTransit>(out var travel) && travel.Active)) continue;
                var now = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
                for (int i = burns.Length-1; i >= 0; --i)
                    if (!burns[i].Until.IsNewerThan(now)) burns.RemoveAtSwapBack(i);
                foreach (var (pose,hp,damage,actor) in SystemAPI.Query<RefRO<LocalTransform>,RefRO<Health>,
                             DynamicBuffer<DamageEvent>>().WithAll<PartyMember>().WithEntityAccess())
                {
                    if (hp.ValueRO.Value <= 0) continue;
                    var feet = pose.ValueRO.Position;
                    var local = math.rotate(math.inverse(frame.ValueRO.Rotation),feet-lever.ValueRO.Threshold);
                    if (math.abs(local.x) > .99f || math.abs(local.z) > .43f || local.y < -.16f || local.y > .22f) continue;
                    bool cooling = false;
                    for (int i = 0; i < burns.Length; ++i)
                        if (burns[i].Actor == actor) { cooling = true; break; }
                    if (cooling) continue;
                    var until = now;
                    until.Add(SliceRoom.Hz*3/2);
                    burns.Add(new PassageBurn { Actor = actor, Until = until });
                    damage.Add(new DamageEvent { Tick = now, Amount = 12f, Point = feet });
                }
            }

            // A patrol may push open the next door on its path, never a wall or a hidden passage.
            foreach (var (door,pose) in SystemAPI.Query<RefRW<DoorLatch>,RefRO<LocalTransform>>())
            {
                if (door.ValueRO.Open) continue;
                foreach (var (enemy,steer) in SystemAPI.Query<RefRO<LocalTransform>,RefRO<Steering>>().WithAll<EnemyBrain>())
                {
                    var local = pose.ValueRO.InverseTransformPoint(enemy.ValueRO.Position);
                    if (math.abs(local.x) < 1 && math.abs(local.z) < 1.1f &&
                        local.z*math.dot(steer.ValueRO.Direction,math.forward(pose.ValueRO.Rotation)) < 0)
                    {
                        door.ValueRW.Open = true;
                        break;
                    }
                }
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(InteractionStage))]
    [BurstCompile]
    public partial struct WorldLightSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            foreach (var events in SystemAPI.Query<DynamicBuffer<InteractionDone>>())
            for (int i = events.Length-1; i >= 0; --i)
            {
                var target = events[i].Target;
                if (!SystemAPI.HasComponent<WorldLight>(target)) continue;
                bool dark = SystemAPI.GetComponent<WorldLight>(target).Dark;
                SystemAPI.SetComponent(target,new WorldLight { Dark = !dark });
                events.RemoveAt(i);
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(DamageStage))]
    [BurstCompile]
    public partial struct BreakableSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            foreach (var (barrel,hits) in SystemAPI.Query<RefRW<Breakable>,DynamicBuffer<PropHit>>())
            {
                if (hits.IsEmpty) continue;
                foreach (var hit in hits)
                    if (hit.Amount > 0 && math.isfinite(hit.Amount))
                        barrel.ValueRW.Remaining = math.max(0,barrel.ValueRO.Remaining-hit.Amount);
                hits.Clear();
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(InteractionStage),OrderLast = true)]
    [BurstCompile]
    public partial struct FloorChangesSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<NavGrid>();
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var snapshot = new FloorChanges { Layout = SystemAPI.GetSingleton<FloorBuilt>().Fingerprint };
            foreach (var (prop,latch) in SystemAPI.Query<RefRO<FloorProp>,RefRO<DoorLatch>>())
                if (latch.ValueRO.Open) snapshot.Doors |= 1ul << prop.ValueRO.Index;
            foreach (var (prop,lever) in SystemAPI.Query<RefRO<FloorProp>,RefRO<PassageLever>>())
                if (lever.ValueRO.Open) snapshot.Doors |= 1ul << prop.ValueRO.Index;
            foreach (var (prop,light) in SystemAPI.Query<RefRO<FloorProp>,RefRO<WorldLight>>())
                if (light.ValueRO.Dark) snapshot.Dark |= 1u << prop.ValueRO.Index;
            foreach (var (prop,barrel) in SystemAPI.Query<RefRO<FloorProp>,RefRO<Breakable>>())
                if (barrel.ValueRO.Remaining <= 0) snapshot.MarkBroken(prop.ValueRO.Index);
            foreach (var changes in SystemAPI.Query<RefRW<FloorChanges>>())
                changes.ValueRW = snapshot;
        }
    }
}
