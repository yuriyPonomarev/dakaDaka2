using Emberdelve.Components;
using Emberdelve.Core;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using Emberdelve.Rules;
using Unity.Physics;

namespace Emberdelve.Simulation.Combat
{
    // All poses in a sweep come from the same collision snapshot, including the target rotation.
    public static class CombatTrace
    {
        public static CollisionWorld Snapshot(NetworkTick now, uint delay, bool saved, PhysicsWorldHistorySingleton history,
            ref PhysicsWorld physics, out NetworkTick used)
        {
            used = now;
            if (delay == 0 || !saved || !history.LatestStoredTick.IsValid) return physics.CollisionWorld;
            history.GetCollisionWorldFromTick(now, math.min(delay, SliceRoom.History - 1u), ref physics,
                out var world, out _, out used);
            return world;
        }

        // SwingGeometry.SegmentDistance with float3, keeping the degeneracy and parallel thresholds.
        public static float SegmentDistance(float3 p1, float3 q1, float3 p2, float3 q2, out float3 onFirst)
        {
            float3 d1 = q1 - p1;
            float3 d2 = q2 - p2;
            float3 r = p1 - p2;
            float a = math.dot(d1, d1);
            float e = math.dot(d2, d2);
            float f = math.dot(d2, r);
            const float eps = 1e-9f;
            float s, t;

            if (a <= eps && e <= eps)
            {
                onFirst = p1;
                return math.length(r);
            }

            if (a <= eps)
            {
                s = 0f;
                t = math.saturate(f / e);
            }
            else
            {
                float c = math.dot(d1, r);
                if (e <= eps)
                {
                    t = 0f;
                    s = math.saturate(-c / a);
                }
                else
                {
                    float b = math.dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom > eps ? math.saturate((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f)
                    {
                        t = 0f;
                        s = math.saturate(-c / a);
                    }
                    else if (t > 1f)
                    {
                        t = 1f;
                        s = math.saturate((b - c) / a);
                    }
                }
            }

            onFirst = p1 + d1 * s;
            float3 onSecond = p2 + d2 * t;
            return math.distance(onFirst, onSecond);
        }

        public static bool Better(float depth, HitLocation zone, float best, HitLocation prior) =>
            best < 0 || depth > best + 1e-4f || (math.abs(depth - best) <= 1e-4f && (int)zone < (int)prior);

        public static bool Touch(RigidTransform body, DynamicBuffer<HitVolume> volumes, float3 a, float3 b,
            float radius, out HitLocation zone, out float3 point, out float best)
        {
            best = -1;
            zone = default;
            point = default;
            foreach (var shape in volumes)
            {
                float depth = radius + shape.Radius - SegmentDistance(a, b, math.transform(body, shape.A),
                    math.transform(body, shape.B), out var p);
                if (depth < 0 || !Better(depth, shape.Zone, best, zone)) continue;
                zone = shape.Zone;
                point = p;
                best = depth;
            }
            return best >= 0;
        }

        public static bool ClipWall(CollisionWorld world, float3 a, ref float3 b, float radius)
        {
            var filter = new CollisionFilter { BelongsTo = (uint)CollisionLayers.Projectile,
                CollidesWith = (uint)CollisionLayers.World };
            float3 delta = b - a;
            float length = math.length(delta);
            if (length < 1e-6f || !world.SphereCast(a, radius, delta / length, length, out var hit, filter)) return false;
            b = a + hit.Fraction * delta;
            return true;
        }

        public static void Bodies(CollisionWorld world, float3 a, float3 b, float radius, ref NativeList<int> indices)
        {
            indices.Clear();
            float pad = radius + .55f; // head, arms and shield project beyond the movement capsule
            var bounds = new OverlapAabbInput
            {
                Aabb = new Aabb { Min = math.min(a,b) - pad, Max = math.max(a,b) + pad },
                Filter = new CollisionFilter { BelongsTo = (uint)CollisionLayers.Projectile,
                    CollidesWith = (uint)CollisionLayers.Body }
            };
            world.OverlapAabb(bounds, ref indices);
        }

        public static float ZoneScale(ref CombatProfile kit, float3 a, float3 b, float3 point)
        {
            float t = math.saturate(math.distance(point, a) / math.max(1e-5f, math.distance(b,a)));
            float result = 1, best = -1;
            for (int i = 0; i < kit.Zones.Length; i++)
            {
                float2 z = kit.Zones[i];
                if (z.x >= best && z.x <= t + 1e-6f) { result = z.y; best = z.x; }
            }
            return math.max(.05f, result);
        }

        public static bool SelectGuard(bool enemy, bool bot, in GuardState current, DynamicBuffer<GuardHistory> records,
            NetworkTick now, NetworkTick seen, int delay, out GuardState answer)
        {
            answer = current;
            var tick = now;
            if (CombatMath.UseRecordedGuard(enemy, bot) && seen != now)
            {
                if (!seen.IsValid || records.Length != SliceRoom.History) return false;
                var entry = records[(int)(seen.TickIndexForValidTick % SliceRoom.History)];
                if (entry.Tick != seen) return false;
                answer = entry.State;
                tick = seen;
            }
            return answer.Raised.IsValid && CombatMath.Ready(tick.TicksSince(answer.Raised), delay);
        }

        static bool Clip(float distance, float velocity, ref float lo, ref float hi)
        {
            if (math.abs(velocity) < 1e-8f) return distance <= 0;
            if (velocity > 0) hi = math.min(hi, -distance / velocity);
            else lo = math.max(lo, -distance / velocity);
            return lo <= hi;
        }

        static bool Box(float3 a, float3 d, float3 half)
        {
            float lo = 0, hi = 1;
            for (int i = 0; i < 3; i++)
                if (!Clip(a[i]-half[i], d[i], ref lo, ref hi) || !Clip(-a[i]-half[i], -d[i], ref lo, ref hi)) return false;
            return true;
        }

        public static bool Covered(ref CombatProfile kit, in HitCandidate hit, in GuardState guard)
        {
            var inv = math.inverse(CombatClock.Rotation(guard.Aim));
            var rotation = math.inverse(guard.Bow ? kit.BowRotation : guard.Shield ? kit.ShieldRotation : kit.BladeRotation);
            var center = guard.Bow ? kit.BowCenter : guard.Shield ? kit.ShieldCenter : kit.BladeCenter;
            float3 a = math.rotate(rotation, math.rotate(inv, hit.Start - hit.Defender) - center);
            float3 d = math.rotate(rotation, math.rotate(inv, hit.End - hit.Start));
            float r = hit.Radius;
            if (guard.Bow)
            {
                for (int j = 0; j < kit.BowParts.Length; ++j)
                    if (Box(a - kit.BowParts[j].A, d, kit.BowParts[j].B + r)) return true;
                return false;
            }
            if (!guard.Shield) return Box(a, d, kit.BladeHalf + r);
            float lo = 0, hi = 1;
            if (!Clip(a.z - kit.ShieldHalf.z - r, d.z, ref lo, ref hi) ||
                !Clip(-a.z - kit.ShieldHalf.z - r, -d.z, ref lo, ref hi)) return false;
            for (int j = 0; j < kit.Outline.Length; j++)
            {
                var v = kit.Outline[j];
                var edge = kit.Outline[(j + 1) % kit.Outline.Length] - v;
                var normal = math.normalizesafe(new float2(edge.y, -edge.x));
                if (!Clip(math.dot(normal, a.xy - v) - r, math.dot(normal, d.xy), ref lo, ref hi)) return false;
            }
            return true;
        }
    }
}
