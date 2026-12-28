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
                bool passage = plan.Message.Passage == i;
                if (s.Fill == SeamFill.Open && !passage) continue;
                bool door = s.Fill == SeamFill.Door && !passage;
                Put(ecb,door ? PropKind.Door : PropKind.Wall,door ? doors++ : i,s.A,
                    new float3(s.X,door ? 1.19f : 2.5f,s.Z),
                    quaternion.LookRotationSafe(new float3(s.IntoX,0,s.IntoZ),math.up()),
                    door ? shapes.Door : shapes.Wall);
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
                var center = new float3(floor.Offset+c%3*floor.Size,2.5f,floor.Offset+c/3*floor.Size);
                var at = center+math.forward(rotation)*floor.Size*.5f;
                if (!open) Put(ecb,PropKind.Closure,side,c,at,rotation,shapes.Closure);
            }
        }

        public static void Put(EntityCommandBuffer ecb, PropKind kind, int index, int room,
            float3 point, quaternion rotation, BlobAssetReference<Collider> shape)
        {
            var e = ecb.CreateEntity();
            ecb.AddComponent(e,new FloorProp { Kind = kind, Index = index, Room = room });
            ecb.AddComponent(e,new PropState());
            ecb.AddComponent(e,LocalTransform.FromPositionRotation(point,rotation));
            ecb.AddComponent(e,new LocalToWorld { Value = float4x4.TRS(point,rotation,new float3(1)) });
            ecb.AddSharedComponent(e,new PhysicsWorldIndex());
            ecb.AddComponent(e,new PhysicsCollider { Value = shape });
            if (kind == PropKind.Door) ecb.AddComponent(e,new DoorLatch());
            if (kind == PropKind.Lamp) ecb.AddComponent(e,new WorldLight());
            if (kind == PropKind.Barrel)
            {
                ecb.AddComponent(e,new Breakable { Remaining = 24 });
                ecb.AddBuffer<PropHit>(e);
            }
            if (kind == PropKind.Door || kind == PropKind.Lamp || kind == PropKind.Barrel)
                ecb.AddComponent(e,new Interactable { Reach = 2.6f, HoldTicks = 1 });
        }
    }
}
