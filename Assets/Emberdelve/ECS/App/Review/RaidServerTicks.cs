#if (DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE) && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Emberdelve.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;
using UnityEngine.LowLevel;

namespace Emberdelve.Review
{
    // Observe the existing server delegate, including its NetCode rate manager.
    // A catch-up frame is ONE measurement for the batch, never an average per tick.
    internal sealed class RaidServerTicks : IDisposable
    {
        private readonly World world;
        private readonly EntityQuery network, bots, mobs;
        private readonly List<Row> rows = new(4096);
        private readonly string path;
        private double start;
        private NetworkTick last;

        private struct Row
        {
            public int Frame, Steps, Bots, Mobs;
            public uint Tick;
            public double Ms, WithHealthMs;
        }

        public RaidServerTicks(World server, string folder)
        {
            world = server;
            path = Path.Combine(folder, "server.csv");
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            var groups = loop.subSystemList;
            bool found = false;
            for (int i = 0; i < groups.Length; ++i)
            {
                var entries = groups[i].subSystemList;
                if (entries == null) continue;
                int at = Array.FindIndex(entries, e => e.type == typeof(SimulationSystemGroup) &&
                    ScriptBehaviourUpdateOrder.IsWorldInPlayerLoop(server, e));
                if (at < 0) continue;
                var list = new List<PlayerLoopSystem>(entries);
                list.Insert(at, new PlayerLoopSystem { type = typeof(RaidServerTicks), updateDelegate = Begin });
                list.Insert(at+2, new PlayerLoopSystem { type = typeof(RaidServerTicks), updateDelegate = End });
                groups[i].subSystemList = list.ToArray();
                found = true;
                break;
            }
            if (!found) throw new InvalidOperationException("Server simulation missing from player loop");
            var em = server.EntityManager;
            network = em.CreateEntityQuery(typeof(NetworkTime));
            bots = em.CreateEntityQuery(ComponentType.ReadOnly<BotBrain>(), ComponentType.ReadOnly<Health>());
            mobs = em.CreateEntityQuery(ComponentType.ReadOnly<Emberdelve.Components.EnemyBrain>(), ComponentType.ReadOnly<Health>());
            last = network.GetSingleton<NetworkTime>().ServerTick;
            PlayerLoop.SetPlayerLoop(loop);
        }

        private void Begin() => start = Time.realtimeSinceStartupAsDouble;

        private static int Living(EntityQuery group)
        {
            using var hp = group.ToComponentDataArray<Health>(Allocator.Temp);
            int count = 0;
            foreach (var actor in hp) if (actor.Value > 0) ++count;
            return count;
        }

        private void End()
        {
            double elapsed = Time.realtimeSinceStartupAsDouble - start;
            if (start == 0 || !world.IsCreated || !network.TryGetSingleton<NetworkTime>(out var time)) return;
            var tick = time.ServerTick;
            if (!tick.IsValid || tick == last) return;
            var row = new Row {
                Frame = Time.frameCount, Tick = tick.TickIndexForValidTick, Steps = last.IsValid ? tick.TicksSince(last) : 0,
                Ms = elapsed * 1000, Bots = Living(bots), Mobs = Living(mobs)
            };
            row.WithHealthMs = (Time.realtimeSinceStartupAsDouble - start) * 1000;
            rows.Add(row);
            last = tick;
        }

        public void Dispose()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            var groups = loop.subSystemList;
            for (int i = 0; i < groups.Length; ++i)
            {
                var entries = groups[i].subSystemList;
                if (entries == null || !Array.Exists(entries, e => e.type == typeof(RaidServerTicks))) continue;
                groups[i].subSystemList = Array.FindAll(entries, e => e.type != typeof(RaidServerTicks));
            }
            PlayerLoop.SetPlayerLoop(loop);
            if (world.IsCreated)
            {
                network.Dispose();
                bots.Dispose();
                mobs.Dispose();
            }
            using var file = new StreamWriter(path);
            file.WriteLine("frame,tick,steps,aliveBots,aliveMobs,groupMs,includingHealthReadMs");
            foreach (var r in rows)
                file.WriteLine(FormattableString.Invariant($"{r.Frame},{r.Tick},{r.Steps},{r.Bots},{r.Mobs},{r.Ms:F6},{r.WithHealthMs:F6}"));
        }
    }
}
#endif
