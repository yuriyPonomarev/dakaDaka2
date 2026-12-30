#if (DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE) && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Emberdelve.Review
{
    // Diagnostic only. Keep the same player, camera, inputs, lights, particles and simulation.
    // Omit just the modular shell and its detail batches for a subset of offscreen renders.
    internal sealed class RaidRoomSample
    {
        private const int FramesPerBlock = 40;
        private readonly List<MeshRenderer> surfaces = new();
        private string output;

        internal void Bind(string folder)
        {
            output = Path.Combine(folder, "room-cost.csv");
            foreach (var renderer in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!renderer.enabled || !renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                if (filter.sharedMesh.name.StartsWith("CryptMiniMap_", StringComparison.Ordinal) &&
                    (renderer.name == "Architecture" || renderer.transform.parent && renderer.transform.parent.name == "Architecture"))
                    surfaces.Add(renderer);
            }
            if (surfaces.Count == 0) throw new InvalidOperationException("No modular floor geometry.");
            Debug.Log($"[RaidRoomSample] renderers={surfaces.Count}. Exclude this diagnostic capture from gameplay FPS.");
        }

        // ABBA evens out gradual changes in background load. Drop the first few frames
        // of each block in analysis to allow pipelined graphics counters to catch up.
        private static bool Omit(int i) => (i / FramesPerBlock % 4) is 1 or 2;

        internal void Render(Camera camera, int i)
        {
            if (!Omit(i))
            {
                camera.Render();
                return;
            }

            try
            {
                foreach (var renderer in surfaces) renderer.enabled = false;
                camera.Render();
            }
            finally
            {
                foreach (var renderer in surfaces) if (renderer) renderer.enabled = true;
            }
        }

        internal void Finish(int frames)
        {
            using var file = new StreamWriter(output);
            file.WriteLine("index,block,frameInBlock,omitted");
            for (int i = 0; i < frames; ++i)
                file.WriteLine($"{i},{i / FramesPerBlock},{i % FramesPerBlock},{Omit(i)}");
        }
    }
}
#endif
