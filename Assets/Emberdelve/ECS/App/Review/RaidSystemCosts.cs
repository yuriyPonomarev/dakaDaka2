#if DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Profiling;

namespace Emberdelve.Review
{
    // Discover the actual systems in each world. The player counter catalogue
    // can omit CPU samples even while normal frame counters are available.
    internal sealed class RaidSystemCosts : IDisposable
    {
        private sealed class Cost
        {
            public string Name;
            public Recorder Recorder;
            public bool WasEnabled;
            public long Nanoseconds, Peak, Calls;
            public int Frames;
        }

        private readonly List<Cost> tracked = new();
        private int frames;

        public void Start(World server, World client)
        {
            Register(server);
            Register(client);
            UnityEngine.Debug.Log($"[RaidSystems] recording {tracked.Count} CPU markers");
        }

        private void Register(World world)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            using var handles = world.Unmanaged.GetAllSystems(Allocator.Temp);
            foreach (var handle in handles)
            {
                var index = world.Unmanaged.GetSystemTypeIndex(handle);
                string type = TypeManager.GetSystemName(index).ToString();
                if (!names.Add(type)) continue;
                string name = world.Name + " " + type;
                var recorder = Recorder.Get(name);
                if (!recorder.isValid) continue;
                tracked.Add(new Cost { Name = name, Recorder = recorder, WasEnabled = recorder.enabled });
                recorder.enabled = true;
            }
            UnityEngine.Debug.Log($"[RaidSystems] {world.Name} systems={names.Count}");
        }

        // Recorder reports the previous completed frame. Skip the warm-up
        // frame and use the exact number of sampled frames as the divisor.
        public void Sample()
        {
            if (++frames == 1) return;
            foreach (var cost in tracked)
            {
                int count = cost.Recorder.sampleBlockCount;
                if (count == 0) continue;
                long elapsed = cost.Recorder.elapsedNanoseconds;
                cost.Frames++;
                cost.Calls += count;
                cost.Nanoseconds += elapsed;
                cost.Peak = Math.Max(cost.Peak, elapsed);
            }
        }

        public void Write(string directory)
        {
            if (frames < 2) return;
            using var output = new StreamWriter(Path.Combine(directory, "systems.csv"));
            output.WriteLine("marker,calls,sampledFrames,msPerFrame,msPerCall,maxFrameMs");
            int recorded = 0;
            foreach (var c in tracked)
            {
                if (c.Calls == 0) continue;
                string label = c.Name.Replace("\"", "\"\"");
                output.WriteLine(FormattableString.Invariant($"\"{label}\",{c.Calls},{c.Frames},{c.Nanoseconds/1e6/(frames-1):F6},{c.Nanoseconds/1e6/c.Calls:F6},{c.Peak/1e6:F6}"));
                recorded++;
            }
            UnityEngine.Debug.Log($"[RaidSystems] recorded={recorded} frames={frames-1}");
        }

        public void Dispose()
        {
            foreach (var c in tracked) c.Recorder.enabled = c.WasEnabled;
            tracked.Clear();
        }
    }
}
#endif
