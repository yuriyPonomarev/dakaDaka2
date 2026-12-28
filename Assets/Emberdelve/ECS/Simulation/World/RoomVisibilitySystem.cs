using Unity.Burst;
using Emberdelve.Components;
using Unity.Entities;
using Unity.NetCode;
using Unity.Transforms;

namespace Emberdelve.Simulation.World
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup),OrderLast = true)]
    [BurstCompile]
    public partial struct RoomVisibilitySystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<NavGrid>();
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var grid = SystemAPI.GetSingleton<NavGrid>();
            int current = 0;
            foreach (var pose in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<GhostOwnerIsLocal,PartyMember>())
            {
                int cell = grid.Index(pose.ValueRO.Position);
                if (cell >= 0) current = grid.Room(cell);
            }
            int visible = 1 << current;
            foreach (var (room,links) in SystemAPI.Query<RefRO<RoomPlacement>,DynamicBuffer<RoomLink>>())
                if (room.ValueRO.Cell == current)
                    foreach (var link in links) visible |= 1 << SystemAPI.GetComponent<RoomPlacement>(link.Other).Cell;
            foreach (var (room,flag) in SystemAPI.Query<RefRO<RoomPlacement>,EnabledRefRW<RoomVisibility>>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
                flag.ValueRW = (visible & (1 << room.ValueRO.Cell)) != 0;
        }
    }
}
