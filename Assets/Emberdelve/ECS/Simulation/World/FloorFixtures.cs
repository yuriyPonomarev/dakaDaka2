using Emberdelve.Components;
using Emberdelve.Rules;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Emberdelve.Simulation.World
{
    internal static class FloorFixtures
    {
        public static void Seams(EntityCommandBuffer ecb, FloorShapes shapes, ref FloorPlan plan, ref FloorSpec floor)
        {
            int doors = 0;
            for (int i = 0; i < plan.Seams.Length; ++i)
            {
                var s = plan.Seams[i];
                var into = new float3(s.IntoX,0,s.IntoZ);
                if (plan.Message.Passage == i)
                {
                    // Reserve one door bit for both halves of this one-way latch. A
                    // separate probe on the library side keeps the wall itself inert.
                    bool libraryB = floor.Modules[plan.Cells[s.B].Module].Library;
                    var turn = quaternion.LookRotationSafe(libraryB ? into : -into,math.up());
                    var at = new float3(s.X,0,s.Z);
                    int room = libraryB ? s.B : s.A;
                    Put(ecb,PropKind.Passage,doors,room,at,turn,shapes.Passage);
                    var lever = Put(ecb,PropKind.Lever,doors++,room,at + math.rotate(turn,new float3(1.23f,1.21f,-.64f)),turn,shapes.Lever);
                    ecb.AddComponent(lever,new PassageLever { Threshold = at });
                    ecb.AddBuffer<PassageBurn>(lever);
                    continue;
                }
                if (s.Fill == SeamFill.Open) continue;
                bool door = s.Fill == SeamFill.Door;
                var blocker = s.Fill == SeamFill.Rubble ? (s.B >= 0 ? shapes.RubblePair : shapes.Rubble)
                    : (s.B >= 0 ? shapes.WallPair : shapes.Wall);
                Put(ecb,door ? PropKind.Door : PropKind.Wall,door ? doors++ : i,s.A,
                    new float3(s.X,door ? 1.19f : 1.35f,s.Z),
                    quaternion.LookRotationSafe(into,math.up()),door ? shapes.Door : blocker);
            }
            if (floor.Mini) return;
            for (int c = 0; c < 9; ++c)
            for (int side = 0; side < 4; ++side)
            {
                var cell = plan.Cells[c];
                int n = FloorLayoutRules.Neighbor(c,side);
                if (n >= 0 && n < c) continue;
                bool open = (cell.Open & (1 << side)) != 0;
                var rotation = quaternion.RotateY(side*math.PI*.5f);
                var center = new float3(floor.Offset+c%3*floor.Size,4f,floor.Offset+c/3*floor.Size);
                var at = center+math.forward(rotation)*floor.Size*.5f;
                if (!open) Put(ecb,PropKind.Closure,side,c,at,rotation,shapes.Closure);
            }
        }

        public static Entity Put(EntityCommandBuffer ecb, PropKind kind, int index, int room,
            float3 point, quaternion rotation, BlobAssetReference<Collider> shape, VesselMesh vessel = default)
        {
            var e = ecb.CreateEntity();
            ecb.AddComponent(e,new FloorProp { Kind = kind, Index = index, Room = room, Vessel = vessel });
            ecb.AddComponent(e,new PropState());
            ecb.AddComponent(e,LocalTransform.FromPositionRotation(point,rotation));
            ecb.AddComponent(e,new LocalToWorld { Value = float4x4.TRS(point,rotation,new float3(1)) });
            ecb.AddSharedComponent(e,new PhysicsWorldIndex());
            ecb.AddComponent(e,new PhysicsCollider { Value = shape });
            if (kind == PropKind.Door) ecb.AddComponent(e,new DoorLatch());
            if (kind == PropKind.Lamp) ecb.AddComponent(e,new WorldLight());
            if (kind == PropKind.Barrel)
            {
                if ((uint)index >= FloorChanges.Capacity)
                    throw new System.InvalidOperationException("Vessel count exceeds the floor snapshot capacity");
                ecb.AddComponent(e,new Breakable { Remaining = vessel.Sides > 0 ? 8 : 24 });
                ecb.AddBuffer<PropHit>(e);
            }
            if (kind == PropKind.Door || kind == PropKind.Lamp || kind == PropKind.Barrel || kind == PropKind.Lever)
                ecb.AddComponent(e,new Interactable { Reach = 2.6f, HoldTicks = 1 });
            return e;
        }
    }
}
