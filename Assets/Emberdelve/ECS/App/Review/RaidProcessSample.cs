#if (DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE) && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Emberdelve.App;
using Emberdelve.Components;
using Unity.Entities;
using Unity.NetCode;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using ConnectionState = Emberdelve.Components.ConnectionState;

namespace Emberdelve.Review
{
    // One world per process. The harness releases the barrier only once the owner
    // sees the same running raid as the dedicated server.
    [DefaultExecutionOrder(31000)]
    internal sealed class RaidProcessSample : MonoBehaviour
    {
        private struct Row
        {
            public int Frame;
            public long Main, All;
            public ulong Stamp;
            public double Gpu;
        }

        private readonly Row[] frames = new Row[8192];
        private readonly FrameTiming[] timing = new FrameTiming[1];
        private readonly string[] memory = new string[13];
        private ProfilerRecorder allocated;
        private string folder, go;
        private bool server, ready, mainValid, saved;
        private EntityQuery network, player;
        private World world;
        private RenderTexture target;
        private Camera view;
        private long baseline;
        private int count, samples, renders;
        private double start, nextPoll, deadline;
        private NetworkTick raid;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Arm()
        {
            var args = Environment.GetCommandLineArgs();
            if (!args.Contains("-ember-sample-pair")) return;
            bool dedicated = args.Contains("-ember-ecs-server");
            int endpoint = Array.IndexOf(args, dedicated ? "-ember-ecs-server" : "-ember-ecs-client") + 1;
            int path = Array.IndexOf(args, "--ember-profile-dir") + 1;
            if (!Application.isBatchMode || !args.Contains("-disableaudio") || args.Contains("-ember-sample-raid") ||
                args.Count(a => a == "-ember-ecs-server" || a == "-ember-ecs-host" || a == "-ember-ecs-client") != 1 ||
                dedicated != (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) ||
                endpoint == 0 || endpoint >= args.Length || !args[endpoint].StartsWith("127.0.0.1:", StringComparison.Ordinal) ||
                !ushort.TryParse(args[endpoint].Substring(10), out ushort port) || port == 0 ||
                path == 0 || path >= args.Length || args.Count(a => a == "--ember-profile-dir") != 1 ||
                !Path.IsPathRooted(args[path]) || !Directory.Exists(args[path]) || Directory.EnumerateFileSystemEntries(args[path]).Any())
            {
                Debug.LogError("[RaidPair] Expected a silent isolated loopback pair");
                Application.Quit(2);
                return;
            }
            var owner = new GameObject("Raid process sample");
            DontDestroyOnLoad(owner);
            var sample = owner.AddComponent<RaidProcessSample>();
            sample.folder = args[path];
            sample.go = Path.Combine(sample.folder, "start");
            sample.server = dedicated;
            sample.deadline = Time.realtimeSinceStartupAsDouble + 100;
        }

        private void Bind(SliceLauncher game)
        {
            if (game.Launch.Mode != (server ? LaunchMode.Dedicated : LaunchMode.Client) ||
                (game.Server != null) != server || (game.PresentedClient != null) == server)
                throw new InvalidOperationException("Unexpected world composition");
            if (server) Application.targetFrameRate = 120;
            world = server ? game.Server : game.PresentedClient;
            var em = world.EntityManager;
            network = em.CreateEntityQuery(typeof(NetworkTime));
            player = server ? em.CreateEntityQuery(typeof(NetworkStreamInGame), typeof(ConnectionState)) :
                em.CreateEntityQuery(typeof(GhostOwnerIsLocal), typeof(RaidSnapshot));
            if (!server)
            {
                view = game.Camera;
                target = new RenderTexture(1920,1080,24,RenderTextureFormat.ARGB32);
                view.targetTexture = target;
                RenderPipelineManager.endCameraRendering += Count;
            }
            allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            long before = GC.GetAllocatedBytesForCurrentThread();
            var probe = new byte[4096];
            mainValid = GC.GetAllocatedBytesForCurrentThread() - before >= probe.Length;
            GC.KeepAlive(probe);
            Debug.Log($"[RaidPair] role={game.Launch.Mode} seed={game.Launch.Seed} device={SystemInfo.graphicsDeviceType} main={mainValid} recorder={allocated.Valid}");
            File.WriteAllText(Path.Combine(folder, "bound"), game.Launch.Mode.ToString());
        }

        private void Count(ScriptableRenderContext context, Camera camera)
        {
            if (camera == view) ++renders;
        }

        private bool Running(out NetworkTick started)
        {
            started = default;
            if (!world.IsCreated || player.CalculateEntityCount() != 1) return false;
            var em = world.EntityManager;
            Entity actor = server ? player.GetSingleton<ConnectionState>().Character : player.GetSingletonEntity();
            if (!em.HasComponent<RaidSnapshot>(actor)) return false;
            var snapshot = em.GetComponentData<RaidSnapshot>(actor);
            started = snapshot.Started;
            return snapshot.Floor == 1 && snapshot.Phase == RaidPhase.Running && started.IsValid;
        }

        private void LateUpdate()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (now > deadline) { Fail("Timeout"); return; }
            if (saved)
            {
                if (now >= nextPoll)
                {
                    if (File.Exists(Path.Combine(folder, "finish"))) Application.Quit();
                    nextPoll = now + .1;
                }
                return;
            }
            if (world == null)
            {
                var game = SliceLauncher.Presented;
                if (!game) return;
                Bind(game);
            }
            if (!server) view.Render();
            if (start == 0)
            {
                if (now < nextPoll) return;
                nextPoll = now + .05;
                if (!Running(out raid)) return;
                if (!ready)
                {
                    File.WriteAllText(Path.Combine(folder, "ready"), raid.TickIndexForValidTick.ToString());
                    ready = true;
                }
                if (!File.Exists(go)) return;
                start = now;
                renders = 0;
            }
            else
            {
                if (count == frames.Length) { Fail("Frame buffer full"); return; }
                long bytes = GC.GetAllocatedBytesForCurrentThread() - baseline;
                bool reported = !server && FrameTimingManager.GetLatestTimings(1,timing) > 0;
                frames[count++] = new Row
                {
                    Frame = Time.frameCount,
                    Main = mainValid && bytes >= 0 ? bytes : -1,
                    All = allocated.Valid && allocated.Count > 0 ? allocated.LastValue : -1,
                    Stamp = reported ? timing[0].frameStartTimestamp : 0,
                    Gpu = reported && timing[0].gpuFrameTime > 0 ? timing[0].gpuFrameTime : -1
                };
            }
            if (now - start >= samples)
            {
                if (!Running(out var current) || current != raid || !network.TryGetSingleton<NetworkTime>(out var clock))
                { Fail("Owner left the measured raid"); return; }
                long used = Profiler.GetTotalAllocatedMemoryLong(), reserved = Profiler.GetTotalReservedMemoryLong();
                memory[samples++] = FormattableString.Invariant($"{now-start:F4},{DateTime.UtcNow.Ticks},{clock.ServerTick.TickIndexForValidTick},{used},{reserved},{GC.GetTotalMemory(false)}");
                if (samples == memory.Length)
                {
                    if (count == 0 || (!server && count != renders)) { Fail("Missing frames"); return; }
                    Save();
                    return;
                }
            }
            if (!server) FrameTimingManager.CaptureFrameTimings();
            baseline = GC.GetAllocatedBytesForCurrentThread();
        }

        private void Save()
        {
            saved = true;
            using (var file = new StreamWriter(Path.Combine(folder,"memory.csv")))
            {
                file.WriteLine("second,utcTicks,serverTick,unityUsedBytes,unityReservedBytes,managedBytes");
                foreach (var row in memory) file.WriteLine(row);
            }
            using (var file = new StreamWriter(Path.Combine(folder,"frames.csv")))
            {
                file.WriteLine("frame,mainThreadBytes,gcFrameBytes,deviceStart,gpuMs");
                for (int i = 0; i < count; ++i)
                {
                    var r = frames[i];
                    file.WriteLine(FormattableString.Invariant($"{r.Frame},{r.Main},{r.All},{r.Stamp},{r.Gpu:F6}"));
                }
            }
            Debug.Log($"[RaidPair] complete frames={count} renders={renders} started={raid.TickIndexForValidTick}");
            File.WriteAllText(Path.Combine(folder, "done"), count.ToString());
        }

        private void Fail(string reason)
        {
            enabled = false;
            Debug.LogError("[RaidPair] " + reason);
            Application.Quit(2);
        }

        private void OnDestroy()
        {
            if (world != null && world.IsCreated) { network.Dispose(); player.Dispose(); }
            if (allocated.Valid) allocated.Dispose();
            RenderPipelineManager.endCameraRendering -= Count;
            if (view && view.targetTexture == target) view.targetTexture = null;
            if (target) { target.Release(); Destroy(target); }
        }
    }
}
#endif
