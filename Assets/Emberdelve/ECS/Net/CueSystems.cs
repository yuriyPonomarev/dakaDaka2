using System;
using Emberdelve.Components;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;

namespace Emberdelve.Net
{
    internal static class CueClock
    {
        public static bool Expired(NetworkTick now, NetworkTick tick, int rate) =>
            !tick.IsValid || (now.IsValid && now.TicksSince(tick) > rate);
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.LocalSimulation)]
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderLast = true)]
    // GhostSendSystem runs after this barrier on the server. Local worlds also have the barrier.
    [UpdateBefore(typeof(EndSimulationEntityCommandBufferSystem))]
    [BurstCompile]
    public partial struct CueTrimSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var now = LocalCues.LocalTick(SystemAPI.Time.ElapsedTime);
            int rate = LocalCues.TicksPerSecond;
            if (state.WorldUnmanaged.IsServer())
            {
                if (!SystemAPI.TryGetSingleton<NetworkTime>(out var time) || !time.ServerTick.IsValid) return;
                now = time.ServerTick;
                SystemAPI.TryGetSingleton<ClientServerTickRate>(out var settings);
                settings.ResolveDefaults();
                rate = settings.SimulationTickRate;
            }
            foreach (var events in SystemAPI.Query<DynamicBuffer<CueEvent>>())
                Trim(events, now, rate);
        }

        // Stable compaction also handles out-of-order inserts.
        public static void Trim(DynamicBuffer<CueEvent> events, NetworkTick now, int rate)
        {
            int kept = 0;
            for (int i = 0; i < events.Length; i++)
            {
                var cue = events[i];
                if (CueClock.Expired(now, cue.Tick, rate)) continue;
                if (kept != i) events[kept] = cue;
                kept++;
            }
            events.Length = kept;
        }
    }

    // A snapshot can repeat, lose, then restore a prefix. Keep the high-water count for
    // each identity through its whole window, independently of other, later ticks.
    internal struct CueIdentity : IEquatable<CueIdentity>
    {
        public CueKind Type;
        public NetworkTick Tick;
        public int Source;
        public bool Equals(CueIdentity other) => Type == other.Type && Tick == other.Tick && Source == other.Source;
        public override int GetHashCode() => unchecked(((int)Type * 397 ^ Source) * 397 ^ (int)Tick.SerializedData);
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation | WorldSystemFilterFlags.LocalSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup), OrderFirst = true)]
    [BurstCompile]
    public partial struct CueCollectSystem : ISystem
    {
        private struct Counts { public int Played, Seen; }
        private NativeHashMap<CueIdentity, Counts> _history;
        private NativeList<CueIdentity> _keys;
        private Entity _output;

        public void OnCreate(ref SystemState state)
        {
            _history = new NativeHashMap<CueIdentity, Counts>(64, Allocator.Persistent);
            _keys = new NativeList<CueIdentity>(64, Allocator.Persistent);
            _output = state.EntityManager.CreateEntity();
            state.EntityManager.AddBuffer<FreshCue>(_output);
        }

        public void OnDestroy(ref SystemState state)
        {
            _history.Dispose();
            _keys.Dispose();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var output = SystemAPI.GetBuffer<FreshCue>(_output);
            output.Clear();
            var now = LocalCues.LocalTick(SystemAPI.Time.ElapsedTime);
            int rate = LocalCues.TicksPerSecond;
            if (state.WorldUnmanaged.IsClient())
            {
                if (!SystemAPI.TryGetSingleton<NetworkTime>(out var time) || !time.ServerTick.IsValid) return;
                now = time.ServerTick;
                SystemAPI.TryGetSingleton<ClientServerTickRate>(out var settings);
                settings.ResolveDefaults();
                rate = settings.SimulationTickRate;
            }

            for (int i = _keys.Length - 1; i >= 0; --i)
            {
                var key = _keys[i];
                if (CueClock.Expired(now, key.Tick, rate))
                {
                    _history.Remove(key);
                    _keys.RemoveAtSwapBack(i);
                    continue;
                }
                var counts = _history[key];
                counts.Seen = 0;
                _history[key] = counts;
            }

            foreach (var (events, owner) in SystemAPI.Query<DynamicBuffer<CueEvent>>().WithEntityAccess())
            {
                for (int i = 0; i < events.Length; ++i)
                {
                    var cue = events[i];
                    if (CueClock.Expired(now, cue.Tick, rate)) continue;
                    var key = new CueIdentity { Type = cue.Type, Tick = cue.Tick, Source = cue.Source };
                    if (!_history.TryGetValue(key, out var counts)) _keys.Add(key);
                    if (++counts.Seen > counts.Played)
                    {
                        counts.Played = counts.Seen;
                        output.Add(new FreshCue { Value = cue, Owner = owner });
                    }
                    _history[key] = counts;
                }
            }
        }
    }
}
