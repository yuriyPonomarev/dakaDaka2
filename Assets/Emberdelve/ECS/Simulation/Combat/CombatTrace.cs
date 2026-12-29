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
        // Match WeaponContactPath.Segment: interpolate within a take, then between adjacent pitches.
        public static void Edge(ref SwingStep step, int index, float pitch, out float3 a, out float3 b)
        {
            int stride = step.AimStride;
            if (stride == 0 || pitch == 0f)
            {
                a = step.Path[index].A;
                b = step.Path[index].B;
                return;
            }
            int rows = step.AimGrid.Length / stride;
            float p = math.clamp(pitch / step.PitchStep + rows / 2, 0f, rows - 1f);
            int row = math.min((int)p, rows - 2);
            float t = index / (float)(step.Path.Length - 1) * (stride - 1);
            int frame = math.min((int)t, stride - 2);
            int i = row * stride + frame, j = i + stride;
            var lo = step.AimGrid[i];
            var nextLo = step.AimGrid[i + 1];
            var hi = step.AimGrid[j];
            var nextHi = step.AimGrid[j + 1];
            a = math.lerp(math.lerp(lo.A, nextLo.A, t - frame), math.lerp(hi.A, nextHi.A, t - frame), p - row);
            b = math.lerp(math.lerp(lo.B, nextLo.B, t - frame), math.lerp(hi.B, nextHi.B, t - frame), p - row);
        }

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

        // Use the posture from the same tick as the collision snapshot, even with no guard raised.
        public static bool Crouched(bool current, DynamicBuffer<GuardHistory> records, NetworkTick now, NetworkTick seen)
        {
            if (seen == now || !seen.IsValid || records.Length != SliceRoom.History) return current;
            var entry = records[(int)(seen.TickIndexForValidTick % SliceRoom.History)];
            return entry.Tick == seen ? entry.Crouched : current;
        }

        public static bool Touch(RigidTransform body, DynamicBuffer<HitVolume> volumes, float3 a, float3 b,
            float radius, out HitLocation zone, out float3 point, out float best, float crouchEye = 0f)
        {
            best = -1;
            zone = default;
            point = default;
            foreach (var shape in volumes)
            {
                float3 lo = shape.A, hi = shape.B;
                if (crouchEye > 0f && shape.Zone != HitLocation.Feet)
                {
                    // In the crouch pose the head joint sits just below the eyes. Bend the
                    // remaining volumes between the planted feet and the lowered shoulders.
                    const float ankle = .25f, shoulder = 1.45f, eyeToShoulder = .21f;
                    if (shape.Zone == HitLocation.Head)
                        lo.y = hi.y = crouchEye - .05f;
                    else
                    {
                        float scale = (crouchEye - eyeToShoulder - ankle) / (shoulder - ankle);
                        lo.y = ankle + (lo.y - ankle) * scale;
                        hi.y = ankle + (hi.y - ankle) * scale;
                    }
                }
                float depth = radius + shape.Radius - SegmentDistance(a, b, math.transform(body, lo),
                    math.transform(body, hi), out var p);
                if (depth < 0 || !Better(depth, shape.Zone, best, zone)) continue;
                zone = shape.Zone;
                point = p;
                best = depth;
            }
            return best >= 0;
        }

        public static bool ClipWall(CollisionWorld world, float3 a, ref float3 b, float radius, out Entity obstacle)
        {
            var filter = new CollisionFilter { BelongsTo = (uint)CollisionLayers.Projectile,
                CollidesWith = (uint)CollisionLayers.World };
            obstacle = Entity.Null;
            float3 delta = b - a;
            float length = math.length(delta);
            if (length < 1e-6f || !world.SphereCast(a, radius, delta / length, length, out var hit, filter)) return false;
            obstacle = hit.Entity;
            b = a + hit.Fraction * delta;
            return true;
        }

        public static void Bodies(CollisionWorld world, float3 a, float3 b, float radius, ref NativeList<int> indices, bool meleeGuard = false)
        {
            indices.Clear();
            // The raised two-handed blade extends beyond the movement capsule.
            float pad = radius + (meleeGuard ? 1.55f : .55f);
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

        // GuardBladeBox.TrySweep uses rounded corners. An expanded AABB is only a broad phase.
        static bool Box(float3 a, float3 d, float3 half, float radius, out float fraction)
        {
            fraction = 0;
            float lo = 0, hi = 1;
            for (int i = 0; i < 3; i++)
                if (!Clip(a[i]-half[i]-radius, d[i], ref lo, ref hi) ||
                    !Clip(-a[i]-half[i]-radius, -d[i], ref lo, ref hi)) return false;
            float Distance(float t) => math.lengthsq(math.max(math.abs(a + d * t) - half, 0));
            float limit = radius * radius;
            if (Distance(0) <= limit) return true;
            for (int i = 0; i < 36; ++i)
            {
                float left = lo + (hi-lo)/3, right = hi - (hi-lo)/3;
                if (Distance(left) <= Distance(right)) hi = right;
                else lo = left;
            }
            hi = (lo + hi) * .5f;
            if (Distance(hi) > limit) return false;
            lo = 0;
            for (int i = 0; i < 36; ++i)
            {
                float mid = (lo + hi) * .5f;
                if (Distance(mid) <= limit) hi = mid;
                else lo = mid;
            }
            fraction = hi;
            return true;
        }

        static float ShieldDistance(ref CombatProfile kit, float3 point)
        {
            bool inside = true;
            float nearest = float.PositiveInfinity;
            for (int j = 0; j < kit.Outline.Length; ++j)
            {
                float2 start = kit.Outline[j], edge = kit.Outline[(j + 1) % kit.Outline.Length] - start;
                float2 offset = point.xy - start;
                if (edge.x * offset.y - edge.y * offset.x < 0) inside = false;
                float t = math.saturate(math.dot(offset, edge) / math.lengthsq(edge));
                nearest = math.min(nearest, math.lengthsq(offset - edge * t));
            }
            float z = math.max(0, math.abs(point.z) - kit.ShieldHalf.z);
            return (inside ? 0 : nearest) + z*z;
        }

        public static bool Covered(ref CombatProfile kit, in HitCandidate hit, in GuardState guard, out bool parry) =>
            Covered(ref kit, hit, guard, out parry, out _);

        public static bool Covered(ref CombatProfile kit, in HitCandidate hit, in GuardState guard,
            out bool parry, out float fraction)
        {
            parry = false;
            fraction = float.PositiveInfinity;
            if (math.distancesq(hit.Start, hit.End) < 1e-10f) return false;
            var inv = math.inverse(CombatClock.Rotation(guard.Aim));
            var rotation = math.inverse(guard.Bow ? kit.BowRotation : guard.Shield ? kit.ShieldRotation : kit.BladeRotation);
            var center = guard.Bow ? kit.BowCenter : guard.Shield ? kit.ShieldCenter : kit.BladeCenter;
            float3 a = math.rotate(rotation, math.rotate(inv, hit.Start - hit.Defender) - center);
            float3 d = math.rotate(rotation, math.rotate(inv, hit.End - hit.Start));
            float r = hit.Radius;
            if (guard.Bow)
            {
                for (int j = 0; j < kit.BowParts.Length; ++j)
                    if (Box(a - kit.BowParts[j].A, d, kit.BowParts[j].B, r, out float t))
                        fraction = math.min(fraction, t);
                return fraction <= 1;
            }
            if (!guard.Shield)
            {
                if (!Box(a, d, kit.BladeHalf, r, out fraction)) return false;
                float along = .5f + (a.z + d.z * fraction) / (2 * kit.BladeHalf.z);
                var region = kit.ParryRegion;
                parry = (region.x == 0 && region.y == 1) ||
                    (region.x < region.y && along >= region.x && along <= region.y);
                return true;
            }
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
            // The plane tests leave false positives where two edges meet.
            float rr = r*r + 1e-10f;
            if (ShieldDistance(ref kit, a + d * lo) <= rr) { fraction = lo; return true; }
            float first = lo;
            if (ShieldDistance(ref kit, a + d * hi) > rr)
            {
                for (int j = 0; j < 28; ++j)
                {
                    float left = lo + (hi-lo)/3, right = hi - (hi-lo)/3;
                    if (ShieldDistance(ref kit, a + d * left) <= ShieldDistance(ref kit, a + d * right)) hi = right;
                    else lo = left;
                }
                hi = (lo + hi) * .5f;
                if (ShieldDistance(ref kit, a + d * hi) > rr) return false;
            }
            for (int j = 0; j < 24; ++j)
            {
                float mid = (first + hi) * .5f;
                if (ShieldDistance(ref kit, a + d * mid) <= rr) hi = mid;
                else first = mid;
            }
            fraction = hi;
            return true;
        }
    }
}
