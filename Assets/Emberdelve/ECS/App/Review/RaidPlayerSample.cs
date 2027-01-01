#if (DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE) && !UNITY_EDITOR
using System;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emberdelve.App;
using Emberdelve.Components;
using Emberdelve.View;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;
using Unity.Profiling;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using PlayerLoop = UnityEngine.LowLevel.PlayerLoop;
using LoopNode = UnityEngine.LowLevel.PlayerLoopSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Emberdelve.Review
{
    // A standalone graphics Player. No Editor, desktop input or network peers.
    [DefaultExecutionOrder(31000)]
    internal sealed class RaidPlayerSample : MonoBehaviour
    {
        private const string Flag = "-ember-sample-raid";
        private const double Warmup = 8;
        private int duration = 20;
        private RaidRoomSample roomSample;
        private struct SampleData
        {
            public int index, width, height, rendered, collections;
            public double ms, main, render, gpu, submit, untilUpdate, late, probe;
            public long draws, triangles, allocated;
            public float x, y, z, intended, actual;
        }
        private readonly List<SampleData> series = new(16000);
        private readonly List<string> shots = new() { "frame,seconds,chapter" };
        private readonly FrameTiming[] timing = new FrameTiming[1];
        private ProfilerRecorder main, render, draws, tris, alloc;
        private bool record, look, monsters, tracePhases, noCounters;
        private LoopNode originalLoop;
        private double phaseStamp;
        private long phaseAllocated;
        private sealed class Phase
        {
            public string Name;
            public int Calls;
            public double Seconds, Longest;
            public double HoldSeconds, HoldLongest;
            public int HoldCalls;
            public long MainBytes;
        }
        private readonly List<Phase> phases = new();
#if DEVELOPMENT_BUILD
        private RaidSystemCosts systemCosts;
#endif

        private LoopNode Boundary(string name)
        {
            var phase = new Phase { Name = name };
            phases.Add(phase);
            return new LoopNode { type = typeof(RaidPlayerSample), updateDelegate = () => Mark(phase) };
        }
        private readonly List<(int frame,string name,double seconds)> slowPhases = new(256);

        // Only in a diagnostic, isolated player. Preserve the active NetCode systems and their order.
        private void TraceLoop()
        {
            trace = new List<TimingSample>(series.Capacity);
            originalLoop = PlayerLoop.GetCurrentPlayerLoop();
            var loop = originalLoop;
            var groups = loop.subSystemList = (LoopNode[])originalLoop.subSystemList.Clone();
            for (int i = 0; i < groups.Length; ++i)
            {
                var entries = groups[i].subSystemList;
                if (entries == null) continue;
                var traced = new LoopNode[entries.Length*2+1];
                var before = "Before "+groups[i].type?.Name;
                traced[0] = Boundary(before);
                for (int j = 0; j < entries.Length; ++j)
                {
                    traced[2*j+1] = entries[j];
                    string name = groups[i].type?.Name+"."+(entries[j].type?.Name ?? "world");
                    traced[2*j+2] = Boundary(name);
                }
                groups[i].subSystemList = traced;
            }
            PlayerLoop.SetPlayerLoop(loop);
        }

        private void Mark(Phase phase)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            long bytes = noCounters ? 0 : GC.GetAllocatedBytesForCurrentThread();
            if ((stage == 5 || (descent && descentStep >= 2)) && phaseStamp > 0)
            {
                double elapsed = now-phaseStamp;
                if (descent && descentStep == 3 && sourceFloor == 1 && now-start < 2)
                {
                    phase.HoldSeconds += elapsed;
                    phase.HoldLongest = Math.Max(phase.HoldLongest,elapsed);
                    phase.HoldCalls++;
                }
                phase.Calls++;
                phase.MainBytes += bytes-phaseAllocated;
                phase.Seconds += elapsed;
                phase.Longest = Math.Max(phase.Longest, elapsed);
                if (elapsed > .011 && slowPhases.Count < 256)
                    slowPhases.Add((Time.frameCount,phase.Name,elapsed));
            }
            phaseStamp = now;
            phaseAllocated = bytes;
        }

        private void EndTrace()
        {
            if (originalLoop.subSystemList == null) return;
            PlayerLoop.SetPlayerLoop(originalLoop);
            originalLoop = default;
#if DEVELOPMENT_BUILD
            if (systemCosts != null)
            {
                using var captured = systemCosts;
                systemCosts = null;
                captured.Write(folder);
            }
#endif
            if (series.Count > 0)
            {
                using var costs = new StreamWriter(Path.Combine(folder,"phases.csv"));
                costs.WriteLine("section,calls,msPerFrame,maxMs,mainThreadBytesPerFrame");
                foreach (var p in phases)
                    costs.WriteLine(FormattableString.Invariant($"{p.Name},{p.Calls},{p.Seconds*1000/series.Count:F5},{p.Longest*1000:F5},{(noCounters ? -1d : p.MainBytes/(double)series.Count):F2}"));
            }
            if (descent)
            {
                using var costs = new StreamWriter(Path.Combine(folder,"hold-costs.csv"));
                costs.WriteLine("phase,calls,totalMs,longestMs");
                foreach (var p in phases)
                    if (p.HoldCalls != 0)
                        costs.WriteLine(FormattableString.Invariant($"{p.Name},{p.HoldCalls},{p.HoldSeconds*1000:F5},{p.HoldLongest*1000:F5}"));
            }
            foreach (var sample in slowPhases)
                Debug.Log($"[RaidPhase] frame={sample.frame} section={sample.name} ms={sample.seconds*1000:F2}");
        }
        private Rules.CryptPostPlan.Kind[] tourRoles;
        private double chapterSeconds;
        private int lastRole = -1;
        private string currentRole;
        private string folder;
        private int stage, rendered, previous, firstRender;
        private double start, last, deadline, next, submission;
        private int warmFrames, visibilityChecks;
        private double updateAt, lateAt, previousProbe;
        private void Update() => updateAt = Time.realtimeSinceStartupAsDouble;
        private long[] managed, total;
        private int snapshots, remoteFlightFrames;
        private bool manual, timingValid, windowAudio, measureServer;
        private RaidServerTicks tickSample;
        private RaidMixProbe mix;
        private int blocksAtStart, signalAtStart;

        private static bool WindowReview(string[] args) =>
            !Application.isBatchMode && args.Contains(Flag) && args.Contains("-ember-window-audio") &&
            Environment.GetEnvironmentVariable("DAKADAKA_REVIEW_DESKTOP") == "isolated";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void MuteReviewLobby()
        {
            if (WindowReview(Environment.GetCommandLineArgs())) AudioListener.volume = 0f;
        }
        private SliceLauncher game;
        private Entity owner;
        private RenderTexture target;
        private Texture2D texture;
        private Camera view;
        private Keyboard keyboard;
        private Mouse mouse;
        private bool stopped;
        private Transform actor;
        private Vector3 origin;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartReview()
        {
            var args = Environment.GetCommandLineArgs();
            bool desktop = WindowReview(args);
            if ((!Application.isBatchMode && !desktop) || !args.Contains(Flag)) return;
            int at = Array.IndexOf(args,"--ember-profile-dir");
            if (at < 0 || at + 1 >= args.Length || args.Count(a => a == "--ember-profile-dir") != 1 ||
                !Path.IsPathRooted(args[at+1]) || !Directory.Exists(args[at+1]) ||
                Directory.EnumerateFileSystemEntries(args[at+1]).Any() ||
                (desktop ? (args.Contains("-disableaudio") || !args.Contains("-ember-proof-enable-audio") ||
                    args.Any(a => a.StartsWith("-ember-sample-") && a != Flag && a != "-ember-sample-phases" &&
                        a != "-ember-sample-soak" && a != "-ember-sample-server" && a != "-ember-sample-no-counters")) : !args.Contains("-disableaudio")) ||
                args.Any(a => a == "-ember-ecs-client" || a == "-ember-ecs-host" || a == "-ember-ecs-server") ||
                SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Debug.LogError("[RaidSample] Requires a fresh isolated profile and offline graphics");
                Application.Quit(2);
                return;
            }
            var owner = new GameObject("Local raid sample");
            DontDestroyOnLoad(owner);
            var review = owner.AddComponent<RaidPlayerSample>();
            review.windowAudio = desktop;
            review.measureServer = args.Contains("-ember-sample-server");
            review.tracePhases = args.Contains("-ember-sample-phases");
            if (args.Contains("-ember-sample-room-cost"))
                review.roomSample = new RaidRoomSample();
            review.lifecycle = args.Contains("-ember-sample-lifecycle");
            review.traceHeap = Debug.isDebugBuild && review.lifecycle && args.Contains("-ember-sample-heap");
            if (args.Contains("-ember-sample-extended")) review.visitLimit = 30;
            int visitsAt = Array.IndexOf(args,"-ember-sample-visits");
            if (visitsAt >= 0 && (!review.lifecycle || visitsAt + 1 >= args.Length ||
                !int.TryParse(args[visitsAt+1], out review.visitLimit) || review.visitLimit < 1 || review.visitLimit > 120))
            {
                Debug.LogError("[RaidSample] Invalid lifecycle length");
                Application.Quit(2);
                return;
            }
            review.descent = args.Contains("-ember-sample-descent");
            if (review.descent) review.crossings = new List<Crossing>(4096);
            review.noCounters = review.lifecycle || args.Contains("-ember-sample-no-counters");
            review.folder = Path.GetFullPath(args[at+1]);
            review.record = args.Contains("-ember-sample-video");
            review.look = args.Contains("-ember-sample-look");
            review.cryptStairs = args.Contains("-ember-sample-crypt-stairs");
            review.archerInput = args.Contains("-ember-sample-archer-input");
            review.impactInput = args.Contains("-ember-sample-impact-input");
            review.inventoryInput = args.Contains("-ember-sample-inventory-input");
            review.compareEffects = args.Contains("-ember-sample-effects");
            review.monsters = args.Contains("-ember-sample-monsters");
            // Input reviews read the captured pixels and side views in the same frame. They keep the direct path.
            review.smooth = review.record && args.Contains("-ember-sample-smooth") && (review.look || review.descent) &&
                !review.archerInput && !review.inventoryInput && !review.impactInput && !review.cryptStairs;
            review.mistReview = review.smooth && review.descent && args.Contains("-ember-sample-mist");
            review.mistAlive = args.Contains("-ember-sample-mist-alive");
            review.mistTour = review.mistReview && args.Contains("-ember-sample-mist-tour");
            int flyAt = Array.IndexOf(args,"-ember-sample-mist-fly");
            if (review.mistReview && flyAt >= 0 && flyAt+1 < args.Length)
                foreach (var leg in args[flyAt+1].Split(','))
                {
                    var part = leg.Split(':','-');
                    review.flights.Add((int.Parse(part[0]),int.Parse(part[1]),int.Parse(part[2])));
                }
            int shotsAt = Array.IndexOf(args,"-ember-sample-mist-shots");
            if (review.mistReview && shotsAt >= 0 && shotsAt+1 < args.Length)
                review.mistShots = args[shotsAt+1].Split(',',StringSplitOptions.RemoveEmptyEntries)
                    .Select(shot => shot.Split(':').Select(n => float.Parse(n,CultureInfo.InvariantCulture)).ToArray()).ToList();
            if (args.Contains("-ember-sample-soak"))
            {
                review.duration = 120;
                review.series.Capacity = 48000;
            }
            review.managed = new long[review.duration+1];
            review.total = new long[review.duration+1];
            review.deadline = Time.realtimeSinceStartupAsDouble + (review.lifecycle ? 45 * review.visitLimit : 125 + review.duration);
            if (review.mistReview) review.deadline += review.mistTour ? 1100 : 540;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = review.smooth ? VideoRate : -1;
            Application.runInBackground = true;
        }

        // Exercise the real departure, abort, disposal and lobby path in a single
        // standalone process. A lifecycle run never contributes timing samples.
        private bool lifecycle, traceHeap, savingHeap;
        private double heapStart;
        private int visits, lobbyFrame, visitLimit = 10;
        private readonly List<WeakReference[]> closed = new();
        private long raidBytes;

        // Record asset names, never Unity references. A one-time cache fill and
        // repeated native mesh creation can have the same total at the last exit.
        private int InventoryMeshes()
        {
            var meshes = Resources.FindObjectsOfTypeAll<Mesh>();
            using var file = new StreamWriter(Path.Combine(folder, "lobby-meshes.csv"), visits != 0);
            if (visits == 0) file.WriteLine("visit,mesh,count,vertices,bytes");
            foreach (var group in meshes.GroupBy(mesh => mesh.name))
            {
                string label = group.Key.Replace(',', '_').Replace('\n', ' ').Replace('\r', ' ');
                long vertices = 0, bytes = 0;
                foreach (var mesh in group)
                {
                    vertices += mesh.vertexCount;
                    bytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(mesh);
                }
                file.WriteLine($"{visits+1},{label},{group.Count()},{vertices},{bytes}");
            }
            return meshes.Length;
        }

        private void ReturnToLobby()
        {
            if (!game || !game.Running || rendered == 0 || !RaidInspection.ProfileLeased())
                throw new InvalidOperationException("No playable offline raid");
            raidBytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            Debug.Log($"[RaidSample] leaving={visits+1} bowShapes={Player.BowHandFit.Grip.CachedShapeCount}");
            var ui = FindFirstObjectByType<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            if (!ui || !ui.actionsAsset || ui.leftClick?.action == null || !ui.leftClick.action.enabled)
                throw new InvalidOperationException("Missing enabled UI input in the active raid");
            closed.Add(new[] { new WeakReference(game.Server), new WeakReference(game.Clients[0]),
                new WeakReference(game), new WeakReference(watched), new WeakReference(actor),
                new WeakReference(view), new WeakReference(keyboard), new WeakReference(mouse),
                new WeakReference(ui.actionsAsset), new WeakReference(ui.leftClick.action) });
            ReleaseCapture();
            game.CloseSession();
            if (RaidInspection.ProfileLeased())
                throw new InvalidOperationException("Abandonment left the profile leased");
            game = null;
            actor = bot = mob = null;
            watched = null;
            keyboard = null;
            mouse = null;
            view = null;
            target = null;
            stage = 9;
            lobbyFrame = -1;
            UnityEngine.SceneManagement.SceneManager.LoadScene("Lobby");
        }

        private void SampleLobby(double now)
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "Lobby") return;
            if (lobbyFrame < 0)
            {
                if (!GameObject.Find("ModeSolo")) return;
                lobbyFrame = Time.frameCount;
                start = now;
            }
            if (Time.frameCount-lobbyFrame < 10 || now-start < .8) return;
            int worlds = 0;
            foreach (var world in World.All)
            {
                if (world.IsServer() || world.IsClient())
                    throw new InvalidOperationException("Gameplay world survived return: "+world.Name);
                ++worlds;
            }
            // Sample before and after the managed collection. Never force an asset
            // unload here. That would hide resources retained during ordinary play.
            var before = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            var bytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            var reserved = UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong();
            long heap = GC.GetTotalMemory(false);
            long monoHeap = UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong();
            long monoUsed = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            int CountAssets<T>() where T : UnityEngine.Object => Resources.FindObjectsOfTypeAll<T>().Length;
            int meshes = InventoryMeshes(), materials = CountAssets<Material>();
            int textures = CountAssets<Texture2D>(), targets = CountAssets<RenderTexture>();
            int objects = CountAssets<GameObject>(), cameras = CountAssets<Camera>();
            string path = Path.Combine(folder,"lifecycle.csv");
            if (visits == 0) File.WriteAllText(path,
                "visit,rendered,raidBytes,lobbyBeforeGC,lobbyBytes,reserved,managed,worlds,meshes,materials,textures,targets,objects,cameras,monoHeap,monoUsed\n");
            ++visits;
            File.AppendAllText(path,FormattableString.Invariant(
                $"{visits},{rendered},{raidBytes},{before},{bytes},{reserved},{heap},{worlds},{meshes},{materials},{textures},{targets},{objects},{cameras},{monoHeap},{monoUsed}\n"));
            Debug.Log($"[RaidSample] return={visits} worlds={worlds} bytes={bytes} objects={objects} targets={targets} bowShapes={Player.BowHandFit.Grip.CachedShapeCount}");
            // Count wrapper retention independently of World.All and Unity's native object counts.
            // A recently destroyed wrapper can survive one collection. Track older returns too.
            string audit = Path.Combine(folder,"retained.csv");
            if (visits == 1) File.WriteAllText(audit,"visit,from,server,client,launcher,presentation,actor,camera,keyboard,mouse,uiAsset,uiClick\n");
            using (var file = new StreamWriter(audit, true))
                for (int i = 0; i < closed.Count; i++)
                {
                    file.Write($"{visits},{i+1}");
                    foreach (var reference in closed[i]) file.Write(reference.IsAlive ? ",1" : ",0");
                    file.WriteLine();
                }
            // Explicit opt-in only, in the standalone offline sample with a fresh
            // profile. Take the snapshot after recording the ordinary lobby counters.
            if (traceHeap && (visits == 2 || visits == visitLimit))
            {
                savingHeap = true;
                heapStart = now;
                stage = 10;
                Unity.Profiling.Memory.MemoryProfiler.TakeSnapshot(
                    Path.Combine(folder,"lobby-"+visits+".snap"),
                    (_,ok) =>
                    {
                        Debug.Log($"[RaidSample] snapshot={visits} saved={ok}");
                        savingHeap = false;
                    }, Unity.Profiling.Memory.CaptureFlags.ManagedObjects);
                return;
            }
            FinishVisit();
        }

        private void FinishVisit()
        {
            if (visits == visitLimit) { Stop(0); return; }
            stage = 0;
            rendered = warmFrames = 0;
            manual = false;
        }

        private static bool Click(string name)
        {
            var go = GameObject.Find(name);
            if (!go || !go.TryGetComponent<Button>(out var button) || !button.IsInteractable()) return false;
            button.onClick.Invoke();
            return true;
        }

        private bool Bind()
        {
            {
                if (!game) game = FindFirstObjectByType<SliceLauncher>();
                if (!game || game.Clients == null || game.Clients.Length != 1 || game.Mode != LaunchMode.Offline) return false;
                var w = game.Clients[0];
                using var owner = w.EntityManager.CreateEntityQuery(typeof(GhostOwnerIsLocal),typeof(RaidSnapshot),typeof(ViewId),typeof(Health));
                if (!owner.TryGetSingleton<RaidSnapshot>(out var raid) || raid.Phase != RaidPhase.Running ||
                    owner.GetSingleton<Health>().Value <= 0) return false;
                var pool = w.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
                actor = pool.Instances[owner.GetSingleton<ViewId>().Value].Object.transform;
                if (archerInput || inventoryInput || impactInput || descent) clientPlayer = owner.GetSingletonEntity();
                if (!look && !record) watched = pool;
                view = game.Camera;
                using var controls = w.EntityManager.CreateEntityQuery(typeof(SliceControl));
                var input = controls.GetSingleton<SliceControl>();
                input.Automated = false;
                controls.SetSingleton(input);
            }
            if (!view || !view.isActiveAndEnabled) return false;
            if (measureServer) tickSample = new RaidServerTicks(game.Server, folder);
            if (windowAudio)
            {
                if (view.targetTexture || Screen.fullScreen) throw new InvalidOperationException("Windowed backbuffer required");
                var listener = FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Single(l => l.isActiveAndEnabled);
                mix = listener.gameObject.AddComponent<RaidMixProbe>();
                AudioListener.volume = 1f;
                Debug.Log($"[RaidSample] window={Screen.width}x{Screen.height} audioHz={AudioSettings.outputSampleRate}");
            }
            else
            {
                target = new RenderTexture(1920,1080,24,RenderTextureFormat.ARGB32);
                view.targetTexture = target;
            }
            RenderPipelineManager.endCameraRendering += Count;
            if (visits == 0) InputSystem.RegisterLayout("{\"name\":\"SampleKeys\",\"extend\":\"Keyboard\",\"runInBackground\":\"enabled\"}");
            keyboard = (Keyboard)InputSystem.AddDevice("SampleKeys");
            if (visits == 0) InputSystem.RegisterLayout("{\"name\":\"SampleMouse\",\"extend\":\"Mouse\",\"runInBackground\":\"enabled\"}");
            mouse = (Mouse)InputSystem.AddDevice("SampleMouse");
            if (!noCounters)
            {
                main = ProfilerRecorder.StartNew(ProfilerCategory.Internal,"Main Thread");
                render = ProfilerRecorder.StartNew(ProfilerCategory.Internal,"Render Thread");
                draws = ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count");
                tris = ProfilerRecorder.StartNew(ProfilerCategory.Render,"Triangles Count");
                alloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame");
            }
            Debug.Log($"[RaidSample] ecs=True screen={Screen.width}x{Screen.height} target={view.pixelWidth}x{view.pixelHeight} quality={QualitySettings.names[QualitySettings.GetQualityLevel()]} vsync={QualitySettings.vSyncCount} cap={Application.targetFrameRate} gpu={SystemInfo.graphicsDeviceName} api={SystemInfo.graphicsDeviceVersion} camera={view.name} fov={view.fieldOfView} actor={actor.name} time={Time.realtimeSinceStartupAsDouble}");
            return true;
        }

        private void Count(ScriptableRenderContext context, Camera camera)
        {
            if (camera == view) rendered++;
        }

        private void Census(string name)
        {
            var em = game.Server.EntityManager;
            using var ai = em.CreateEntityQuery(typeof(Emberdelve.Components.EnemyBrain),typeof(Health));
            using var botsQuery = em.CreateEntityQuery(typeof(BotBrain));
            using var human = em.CreateEntityQuery(typeof(PartyMember),typeof(Health),ComponentType.Exclude<BotTag>());
            using var mobs = ai.ToEntityArray(Allocator.Temp);
            int alive = 0, chasing = 0;
            var counts = new Dictionary<Rules.CryptPostPlan.Kind,int>();
            foreach (var m in mobs)
            {
                var kind = em.GetComponentData<Emberdelve.Components.EnemyBrain>(m).Stats.Kind;
                counts.TryGetValue(kind,out int count);
                counts[kind] = count+1;
                var action = em.GetComponentData<AttackChoice>(m);
                Debug.Log($"[RaidSample] {kind} hp={em.GetComponentData<Health>(m).Value} dormant={action.Dormant} alarm={action.Alarmed} attack={action.Swing.IsValid} shot={em.GetBuffer<ProjectileState>(m).Length} burst={action.Burst.IsValid}");
                if (em.GetComponentData<Health>(m).Value > 0) ++alive;
                if (em.GetComponentData<AggroTarget>(m).Actor != Entity.Null) ++chasing;
            }
            if (monsters && tourRoles == null)
            {
                if (counts.Count == 0) throw new InvalidOperationException("No monsters to inspect");
                tourRoles = counts.Keys.OrderBy(kind => kind).ToArray();
                var args = Environment.GetCommandLineArgs();
                int filter = Array.IndexOf(args,"-ember-sample-role");
                if (filter >= 0)
                {
                    if (filter+1 >= args.Length || !Enum.TryParse(args[filter+1],true,out Rules.CryptPostPlan.Kind role) ||
                        !counts.ContainsKey(role)) throw new InvalidOperationException("Requested monster absent from this raid");
                    tourRoles = new[] { role };
                }
                chapterSeconds = 12d/tourRoles.Length;
            }
            using var agents = botsQuery.ToEntityArray(Allocator.Temp);
            int liveBots = 0;
            foreach (var b in agents) if (em.GetComponentData<Health>(b).Value > 0) ++liveBots;
            if (name == "warm")
            {
                using var nav = em.CreateEntityQuery(typeof(NavGrid),typeof(BotPatrolStop));
                var grid = nav.GetSingleton<NavGrid>();
                var seats = em.GetBuffer<BotPatrolStop>(nav.GetSingletonEntity(),true);
                float spacing = float.MaxValue;
                for (int i = 1; i < seats.Length; ++i)
                for (int j = 0; j < i; ++j)
                    spacing = Mathf.Min(spacing,Vector3.Distance(grid.Center(seats[i].Cell),grid.Center(seats[j].Cell)));
                Debug.Log($"[RaidSample] seats={seats.Length} minimum={spacing:F2}");
            }
            var player = owner = human.GetSingletonEntity();
            var weapon = em.GetComponentData<WeaponState>(player);
            Debug.Log($"[RaidSample] {name} pos={actor.position} hp={em.GetComponentData<Health>(player).Value} swings={weapon.Swings} bots={agents.Length} aliveBots={liveBots} mobs={mobs.Length} live={alive} chasing={chasing} seed={game.FloorSeedValue} {string.Join(" ",counts.OrderBy(x => x.Key).Select(x => $"{x.Key}={x.Value}"))}");
            foreach (var bot in agents)
                Debug.Log($"[RaidSample] bot id={em.GetComponentData<PlayerIdentity>(bot).Value} ammo={em.GetComponentData<AmmoState>(bot).Loaded} pos={em.GetComponentData<LocalTransform>(bot).Position} hp={em.GetComponentData<Health>(bot).Value} swings={em.GetComponentData<WeaponState>(bot).Swings} search={em.GetComponentData<BotBrain>(bot).Searched} kit={em.GetComponentData<CombatKitRef>(bot).Value.Value.Preset} worn={em.GetBuffer<EquipmentSlotRef>(bot,true).Length}");
        }

        // Saved after the timed interval. Counts source geometry once per active
        // renderer, before any driver batching or additional material/shadow passes.
        private void SaveRenderers()
        {
            var frustum = GeometryUtility.CalculateFrustumPlanes(view);
            using var file = new StreamWriter(Path.Combine(folder,"geometry.csv"));
            file.WriteLine("mesh,object,triangles,materials,insideFrustum,casts,skinned");
            foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!renderer.enabled || renderer.forceRenderingOff) continue;
                var skin = renderer as SkinnedMeshRenderer;
                var mesh = skin ? skin.sharedMesh :
                    renderer.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                if (!mesh) continue;
                ulong count = 0;
                for (int i = 0; i < mesh.subMeshCount; ++i)
                    if (mesh.GetTopology(i) == MeshTopology.Triangles) count += mesh.GetIndexCount(i)/3;
                bool inside = GeometryUtility.TestPlanesAABB(frustum,renderer.bounds);
                file.WriteLine(FormattableString.Invariant(
                    $"{mesh.name.Replace(',','_')},{renderer.name.Replace(',','_')},{count},{renderer.sharedMaterials.Length},{inside},{renderer.shadowCastingMode},{skin != null}"));
            }
        }

        // Aligned to the same loop boundaries as frames.csv. Unity reports delayed
        // timings on supported backends, so keep its sample timestamp and validity.
        private struct TimingSample
        {
            public int Frame;
            public long Time;
            public FrameTiming Device;
            public bool Reported;
        }
        private List<TimingSample> trace;

        private void SaveTrace()
        {
            using var file = new StreamWriter(Path.Combine(folder,"timings.csv"));
            file.WriteLine("frame,utcTicks,reported,deviceStart,cpuMs,renderMs,presentWaitMs,gpuMs");
            foreach (var row in trace)
            {
                var d = row.Device;
                file.WriteLine(FormattableString.Invariant(
                    $"{row.Frame},{row.Time},{row.Reported},{d.frameStartTimestamp},{d.cpuFrameTime:F5},{d.cpuRenderThreadFrameTime:F5},{d.cpuMainThreadPresentWaitTime:F5},{d.gpuFrameTime:F5}"));
            }
            SaveRenderers();
        }

        private static long Read(ProfilerRecorder counter) => counter.Valid ? counter.LastValue : -1;
        private void Measure(double now)
        {
            if (!noCounters) FrameTimingManager.CaptureFrameTimings();
            bool reported = !noCounters && FrameTimingManager.GetLatestTimings(1,timing) > 0;
            var gpu = reported ? timing[0].gpuFrameTime : 0;
            trace?.Add(new TimingSample { Frame = Time.frameCount, Time = DateTime.UtcNow.Ticks,
                Reported = reported, Device = reported ? timing[0] : default });
            var pos = actor.position;
            float intended, actual;
            var em = game.Server.EntityManager;
            var move = em.GetComponentData<MoveParams>(owner);
            intended = move.Direction.Equals(default(Unity.Mathematics.float3)) ? 0 : move.Speed;
            actual = em.GetComponentData<MoveState>(owner).Speed;
            if (watched != null && HasIndependentProjectile()) remoteFlightFrames++;
            if (!noCounters && snapshots < managed.Length && now-start >= snapshots)
            {
                managed[snapshots] = GC.GetTotalMemory(false);
                total[snapshots++] = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            }
            series.Add(new SampleData {
                x = pos.x, y = pos.y, z = pos.z, intended = intended, actual = actual,
                index = Time.frameCount, collections = GC.CollectionCount(0), rendered = rendered-previous, width = view.pixelWidth, height = view.pixelHeight,
                ms = (now-last)*1000, main = Read(main)*.000001, render = Read(render)*.000001, gpu = gpu, submit = submission,
                draws = Read(draws), triangles = Read(tris), allocated = Read(alloc),
                untilUpdate = (updateAt-last)*1000, late = (lateAt-updateAt)*1000, probe = previousProbe
            });
            previous = rendered;
            last = now;
        }

        private bool HasIndependentProjectile()
        {
            foreach (var item in watched.Instances)
            {
                if (!item.Hidden) continue;
                foreach (var arrow in item.Arrows)
                    if (arrow && arrow.activeInHierarchy) return true;
            }
            return false;
        }

        private void WriteFrames(string prefix)
        {
            using var file = new StreamWriter(Path.Combine(folder,prefix+"frames.csv"));
            file.WriteLine("frame,renders,width,height,ms,mainMs,renderMs,gpuMs,submitMs,draws,triangles,alloc,gcCount,untilUpdateMs,lateMs,previousProbeMs");
            foreach (var s in series)
                file.WriteLine(FormattableString.Invariant($"{s.index},{s.rendered},{s.width},{s.height},{s.ms:F6},{s.main:F6},{s.render:F6},{s.gpu:F6},{s.submit:F6},{s.draws},{s.triangles},{s.allocated},{s.collections},{s.untilUpdate:F6},{s.late:F6},{s.probe:F6}"));
            using var memory = new StreamWriter(Path.Combine(folder,prefix+"memory.csv"));
            memory.WriteLine("second,managedBytes,unityAllocatedBytes");
            for (int i = 0; i < snapshots; i++) memory.WriteLine($"{i},{managed[i]},{total[i]}");
        }

        private void Save()
        {
            if (trace != null) SaveTrace();
            WriteFrames("");
            Debug.Log($"[RaidSample] independentProjectileFrames={remoteFlightFrames} alloc={(alloc.Valid ? "recorder" : "unavailable")} incremental={UnityEngine.Scripting.GarbageCollector.isIncremental}");
            using var movement = new StreamWriter(Path.Combine(folder,"movement.csv"));
            movement.WriteLine("time,x,y,z,intent,actual");
            double time = 0;
            foreach (var s in series)
            {
                time += s.ms*.001;
                movement.WriteLine(FormattableString.Invariant($"{time:F6},{s.x:F5},{s.y:F5},{s.z:F5},{s.intended:F4},{s.actual:F4}"));
            }
            Debug.Log($"[RaidSample] samples={series.Count} renders={rendered-firstRender} duration={last-start} displacement={Vector3.Distance(origin,actor.position)}");
            timingValid = rendered-firstRender == series.Count &&
                (windowAudio ? !manual && !view.targetTexture && !Screen.fullScreen : target.IsCreated()) &&
                series.TrueForAll(s => s.rendered == 1 && s.width == 1920 && s.height == 1080);
            if (windowAudio)
            {
                int blocks = mix.Blocks - blocksAtStart, signals = mix.Signal - signalAtStart;
                Debug.Log($"[RaidSample] audioBlocks={blocks} signalBlocks={signals} backbuffer={!view.targetTexture} automatic={!manual}");
                timingValid &= blocks > 0 && signals > 0;
            }
            if (!timingValid)
                Debug.LogError("[RaidSample] invalid render count, reject timing data");
        }

        // Smooth video (-ember-sample-video -ember-sample-smooth). ReadPixels and the JPEG encoder stall the game thread
        // and leave about 14 uneven pictures a second. Here every frame of a 60 fps player is copied by the GPU and
        // encoded on worker threads. Frame timings of such a run are capped, so never use them as measurements.
        private const int VideoRate = 60, MaxEncoding = 32;
        private bool smooth;
        private int encoding, lostPictures, videoWaits;
        private readonly System.Collections.Concurrent.ConcurrentBag<byte[]> pictures = new();

        private void CaptureSmooth(double elapsed, string chapter)
        {
            // Half a step of tolerance: timer jitter around 1/60 s must not skip a picture.
            const double step = 1.0/VideoRate;
            if (elapsed < next - step*.5) return;
            next = Math.Max(next + step, elapsed + step*.5);
            if (overlay) overlay.Render();
            int number = shots.Count-1;
            shots.Add(FormattableString.Invariant($"{number},{elapsed:F6},{chapter}"));
            SavePicture(overlay ? overlay.targetTexture : target,Path.Combine(folder,$"image-{number:D4}.jpg"));
        }

        private void SavePicture(RenderTexture source, string path)
        {
            if (System.Threading.Volatile.Read(ref encoding) >= MaxEncoding)
            {
                ++videoWaits;
                while (System.Threading.Volatile.Read(ref encoding) >= MaxEncoding)
                {
                    AsyncGPUReadback.WaitAllRequests();
                    System.Threading.Thread.Sleep(1);
                }
            }
            var format = source.graphicsFormat;
            int width = source.width, height = source.height;
            System.Threading.Interlocked.Increment(ref encoding);
            AsyncGPUReadback.Request(source,0,request =>
            {
                if (request.hasError)
                {
                    System.Threading.Interlocked.Increment(ref lostPictures);
                    System.Threading.Interlocked.Decrement(ref encoding);
                    return;
                }
                var data = request.GetData<byte>();
                if (!pictures.TryTake(out var bytes) || bytes.Length != data.Length) bytes = new byte[data.Length];
                data.CopyTo(bytes);
                System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { File.WriteAllBytes(path,ImageConversion.EncodeArrayToJPG(bytes,format,(uint)width,(uint)height,0,90)); }
                    catch { System.Threading.Interlocked.Increment(ref lostPictures); }
                    finally
                    {
                        pictures.Add(bytes);
                        System.Threading.Interlocked.Decrement(ref encoding);
                    }
                });
            });
        }

        // Mist review (-ember-sample-descent -ember-sample-video -ember-sample-smooth -ember-sample-mist). On every floor the
        // camera flies low and slowly, with the mist and again without it. One picture per frame keeps flames in real time.
        // -ember-sample-mist-fly floor:from-to,... names walkable cells, to 0 = as far as 16 m. Otherwise it starts at the hero.
        // -ember-sample-mist-alive keeps the monsters on the way alive.
        // -ember-sample-mist-tour flies once through all rooms and deep tiers of floor 1 instead (MistTour.cs).
        // -ember-sample-mist-shots x:y:z:yaw:pitch,... takes still pictures of floor 1 from these eyes instead, with and without the mist.
        // On every floor the review also works the mist switch of the J panel. The choice has to survive the way down.
        private bool mistReview, mistAlive, mistOff, mistTour;
        private readonly List<(Vector3 Eye, Quaternion Turn, Vector3 Foot)> tourPath = new();
        private FloorMist mist;
        private List<float[]> mistShots;
        private double heroAt;
        private readonly List<(int Floor, int From, int To)> flights = new();
        private readonly List<(Vector3 Eye, Quaternion Turn, int Cell)> flight = new();
        private int leg, wing = -1;
        private bool flown, worked;

        private void PlaceHero(EntityManager server, int cell, double now, float clear = 24) =>
            PlaceHero(server,ReadOne<NavGrid>(server).Center(cell),now,clear);

        private void PlaceHero(EntityManager server, Unity.Mathematics.float3 point, double now, float clear)
        {
            using var nearby = server.CreateEntityQuery(new EntityQueryDesc {
                All = new [] { ComponentType.ReadOnly<DamageEvent>() },
                Any = new [] { ComponentType.ReadOnly<Emberdelve.Components.EnemyBrain>(), ComponentType.ReadOnly<BotTag>() }
            });
            using var threats = nearby.ToEntityArray(Allocator.Temp);
            var tick = ReadOne<NetworkTime>(server).ServerTick;
            foreach (var enemy in threats)
            {
                var at = server.GetComponentData<LocalTransform>(enemy).Position;
                if (Unity.Mathematics.math.distance(at,point) <= clear)
                    server.GetBuffer<DamageEvent>(enemy).Add(new DamageEvent {
                        Tick = tick, Point = at+Unity.Mathematics.math.up(), Amount = 10000 });
            }
            var hero = ReadOne<Emberdelve.Components.ConnectionState>(server).Character;
            var pose = server.GetComponentData<LocalTransform>(hero);
            pose.Position = point + new Unity.Mathematics.float3(0,.03f,0);
            server.SetComponentData(hero,pose);
            heroAt = now;
        }

        // Whole 1080p frames with and without the mist, each finished on the GPU before the next one starts. The middle one of
        // all pairs counts: a mean follows the few frames the system was busy with something else.
        private void MistCost(int floor)
        {
            var pixel = new Texture2D(1,1,TextureFormat.RGB24,false);
            var cost = new double[2];
            var plain = new List<double>();
            var extra = new List<double>();
            for (int round = 0; round < 122; ++round)
            {
                for (int k = 0; k < 2; ++k)
                {
                    int i = (k+round)&1;
                    mist.enabled = i > 0;
                    double before = Time.realtimeSinceStartupAsDouble;
                    view.Render();
                    RenderTexture.active = target;
                    pixel.ReadPixels(new Rect(0,0,1,1),0,0,false);
                    cost[i] = Time.realtimeSinceStartupAsDouble-before;
                }
                if (round == 0) continue;
                plain.Add(cost[0]);
                extra.Add(cost[1]-cost[0]);
            }
            plain.Sort();
            extra.Sort();
            Destroy(pixel);
            Debug.Log(FormattableString.Invariant($"[RaidSample] mist floor={floor} leg={leg} without={plain[60]*1000:F2}ms mist=+{extra[60]*1000:F2}ms"));
        }

        private void PlanFlight(NavGrid grid, int from, int to)
        {
            ref var nodes = ref grid.Graph.Value.Nodes;
            int width = grid.Width, clear = Mathf.Max(1,Mathf.RoundToInt(1.3f/grid.Pitch));
            var open = new bool[nodes.Length];
            for (int i = 0; i < nodes.Length; ++i)
            {
                int x = i%width, z = i/width;
                if (x < clear || z < clear || x >= width-clear || z >= width-clear) continue;
                open[i] = true;
                for (int dz = -clear; dz <= clear && open[i]; ++dz)
                for (int dx = -clear; dx <= clear && open[i]; ++dx)
                    open[i] = nodes[i+dz*width+dx].Walkable && Mathf.Abs(nodes[i+dz*width+dx].Height-nodes[i].Height) < .3f;
            }
            // The hero may stand closer to a wall than the camera may fly.
            if (!open[from])
            {
                var near = Enumerable.Range(0,nodes.Length).Where(i => open[i]).ToArray();
                if (near.Length == 0) return;
                var start = grid.Center(from);
                from = near.OrderBy(i => Unity.Mathematics.math.distancesq(grid.Center(i),start)).First();
            }
            var before = Enumerable.Repeat(-1,nodes.Length).ToArray();
            var steps = new int[nodes.Length];
            var queue = new Queue<int>();
            queue.Enqueue(from);
            before[from] = from;
            int last = from;
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                if (to > 0 ? i == to : steps[i]*grid.Pitch >= 16) { last = i; break; }
                last = i;
                foreach (int n in new[] { 1,-1,width,-width,width+1,width-1,-width+1,-width-1 })
                {
                    int j = i+n;
                    if (j < 0 || j >= nodes.Length || !open[j] || before[j] >= 0) continue;
                    before[j] = i;
                    steps[j] = steps[i]+1;
                    queue.Enqueue(j);
                }
            }
            var points = new List<Vector3>();
            var cells = new List<int>();
            for (int i = last;; i = before[i]) { points.Add((Vector3)grid.Center(i)); cells.Add(i); if (i == from) break; }
            points.Reverse();
            cells.Reverse();
            // Even spacing, then a wide average rounds the corners of the grid.
            var even = new List<Vector3>();
            var under = new List<int>();
            for (int i = 0; i+1 < points.Count; ++i)
                for (int k = 0; k < 10; ++k) { even.Add(Vector3.Lerp(points[i],points[i+1],k*.1f)); under.Add(cells[i]); }
            if (even.Count < 30) { Debug.LogWarning($"[RaidSample] short flight {from}-{to}"); return; }
            int reach = Mathf.RoundToInt(20/grid.Pitch);
            var soft = even;
            for (int round = 0; round < 3; ++round)
            {
                var source = soft;
                soft = source.Select((_,i) =>
                {
                    int r = Mathf.Min(reach,i,source.Count-1-i);
                    var sum = Vector3.zero;
                    for (int k = -r; k <= r; ++k) sum += source[i+k];
                    return sum/(2*r+1);
                }).ToList();
            }
            float length = 0;
            var along = soft.Select((p,i) => length += i == 0 ? 0 : Vector3.Distance(p,soft[i-1])).ToArray();
            Vector3 At(float d)
            {
                int i = Mathf.Clamp(Array.BinarySearch(along,d) is var f && f < 0 ? ~f : f,1,along.Length-1);
                return Vector3.LerpUnclamped(soft[i-1],soft[i],(d-along[i-1])/Mathf.Max(1e-4f,along[i]-along[i-1]));
            }
            int frames = Mathf.CeilToInt(length/1.5f*60);
            for (int k = 0; k <= frames; ++k)
            {
                float d = length*Mathf.Lerp(k/(float)frames,Mathf.SmoothStep(0,1,k/(float)frames),.5f);
                var eye = At(d)+Vector3.up*1.25f;
                var ahead = At(Mathf.Min(d,length-.5f)+5)-At(Mathf.Min(d,length-.5f));
                ahead.y = 0;
                flight.Add((eye,Quaternion.LookRotation(ahead)*Quaternion.Euler(9,0,0),under[Mathf.Clamp(Array.BinarySearch(along,d) is var g && g < 0 ? ~g : g,0,under.Count-1)]));
            }
            // The camera stops for four seconds at the end: whatever still moves is the mist.
            for (int k = 0; k < 240; ++k) flight.Add(flight[^1]);
            Debug.Log(FormattableString.Invariant($"[RaidSample] flight {from}-{last} {length:F1}m frames={flight.Count}"));
        }

        // True once every flight of this floor is recorded.
        private bool Fly(double now, EntityManager server, int floor)
        {
            var hero = ReadOne<Emberdelve.Components.ConnectionState>(server).Character;
            var legs = flights.Where(f => f.Floor == floor).ToList();
            var grid = ReadOne<NavGrid>(server);
            if (flights.Count == 0) legs.Add((floor,grid.Index(server.GetComponentData<LocalTransform>(hero).Position),0));
            if (leg >= legs.Count) { leg = 0; return true; }
            var health = server.GetComponentData<Health>(hero);
            health.Value = health.Max;
            server.SetComponentData(hero,health);
            float clear = mistAlive ? 0 : 40;
            if (wing < 0)
            {
                mist = FindFirstObjectByType<FloorMist>();
                if (!mist) throw new InvalidOperationException("No floor mist on this floor");
                // Every pass starts with a fresh raid clock, or the closing zone would reach the later ones.
                FreshClock(server);
                // The second pass repeats the way of the first.
                if (!mistOff)
                {
                    flight.Clear();
                    PlanFlight(grid,legs[leg].From,legs[leg].To);
                    if (flight.Count == 0) { ++leg; return false; }
                }
                // The whole way is cleared before the first picture. Nobody may fall in front of the camera.
                if (!mistAlive) for (int k = 0; k < flight.Count-240; k += 60) PlaceHero(server,flight[k].Cell,now,clear);
                PlaceHero(server,flight[0].Cell,now,clear);
                wing = 0;
                return false;
            }
            if (wing == 0 && now-heroAt < (mistOff ? 1.5 : 6)) return false;
            var (eye,turn,cell) = flight[wing];
            // The hidden hero follows a few steps behind, so rooms and monsters react as in play.
            if (wing > 0 && wing%45 == 0 && wing < flight.Count-240) PlaceHero(server,cell,now,clear);
            FlightPicture(eye,turn,$"fly{floor}{(char)('a'+leg)}-{(mistOff ? "off" : "on")}-{wing:D4}",400+leg*50+wing/60f,wing == 0 && !mistOff ? floor : 0,wing == flight.Count-1);
            if (++wing < flight.Count) return false;
            wing = -1;
            if (mistOff) ++leg;
            mistOff = !mistOff;
            return false;
        }

        private void FreshClock(EntityManager server)
        {
            using var timer = server.CreateEntityQuery(ComponentType.ReadWrite<RaidClock>());
            var clock = timer.GetSingleton<RaidClock>();
            clock.Started = ReadOne<NetworkTime>(server).ServerTick;
            timer.SetSingleton(clock);
        }

        private bool TourMist(double now, EntityManager server)
        {
            var hero = ReadOne<Emberdelve.Components.ConnectionState>(server).Character;
            var health = server.GetComponentData<Health>(hero);
            health.Value = health.Max;
            server.SetComponentData(hero,health);
            if (wing < 0)
            {
                mist = FindFirstObjectByType<FloorMist>();
                Debug.Log("[RaidSample] mist tour "+MistTour.Plan(mist.Ground,server.GetComponentData<LocalTransform>(hero).Position,tourPath));
                PlaceHero(server,(Unity.Mathematics.float3)tourPath[0].Foot,now,500);
                FreshClock(server);
                wing = 0;
                return false;
            }
            if (wing == 0 && now-heroAt < 8) return false;
            if (wing%600 == 599) FreshClock(server);
            if (wing > 0 && wing%30 == 0) PlaceHero(server,(Unity.Mathematics.float3)tourPath[wing].Foot,now,0);
            FlightPicture(tourPath[wing].Eye,tourPath[wing].Turn,$"tour-{wing:D5}",400+wing/60f,0,wing == tourPath.Count-1);
            return ++wing >= tourPath.Count;
        }

        private bool ShootMist(double now, EntityManager server)
        {
            const int rest = 40;
            if (wing < 0)
            {
                mist = FindFirstObjectByType<FloorMist>();
                MistTour.Dump(mist.Ground,Path.Combine(folder,"ground.bin"));
                foreach (var room in FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => !t.parent && t.name.Contains("Room")))
                    Debug.Log($"[RaidSample] room {room.name} {room.position}");
            }
            int shot = ++wing/rest;
            if (shot >= mistShots.Count) return true;
            var at = mistShots[shot];
            var eye = new Vector3(at[0],at[1],at[2]);
            if (wing%rest == 0) PlaceHero(server,eye+Vector3.down*1.65f,now,60);
            // The lamps of the view need a few frames.
            mistOff = wing%rest == rest-1;
            view.transform.SetPositionAndRotation(eye,Quaternion.Euler(at[4],at[3],0));
            if (wing%rest >= rest-2) FlightPicture(eye,Quaternion.Euler(at[4],at[3],0),$"shot{shot:D2}-{(mistOff ? "off" : "on")}",400,mistOff ? 0 : leg = shot+1,false);
            return false;
        }

        // The view from a flying camera, without the hero and the HUD. A cost floor above 0 measures the mist first.
        private void FlightPicture(Vector3 eye, Quaternion turn, string name, float clock, int costFloor, bool last)
        {
            var wasEye = view.transform.position;
            var wasTurn = view.transform.rotation;
            var active = RenderTexture.active;
            var body = actor.GetComponentsInChildren<Renderer>().Where(r => !r.forceRenderingOff).ToArray();
            var hud = FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.enabled).ToArray();
            try
            {
                foreach (var part in body) part.forceRenderingOff = true;
                foreach (var canvas in hud) canvas.enabled = false;
                mist.Clock = clock;
                view.transform.SetPositionAndRotation(eye,turn);
                if (costFloor > 0) MistCost(costFloor);
                mist.enabled = !mistOff;
                view.Render();
                SavePicture(target,Path.Combine(folder,name+".jpg"));
            }
            finally
            {
                foreach (var part in body) if (part) part.forceRenderingOff = false;
                foreach (var canvas in hud) if (canvas) canvas.enabled = true;
                RenderTexture.active = active;
                mist.enabled = true;
                mist.Clock = null;
                // The game hides bodies and lamps outside its camera. It has to see the flight, so the camera stays until the next frame.
                if (last) view.transform.SetPositionAndRotation(wasEye,wasTurn);
            }
        }

        private int switchStep = -1, switched;
        private double switchAt;
        private bool mistWanted = true;
        private Color32[] mistBefore, mistFirst;
        private readonly List<string> switchShots = new();
        private float mistLeast = float.MaxValue, mistDrift;

        // J, a click on the switch, J again. Floors 1 and 2 end on the other choice than they started with.
        private bool SwitchMist(double now, EntityManager server, int floor)
        {
            void Require(bool ok, string what) { if (!ok) throw new InvalidOperationException($"Mist switch, floor {floor}, turn {switched}: {what}"); }
            InputSystem.QueueStateEvent(keyboard,new KeyboardState());
            if (switchStep < 0)
            {
                mist = FindFirstObjectByType<FloorMist>();
                Require(mist,"no mist");
                MistTour.Dump(mist.Ground,Path.Combine(folder,$"ground{floor}.bin"));
                Require(mist.Amount > 0 == mistWanted,"the choice did not come down from the floor above");
                Require(!RenderSettings.fog,"distance fog is still on");
                var grid = ReadOne<NavGrid>(server);
                var way = flights.FirstOrDefault(f => f.Floor == floor);
                var hero = ReadOne<Emberdelve.Components.ConnectionState>(server).Character;
                flight.Clear();
                PlanFlight(grid,way.From > 0 ? way.From : grid.Index(server.GetComponentData<LocalTransform>(hero).Position),way.To);
                Require(flight.Count > 0,"no way to look along");
                PlaceHero(server,flight[0].Cell,now,40);
                using var input = game.Clients[0].EntityManager.CreateEntityQuery(ComponentType.ReadWrite<SliceControl>());
                var controls = input.GetSingleton<SliceControl>();
                controls.Aim.x = LongestView(grid,flight[0].Cell);
                controls.Aim.y = 14;
                input.SetSingleton(controls);
                switched = switchStep = 0;
                switchShots.Clear();
                mistLeast = float.MaxValue;
                mistDrift = 0;
                switchAt = now+2;
                return false;
            }
            if (now < switchAt)
            {
                // A running record of the switch, apart from the compared pictures.
                if (now < switchAt-1.2) return false;
                view.Render();
                SavePicture(target,Path.Combine(folder,$"live{floor}-{switchShots.Count:D4}.jpg"));
                switchShots.Add(FormattableString.Invariant($"{switchShots.Count},{now:F4}"));
                return false;
            }
            switchAt = now+1.2;
            var window = GameObject.Find("CisternControls/EffectsPanel");
            switch (switchStep++)
            {
                case 0:
                    mistBefore = MistPicture(floor,"game");
                    if (switched == 0) mistFirst = mistBefore;
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.J));
                    return false;
                case 1:
                    Require(window,"J did not open the panel");
                    MistPicture(floor,"panel");
                    var toggle = window.transform.Find("Fog/Toggle").GetComponent<Toggle>();
                    Require(toggle.isOn == mistWanted,"the panel shows another state");
                    UnityEngine.EventSystems.ExecuteEvents.Execute(toggle.gameObject,
                        new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { button = UnityEngine.EventSystems.PointerEventData.InputButton.Left },
                        UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
                    mistWanted = !mistWanted;
                    Require(mist.Amount > 0 == mistWanted,"the click did not reach the mist");
                    return false;
                case 2:
                    MistPicture(floor,"clicked");
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.J));
                    return false;
            }
            Require(!window,"J did not close the panel");
            string prefix = "Emberdelve.SceneEffects.v1."+UnityEngine.Hash128.Compute(folder)+".";
            Require(PlayerPrefs.GetInt(prefix+"Fog.on",-1) == (mistWanted ? 1 : 0),"the choice was not saved");
            var after = MistPicture(floor,"after");
            float change = Difference(mistBefore,after);
            mistLeast = Mathf.Min(mistLeast,change);
            if (switched == 1) mistDrift = Difference(mistFirst,after);
            Debug.Log(FormattableString.Invariant($"[RaidSample] mist switch floor={floor} turn={switched} on={mistWanted} change={change:F2}"));
            switchStep = 0;
            if (++switched < (floor == 3 ? 2 : 3)) return false;
            Debug.Log(FormattableString.Invariant($"[RaidSample] mist switch floor={floor} passed: least change={mistLeast:F2}, same choice again={mistDrift:F2}"));
            Require(mistLeast > 2*mistDrift && mistLeast > .5f,"the picture did not follow the switch");
            File.WriteAllLines(Path.Combine(folder,$"live{floor}.csv"),switchShots);
            switchStep = -1;
            return true;
        }

        // The heading with the most open floor ahead.
        private static float LongestView(NavGrid grid, int cell)
        {
            ref var nodes = ref grid.Graph.Value.Nodes;
            var from = grid.Center(cell);
            float best = 0, longest = -1;
            for (float yaw = 0; yaw < 360; yaw += 10)
            {
                var way = (Unity.Mathematics.float3)(Quaternion.Euler(0,yaw,0)*Vector3.forward);
                float far = 0;
                while (far < 25)
                {
                    int next = grid.Index(from+way*(far+.4f));
                    if (next < 0 || !nodes[next].Walkable || Mathf.Abs(nodes[next].Height-from.y) > 1) break;
                    far += .4f;
                }
                if (far > longest) { longest = far; best = yaw; }
            }
            return best;
        }

        // The mist holds still in the compared pictures, so only the switch can change it.
        private Color32[] MistPicture(int floor, string name)
        {
            mist.Clock = 300;
            view.Render();
            mist.Clock = null;
            SavePicture(target,Path.Combine(folder,$"switch{floor}-{switched}-{name}.jpg"));
            var prior = RenderTexture.active;
            var small = RenderTexture.GetTemporary(320,180,0);
            Graphics.Blit(target,small);
            RenderTexture.active = small;
            var copy = new Texture2D(320,180,TextureFormat.RGB24,false);
            copy.ReadPixels(new Rect(0,0,320,180),0,0,false);
            RenderTexture.active = prior;
            RenderTexture.ReleaseTemporary(small);
            var pixels = copy.GetPixels32();
            Destroy(copy);
            return pixels;
        }

        // Mean difference of a colour channel, 0 to 255.
        private static float Difference(Color32[] a, Color32[] b)
        {
            double sum = 0;
            for (int i = 0; i < a.Length; ++i) sum += Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b);
            return (float)(sum/a.Length/3);
        }

        private bool FinishSmooth()
        {
            if (!smooth) return true;
            AsyncGPUReadback.WaitAllRequests();
            while (System.Threading.Volatile.Read(ref encoding) > 0) System.Threading.Thread.Sleep(1);
            Debug.Log($"[RaidSample] video pictures={shots.Count-1} lost={lostPictures} waits={videoWaits}");
            return lostPictures == 0;
        }

        private void Capture(double elapsed, string chapter)
        {
            if (smooth) { CaptureSmooth(elapsed,chapter); return; }
            if (elapsed < next) return;
            if (manual && (inventoryInput || impactInput))
            {
                var stageCamera = GameObject.Find("InventoryPreviewStage/PortraitCamera");
                if (stageCamera && stageCamera.TryGetComponent<Camera>(out var portrait) && portrait.isActiveAndEnabled)
                    portrait.Render();
            }
            if (overlay) overlay.Render();
            next = elapsed + (impactInput && (elapsed < 9 || elapsed >= 42 && elapsed < 49) ? 1.0/40 : 1.0/15);
            var prior = RenderTexture.active;
            try
            {
                if (!texture) texture = new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                RenderTexture.active = overlay ? overlay.targetTexture : target;
                texture.ReadPixels(new Rect(0,0,target.width,target.height),0,0,false);
                int number = shots.Count-1;
                File.WriteAllBytes(Path.Combine(folder,$"image-{number:D4}.jpg"),texture.EncodeToJPG(90));
                shots.Add(FormattableString.Invariant($"{number},{elapsed:F6},{chapter}"));
                if (manual && impactInput && chapter == "hit" && elapsed >= .45 && elapsed <= 2.15)
                    SideView("impact", number);
                if (manual && impactInput && (chapter == "rapid" || chapter == "torch" && elapsed >= 50.55))
                    SideView(chapter,number);
                if (manual && impactInput && chapter == "floor" && elapsed >= 53.55 && elapsed < 54.85)
                    SideView(chapter,number);
                if (manual && (archerInput || inventoryInput))
                {
                    if (chapter == "repeat" && elapsed >= 4.67) SideView("bow", number);
                    if (chapter == "potion" && elapsed >= 8.15) SideView("vial", number);
                    if (chapter == "bandage" && elapsed >= 12.73) SideView("linen", number);
                }
            }
            finally { RenderTexture.active = prior; }
        }

        private readonly HashSet<string> sideViews = new();
        private readonly List<(Transform part, Vector3 position, Quaternion rotation)> pairedParts = new();
        private int pairedFrames, pairedHandPoints;
        private float pairedMetres, pairedDegrees;
        private void RememberPose()
        {
            pairedParts.Clear();
            var animator = actor.GetComponentsInChildren<Animator>().First(a => a.isHuman);
            var main = actor.GetComponentsInChildren<Transform>().First(t => t.name == "RemoteMainHand");
            void Include(Transform root)
            {
                foreach (var t in root.GetComponentsInChildren<Transform>())
                    pairedParts.Add((t,t.position,t.rotation));
            }
            Include(animator.GetBoneTransform(HumanBodyBones.LeftHand));
            Include(animator.GetBoneTransform(HumanBodyBones.RightHand));
            pairedHandPoints += pairedParts.Count;
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            pairedParts.Add((head,head.position,head.rotation));
            Include(main);
        }

        private void ComparePose()
        {
            // Same simulation tick, no interpolation or reposing between cameras.
            // This also checks the weapon against both wrists and every finger joint.
            ++pairedFrames;
            foreach (var (part, position, rotation) in pairedParts)
            {
                pairedMetres = Mathf.Max(pairedMetres, Vector3.Distance(position,part.position));
                pairedDegrees = Mathf.Max(pairedDegrees, Quaternion.Angle(rotation,part.rotation));
            }
        }

        // Re-render this exact frame with only the camera moved. No second pose evaluation.
        private void SideView(string name, int frame)
        {
            if ((name != "impact" && name != "rapid" && name != "torch" && name != "floor" && !sideViews.Add(name)) || !actor.TryGetComponent<ISlicePose>(out var pose)) return;
            var eye = view.transform.position;
            var turn = view.transform.rotation;
            var centre = eye + turn * new Vector3(0,-.17f,.26f);
            var point = centre + turn * new Vector3(.94f,.03f,.32f);
            if (name == "floor")
            {
                var heading = Quaternion.Euler(0f,turn.eulerAngles.y,0f);
                centre = eye + heading * new Vector3(0,-.07f,.20f);
                // The right-hand camera would sit inside the room's south wall.
                point = centre + new Vector3(1.19f,.82f,.75f);
            }
            if (name == "impact")
            {
                centre = eye + turn * new Vector3(0,-.18f,.76f);
                point = centre + turn * new Vector3(1.82f,.06f,.22f);
            }
            try
            {
                if (impactInput) RememberPose();
                pose.CameraEye(false,out _);
                view.transform.SetPositionAndRotation(point,Quaternion.LookRotation(centre-point));
                view.Render();
                if (impactInput) ComparePose();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0,0,target.width,target.height),0,0,false);
                File.WriteAllBytes(Path.Combine(folder,$"side-{name}-{frame:D4}.jpg"),texture.EncodeToJPG(94));
            }
            finally
            {
                pose.CameraEye(true,out _);
                view.transform.SetPositionAndRotation(eye,turn);
            }
        }

        // Dedicated graphics run, separate from gameplay frame statistics.
        // Set up an already cleared gate like NetEcsEscape. From the G hold
        // onward only the game drives transit, assembly and admission.
        private bool descent;
        private int sourceFloor = 1, descentStep;
        private int curtainFrames;
        private double firstHold;
        private double placedAt, arrivedAt;
        private int arrivalRender;
        private struct Crossing
        {
            public int source, frame, pictures, server, client, collections;
            public double ms, renderMs, sinceHold;
            public long draws, triangles;
            public uint built, visible;
            public bool active;
        }
        private List<Crossing> crossings;

        private static T ReadOne<T>(EntityManager em) where T : unmanaged, IComponentData
        {
            using var q = em.CreateEntityQuery(ComponentType.ReadOnly<T>());
            return q.GetSingleton<T>();
        }

        private void Descend(double now)
        {
            var server = game.Server.EntityManager;
            var client = game.Clients[0].EntityManager;
            if (descentStep == 0)
            {
                if (now-start < 4 || rendered < 10) return;
                if (mistReview && sourceFloor == 1)
                {
                    if (mistShots != null) { if (ShootMist(now,server)) Stop(0); return; }
                    if (mistTour) { if (TourMist(now,server)) Stop(0); return; }
                    if (!flown && !(flown = Fly(now,server,1))) return;
                    if (flights.Count > 0 && flights.All(f => f.Floor == 1)) { Stop(0); return; }
                    if (!SwitchMist(now,server,1)) return;
                }
                using var timer = server.CreateEntityQuery(ComponentType.ReadWrite<RaidClock>());
                var clock = timer.GetSingleton<RaidClock>();
                if (!clock.Started.IsValid || clock.Floor != sourceFloor || clock.Expired)
                    throw new InvalidOperationException("Unexpected source floor");
                clock.Started = ReadOne<NetworkTime>(server).ServerTick;
                clock.Started.Subtract((uint)(clock.DurationTicks*3/4));
                timer.SetSingleton(clock);
                descentStep = 1;
                return;
            }
            if (descentStep == 1)
            {
                if (ReadOne<DescentPortal>(server).Groups == 0) return;
                var point = ReadOne<NavGrid>(server).Center(ReadOne<GateSites>(server).A);
                using var nearby = server.CreateEntityQuery(new EntityQueryDesc {
                    All = new [] { ComponentType.ReadOnly<DamageEvent>() },
                    Any = new [] { ComponentType.ReadOnly<Emberdelve.Components.EnemyBrain>(), ComponentType.ReadOnly<BotTag>() }
                });
                using var threats = nearby.ToEntityArray(Allocator.Temp);
                var tick = ReadOne<NetworkTime>(server).ServerTick;
                foreach (var enemy in threats)
                {
                    var at = server.GetComponentData<LocalTransform>(enemy).Position;
                    if (Unity.Mathematics.math.distance(at,point) <= 24)
                        server.GetBuffer<DamageEvent>(enemy).Add(new DamageEvent {
                            Tick = tick, Point = at+Unity.Mathematics.math.up(), Amount = 10000 });
                }
                var entity = ReadOne<Emberdelve.Components.ConnectionState>(server).Character;
                var pose = server.GetComponentData<LocalTransform>(entity);
                pose.Position = point + new Unity.Mathematics.float3(0,.03f,0);
                server.SetComponentData(entity,pose);
                if (sourceFloor == 1) TraceLoop();
                placedAt = now;
                descentStep = 2;
                return;
            }
            if (descentStep == 2)
            {
                if (now-placedAt < 1) return;
                previous = rendered;
                start = last = now;
                if (sourceFloor == 1) firstHold = now;
                curtainFrames = 0;
                descentStep = 3;
            }
            else
            {
                // The final sample calls Stop, which disposes the client world.
                // Release the query before testing for a completed transition.
                RaidSnapshot raid;
                bool live;
                using (var snapshot = client.CreateEntityQuery(typeof(GhostOwnerIsLocal),typeof(RaidSnapshot)))
                    live = snapshot.TryGetSingleton(out raid) && raid.Phase == RaidPhase.Running;
                uint built = ReadOne<FloorBuilt>(server).Fingerprint;
                uint visible = ReadOne<FloorBuilt>(client).Fingerprint;
                var transit = ReadOne<FloorTransit>(server);
                int number = ReadOne<RaidClock>(server).Floor;
                if (transit.TimedOut || descentStep == 3 && now-start > 65) throw new TimeoutException("Floor "+sourceFloor+" transit");
                crossings.Add(new Crossing {
                    source = sourceFloor, frame = Time.frameCount, pictures = rendered-previous,
                    server = number, client = raid.Floor, collections = GC.CollectionCount(0),
                    ms = (now-last)*1000, renderMs = submission, sinceHold = now-start,
                    draws = Read(draws), triangles = Read(tris),
                    built = built, visible = visible, active = transit.Active
                });
                previous = rendered;
                last = now;
                bool blocked = client.IsComponentEnabled<InputLocked>(clientPlayer);
                if (game.ChangingFloor)
                {
                    if (!blocked) throw new InvalidOperationException("Input active during descent");
                    ++curtainFrames;
                }
                if (record && !mistReview && descentStep == 3)
                    Capture(now-firstHold,game.ChangingFloor ? "loading"+(sourceFloor+1) : "approach"+sourceFloor);
                if (descentStep == 3 && !transit.Active && !game.ChangingFloor && !blocked && live && number == sourceFloor+1 &&
                    raid.Floor == number && visible == built)
                {
                    arrivedAt = now;
                    arrivalRender = rendered;
                    descentStep = 4;
                }
                if (descentStep == 4 && record && !mistReview)
                    Capture(now-firstHold, "floor"+number);
                if (descentStep == 4 && now-arrivedAt >= 2 && rendered-arrivalRender >= 10)
                {
                    if (!live || raid.Floor != number || visible != built || !actor || curtainFrames == 0 || game.ChangingFloor || blocked && !mistReview)
                        throw new InvalidOperationException("Arrival did not persist");
                    if (mistReview)
                    {
                        if (!worked && !(worked = SwitchMist(now,server,number))) return;
                        if (!Fly(now,server,number)) return;
                        worked = false;
                    }
                    Debug.Log($"[RaidSample] floor={number} holdToReady={arrivedAt-start:F3} loadingFrames={curtainFrames} renderedAfter={rendered-arrivalRender}");
                    if (++sourceFloor == 3)
                    {
                        using var file = new StreamWriter(Path.Combine(folder,"floors.csv"));
                        file.WriteLine("from,frame,rendered,serverFloor,clientFloor,gc,ms,manualSubmitMs,sinceHold,serverMap,clientMap,transit,draws,triangles");
                        foreach (var f in crossings)
                            file.WriteLine(FormattableString.Invariant($"{f.source},{f.frame},{f.pictures},{f.server},{f.client},{f.collections},{f.ms:F4},{f.renderMs:F4},{f.sinceHold:F6},{f.built},{f.visible},{f.active},{f.draws},{f.triangles}"));
                        Stop(0);
                        return;
                    }
                    start = now;
                    descentStep = 0;
                    return;
                }
            }
            var keys = new KeyboardState();
            if (descentStep == 3) keys.Press(Key.G);
            InputSystem.QueueStateEvent(keyboard,keys);
        }

        private void Commands(double t)
        {
            var keys = new KeyboardState();
            double phase = t % 10;
            if (t >= 0)
            {
                if (phase < 1.15) keys.Press(Key.S);
                else if (phase < 2.15) keys.Press(Key.D);
                else if (phase < 3.15) keys.Press(Key.A);
                else if (phase < 4.30) keys.Press(Key.W);
            }
            InputSystem.QueueStateEvent(keyboard,keys);
            InputSystem.QueueStateEvent(mouse,new MouseState {
                position = new Vector2(Screen.width/2f,Screen.height/2f),
                buttons = (ushort)(t >= 0 && phase > 4.55 && phase < 8.3 ? 1 : 0)
            });
        }

        private Transform mob, bot;
        private SlicePresentation watched;
        private void Observe()
        {
            {
                var client = game.Clients[0];
                var em = client.EntityManager;
                watched = client.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
                using var nav = em.CreateEntityQuery(typeof(NavGrid));
                using var rooms = em.CreateEntityQuery(typeof(RoomPlacement),typeof(RoomVisibility));
                using var actors = em.CreateEntityQuery(typeof(ViewId),typeof(LocalTransform),typeof(Health));
                var grid = nav.GetSingleton<NavGrid>();
                using var active = rooms.ToComponentDataArray<RoomPlacement>(Allocator.Temp);
                using var bodies = actors.ToEntityArray(Allocator.Temp);
                int visible = 0;
                foreach (var room in active) visible |= 1 << room.Cell;
                float mobDistance = float.MaxValue, botDistance = float.MaxValue;
                foreach (var body in bodies)
                {
                    if (em.GetComponentData<Health>(body).Value <= 0) continue;
                    var item = watched.Instances[em.GetComponentData<ViewId>(body).Value];
                    if (!item.Object || item.Object.transform == actor) continue;
                    var position = em.GetComponentData<LocalTransform>(body).Position;
                    int cell = grid.Index(position);
                    if (cell < 0) continue;
                    float distance = ((Vector3)position-actor.position).sqrMagnitude;
                    if ((visible & (1 << grid.Room(cell))) == 0) distance += 100000;
                    if ((item.Prefab == 2 || item.Monster != null) && distance < mobDistance) { mobDistance = distance; mob = item.Object.transform; }
                    if ((item.Prefab == 1 || item.Prefab == 3) && distance < botDistance)
                    { botDistance = distance; bot = item.Object.transform; }
                }
                watched.ObserverTarget = bot;
            }
            Debug.Log($"[RaidSample] observer mob={mob?.name} at={mob?.position} bot={bot?.name} at={bot?.position}");
        }

        private readonly HashSet<string> observed = new();
        private void ObserveMonsterActions()
        {
            // Read only during the camera tour. Do not assign targets or alter damage.
            var em = game.Server.EntityManager;
            using var query = em.CreateEntityQuery(typeof(Emberdelve.Components.EnemyBrain),typeof(AttackChoice));
            using var actors = query.ToEntityArray(Allocator.Temp);
            foreach (var enemy in actors)
            {
                var kind = em.GetComponentData<Emberdelve.Components.EnemyBrain>(enemy).Stats.Kind;
                var attack = em.GetComponentData<AttackChoice>(enemy);
                void Mark(string action)
                {
                    if (observed.Add(kind+" "+action)) Debug.Log($"[RaidSample] observed {kind} {action}");
                }
                if (attack.Wake > 0) Mark("waking");
                if (watched != null)
                {
                    foreach (var entry in watched.Instances)
                        if (entry.Monster != null && ViewPrefabId.Role(entry.Prefab) == kind && entry.Object &&
                            entry.Object.activeInHierarchy && entry.Object.transform.Find("Attack_Telegraph") is Transform warning &&
                            warning.gameObject.activeInHierarchy) Mark("client warning");
                }
                if (tourRoles.Length == 1 && kind == Rules.CryptPostPlan.Kind.Widow && attack.Swing.IsValid &&
                    em.HasComponent<LocalTransform>(attack.Victim))
                {
                    var delta = em.GetComponentData<LocalTransform>(attack.Victim).Position-em.GetComponentData<LocalTransform>(enemy).Position;
                    float gap = Mathf.Sqrt(delta.x*delta.x+delta.z*delta.z);
                    Debug.Log($"[RaidSample] Widow move={attack.Variant} windup={attack.Windup} committed={attack.Committed} gap={gap:F3}m");
                }
                if (attack.Alarmed) Mark("alarm");
                if (attack.Windup > 0) Mark("windup "+attack.Variant);
                if (attack.Committed) Mark("committed "+attack.Variant);
                if (attack.Recoil.IsValid) Mark("wall "+attack.Variant);
                foreach (var contact in em.GetBuffer<MeleeContact>(enemy,true))
                    if (contact.Sent) Mark("contact "+attack.Variant+" "+contact.Hit.Zone);
                if (em.GetComponentData<Emberdelve.Components.EnemyBrain>(enemy).Retreating) Mark("retreat");
                if (!em.GetBuffer<ProjectileState>(enemy,true).IsEmpty) Mark("projectile");
                if (attack.Burst.IsValid) Mark("burst");
            }
        }

        private void MonsterTour(double seconds)
        {
            if (seconds >= next) ObserveMonsterActions();
            int role = Mathf.Clamp((int)(seconds/chapterSeconds),0,tourRoles.Length-1);
            if (role != lastRole)
            {
                lastRole = role;
                var kind = tourRoles[role];
                var client = game.Clients[0];
                watched = client.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
                var subject = watched.Instances.FirstOrDefault(x => x.Monster != null && x.Object &&
                    ViewPrefabId.Role(x.Prefab) == kind && (x.Hidden || x.Object.activeSelf) && !x.Frame.Dead);
                if (subject == null) throw new InvalidOperationException("No live client view for "+kind);
                mob = watched.ObserverTarget = subject.Object.transform;
                currentRole = mob.name;
                Debug.Log($"[RaidSample] inspecting {currentRole}");
            }
            FrameSubject(mob);
        }

        private void FrameSubject(Transform subject)
        {
            if (subject)
            {
                var at = subject.position+Vector3.up*1.1f;
                var delta = subject.forward*1.95f + subject.right*1.9f + Vector3.up*.46f;
                if (Physics.Raycast(at,delta.normalized,out var hit,delta.magnitude,~0,QueryTriggerInteraction.Ignore) &&
                    hit.distance > .75f) delta = delta.normalized*(hit.distance-.12f);
                view.transform.SetPositionAndRotation(at+delta,Quaternion.LookRotation(-delta));
            }
        }

        // A separate graphics-only pass. Start at the real spawn before combat can
        // change the route. Apply the same heading via each game's mouse input.
        private float yaw;
        private Camera overlay;
        private void PrepareHud()
        {
            var canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            Canvas hud = canvases.FirstOrDefault(c => c.name == "Emberdelve_Hud" && c.enabled);
            if (!hud || !hud.transform.Find("HudRoot/ClassLabel") || !hud.transform.Find("HudRoot/SkillBar"))
                throw new InvalidOperationException("The shared raid HUD is missing");
            // Camera.Render in batch omits screen-space overlays. For screenshots draw
            // both UI canvases after the dungeon's post-processing, as in a desktop window.
            // Timed runs keep a single render and include the widgets in both modes.
            if (look)
            {
                overlay = new GameObject("Sample HUD").AddComponent<Camera>();
                overlay.enabled = false;
                overlay.clearFlags = CameraClearFlags.SolidColor;
                overlay.backgroundColor = Color.black;
                overlay.cullingMask = LayerMask.GetMask("UI");
                overlay.targetTexture = new RenderTexture(target.descriptor);
                overlay.allowHDR = overlay.allowMSAA = false;
                overlay.farClipPlane = 2;
                overlay.transform.position = Vector3.down*500;
                // URP may discard the previous colour buffer between separate base cameras.
                // Present the original camera texture as the bottom canvas at native resolution.
                var background = new GameObject("Sample camera image",typeof(RectTransform),typeof(Canvas));
                background.layer = LayerMask.NameToLayer("UI");
                background.transform.SetParent(overlay.transform,false);
                var canvas = background.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = overlay;
                canvas.sortingOrder = -1000;
                canvas.planeDistance = 1.5f;
                var image = new GameObject("Game",typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
                image.gameObject.layer = background.layer;
                image.transform.SetParent(canvas.transform,false);
                image.rectTransform.anchorMin = image.rectTransform.offsetMin = Vector2.zero;
                image.rectTransform.anchorMax = Vector2.one;
                image.rectTransform.offsetMax = Vector2.zero;
                image.texture = target;
            }
            foreach (var canvas in canvases)
            {
                if (canvas != hud && canvas.name != "CisternControls" && !((inventoryInput || impactInput) && canvas.name == "QuickAccessWheelCanvas")) continue;
                if (look) foreach (var child in canvas.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = LayerMask.NameToLayer("UI");
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = look ? overlay : view;
                canvas.planeDistance = look ? 1f : view.nearClipPlane+.002f;
            }
            if (!look) return;
            Canvas.ForceUpdateCanvases();
            yaw = view.transform.eulerAngles.y;
            var effects = FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None);
            Debug.Log($"[RaidSample] look yaw={yaw} eye={view.transform.position} hud={hud.name} particles={effects.Length} fog={effects.Count(x=>x.name.Contains("fog"))} fires={effects.Count(x=>x.name.Contains("Flame"))}");
        }

        // Exercise the same menu and capture the values the camera actually drew.
        private bool compareEffects;
        private int effectStep;
        private void Observe(string phase)
        {
            var data = view.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            var stack = VolumeManager.instance.stack;
            var grain = stack.GetComponent<UnityEngine.Rendering.Universal.FilmGrain>();
            var bloom = stack.GetComponent<UnityEngine.Rendering.Universal.Bloom>();
            var grade = stack.GetComponent<UnityEngine.Rendering.Universal.ColorAdjustments>();
            var tone = stack.GetComponent<UnityEngine.Rendering.Universal.Tonemapping>();
            var lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            var active = lights.Where(l=> l.enabled && l.type == LightType.Point).ToArray();
            var surfaces = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            var fog = surfaces.First(r=>r.name == "Mist" && r.enabled && r.sharedMaterial.HasProperty("_AOAmount"));
            var block = new MaterialPropertyBlock();
            fog.GetPropertyBlock(block);
            float oldFog = block.GetFloat("_FogAmount");
            float mist = FindFirstObjectByType<FloorMist>().Amount;
            var wall = surfaces.First(r=>r.name == "Architecture" && r.sharedMaterials.Length > 1);
            wall.GetPropertyBlock(block,0);
            float noise = block.GetFloat("_NoiseAmount");
            var moon = lights.First(l=>l.type == LightType.Directional && l.enabled);
            string prefix = "Emberdelve.SceneEffects.v1."+UnityEngine.Hash128.Compute(folder)+".";
            int saved = PlayerPrefs.GetInt(prefix+"Fog.on",-1);
            Debug.Log($"[RaidFX] {phase} hdr={view.allowHDR} post={data.renderPostProcessing} depth={data.requiresDepthTexture} dither={data.dithering} far={view.farClipPlane} lights={active.Length} shadowCasters={active.Count(l=>l.shadows!=LightShadows.None)} moon={moon.shadowStrength} fog={mist} noise={noise} oldFog={oldFog} grain={grain.intensity.value}/{grain.response.value} bloom={bloom.intensity.value} exposure={grade.postExposure.value} tone={tone.mode.value} fogSaved={saved}");
        }

        private void EffectsTour(double t)
        {
            if (t >= 6) { Walk(t); return; }
            var keys = new KeyboardState();
            switch (effectStep)
            {
                case 0 when t >= .9:
                    Observe("base");
                    effectStep++;
                    break;
                case 1 when t >= 1.35:
                case 3 when t >= 2.85:
                case 5 when t >= 4.2:
                case 7 when t >= 5.25:
                    keys.Press(Key.J);
                    effectStep++;
                    break;
                case 2 when t >= 2:
                    foreach (var name in new[] {"Fog","Noise","Shadows","Bloom"})
                        GameObject.Find("CisternControls/EffectsPanel/"+name+"/Toggle").GetComponent<Toggle>().isOn = false;
                    effectStep++;
                    break;
                case 4 when t >= 3.65:
                    Observe("off");
                    effectStep++;
                    break;
                case 6 when t >= 4.8:
                    if (!Click("CisternControls/EffectsPanel/Reset")) throw new InvalidOperationException("Effects reset");
                    effectStep++;
                    break;
                case 8 when t >= 5.85:
                    Observe("restored");
                    effectStep++;
                    break;
            }
            InputSystem.QueueStateEvent(keyboard,keys);
        }

        // Solo only. Seed a pickup and missing health on the isolated sample profile.
        // Every interaction after that goes through the normal owner UI and server RPC.
        private bool cryptStairs, reachedCrypt, climbedOut;
        private Transform pyramid;
        private void CryptWalk(double t)
        {
            var server = game.Server.EntityManager;
            var client = game.Clients[0].EntityManager;
            var pose = server.GetComponentData<LocalTransform>(owner);
            if (!pyramid)
            {
                var rooms = GameObject.Find("Crypt · client").transform;
                pyramid = rooms.Find("Pyramid");
                if (!pyramid) throw new InvalidOperationException("No Pyramid in this layout");
                pose.Position = pyramid.TransformPoint(new Vector3(12,.04f,11.9f));
                server.SetComponentData(owner,pose);
                Debug.Log($"[RaidSample] Pyramid origin={pyramid.position} turns={pyramid.eulerAngles.y}");
            }
            Vector3 at = pyramid.InverseTransformPoint(pose.Position);
            if (!reachedCrypt && at.z < 3.45f && at.y < -3.8f)
            {
                reachedCrypt = true;
                Debug.Log($"[RaidSample] crypt landing at {at:F2} t={t:F2}");
            }
            if (reachedCrypt && !climbedOut && at.z > 10.96f && at.y > -.05f)
            {
                climbedOut = true;
                Debug.Log($"[RaidSample] crypt return at {at:F2} t={t:F2}");
            }
            using var input = client.CreateEntityQuery(ComponentType.ReadWrite<SliceControl>());
            var controls = input.GetSingleton<SliceControl>();
            bool back = t > 5.2;
            controls.Aim.x = pyramid.eulerAngles.y + (back ? 0f : 180f);
            controls.Aim.y = back ? -6 : at.z > 5 ? 41 : 5;
            input.SetSingleton(controls);
            var keys = new KeyboardState();
            if ((t > 1 && !reachedCrypt && t < 4.7) || (t > 5.75 && !climbedOut && t < 10.7)) keys.Press(Key.W);
            InputSystem.QueueStateEvent(keyboard,keys);
            InputSystem.QueueStateEvent(mouse,new MouseState { position = new Vector2(Screen.width/2f,Screen.height/2f) });
            Capture(t,climbedOut ? "top" : back ? "ascent" : reachedCrypt ? "crypt" : "stairs");
        }

        private bool inventoryInput, seeded;
        private uint rapier, blade;
        private ulong sword;
        private int inventorySteps, initialBandages;
        private uint linen;
        private bool winding;
        private string swordKey;
        private float wounded;
        private bool placedRival, movedClock, sawGround, sawCorpse, sawBoundary;

        private void ObserveFloor(double t, EntityManager server, EntityManager client)
        {
            // Keep the actual camera, targeting ray, movement, death and zone systems.
            // Set up a nearby falling rival and skip the wait between shrink phases.
            var focus = client.GetComponentData<HoldProgress>(clientPlayer);
            using var input = client.CreateEntityQuery(ComponentType.ReadWrite<SliceControl>());
            var controls = input.GetSingleton<SliceControl>();
            var pose = server.GetComponentData<LocalTransform>(owner);
            if (t < 17.3)
            {
                controls.Aim.y = 64;
                sawGround |= focus.FocusNumber != 0 && focus.FocusBody == Entity.Null;
            }
            else if (t < 21)
            {
                controls.Aim.y = 35;
                if (!placedRival)
                {
                    using var bots = server.CreateEntityQuery(typeof(BotBrain),typeof(Health),typeof(LocalTransform));
                    using var rivals = bots.ToEntityArray(Allocator.Temp);
                    foreach (var e in rivals)
                    {
                        if (server.GetComponentData<Health>(e).Value <= 0) continue;
                        var rival = server.GetComponentData<LocalTransform>(e);
                        rival.Position = pose.Position + Unity.Mathematics.math.forward(pose.Rotation)*1.95f +
                            Unity.Mathematics.math.up()*.55f;
                        server.SetComponentData(e,rival);
                        server.GetBuffer<DamageEvent>(e).Add(new DamageEvent { Tick = ReadOne<NetworkTime>(server).ServerTick,
                            Amount = 10000, Point = rival.Position });
                        placedRival = true;
                        break;
                    }
                }
                sawCorpse |= focus.FocusBody != Entity.Null && focus.FocusNumber != 0;
            }
            else
            {
                var grid = ReadOne<NavGrid>(server);
                float side = grid.Width * grid.Pitch;
                float center = grid.Origin + side*.5f;
                var delta = new Vector2(pose.Position.x-center,pose.Position.z-center);
                // Face into the room from the outside so the spawn alcove cannot hide the curtain.
                controls.Aim.x = Mathf.Atan2(-delta.x,-delta.y)*Mathf.Rad2Deg;
                controls.Aim.y = 5;
                if (!movedClock)
                {
                    using var timer = server.CreateEntityQuery(ComponentType.ReadWrite<RaidClock>());
                    var clock = timer.GetSingleton<RaidClock>();
                    int lo = 0, hi = clock.DurationTicks - 5*SliceRoom.Hz;
                    while (hi > lo)
                    {
                        int mid = (lo+hi)/2;
                        if (Rules.RaidProgressRules.Radius(mid,clock.DurationTicks,side,out _) > delta.magnitude-1.6f)
                            lo = mid + 1;
                        else hi = mid;
                    }
                    clock.Started = ReadOne<NetworkTime>(server).ServerTick;
                    clock.Started.Subtract((uint)lo);
                    timer.SetSingleton(clock);
                    movedClock = true;
                }
                float radius = client.GetComponentData<RaidSnapshot>(clientPlayer).Radius;
                var curtain = GameObject.Find("Owner_ZoneBoundary");
                sawBoundary |= Mathf.Abs(radius - delta.magnitude) < 3 && curtain &&
                    curtain.TryGetComponent<MeshRenderer>(out var wall) && wall.enabled && wall.sharedMaterial.shader.isSupported;
            }
            input.SetSingleton(controls);
        }

        private void SeedInventory(EntityManager em)
        {
            var hp = em.GetComponentData<Health>(owner);
            hp.Value = hp.Max - 80;
            em.SetComponentData(owner,hp);
            wounded = hp.Value;
            var data = ReadOne<ItemRecipes>(em);
            ref var book = ref data.Book.Value;
            foreach (var row in em.GetBuffer<InventoryItem>(owner,true))
                if (book.Lookup(row.Item).Bandage)
                {
                    linen = row.Item;
                    initialBandages += row.Count;
                }
                else if (row.X == -1 && row.Y == 1)
                {
                    sword = row.Uid;
                    swordKey = book.Lookup(row.Item).Key.ToString();
                }
            for (int i = 0; i < book.Items.Length; i++)
            {
                var spec = book.Items[i];
                if (spec.Key.ToString() != "ember_fang_blade") continue;
                rapier = spec.Stack.Item;
                blade = spec.Weapon;
                var grant = new LootGrant { Stack = spec.Stack };
                grant.Stack.Rarity = 2;
                for (int j = 0; j < book.Tables.Length && grant.Properties.Length == 0; j++)
                for (int k = 0; k < book.Tables[j].Entries.Length; k++)
                {
                    ref var pool = ref book.Tables[j].Entries[k].Properties;
                    if (pool.Length == 0) continue;
                    grant.Affix = new ItemAffix { Property = pool[0].Id, Stat = pool[0].Stat, Value = 2 };
                    break;
                }
                em.GetBuffer<LootGrant>(owner).Add(grant);
                break;
            }
            if (sword == 0 || blade == 0) throw new InvalidOperationException("Missing starter sword or rapier");
            seeded = true;
        }

        private void InventoryInput(double t)
        {
            var em = game.Server.EntityManager;
            var client = game.Clients[0].EntityManager;
            if (!seeded) SeedInventory(em);
            var held = em.GetComponentData<WeaponState>(owner);
            var seen = client.GetComponentData<WeaponState>(clientPlayer);
            var use = client.GetComponentData<UtilityAppearance>(clientPlayer);
            var kit = client.GetComponentData<CombatKitRef>(clientPlayer);
            var keys = new KeyboardState();
            var mouseState = new MouseState { position = new Vector2(960,540) };
            var bag = GameObject.Find("Raid inventory/Inventory/Contents");
            bool open = ReadOne<SliceControl>(client).BagOpen;
            if ((t >= .25 && t < .45) || (t >= 2 && t < 2.2) || (t >= 3 && t < 3.2) || (t >= 6 && t < 6.2))
                keys.Press(Key.Tab);
            if (bag && open)
            {
                var at = bag.transform.Find(t < 2 || t >= 4.9 ? swordKey : "ember_fang_blade");
                if (at)
                {
                    mouseState.position = RectTransformUtility.WorldToScreenPoint(view,at.position);
                    if ((t >= 1 && t < 1.18) || (t >= 4.1 && t < 4.28)) mouseState.buttons = 2;
                    if (t >= 5.3 && t < 5.5) keys.Press(Key.Q);
                }
                if (t >= .6 && t < .9) inventorySteps |= 1;
                var tabs = bag.transform.parent.Find("InventoryTabs");
                if (t >= 1.28 && t < 1.7)
                {
                    var tab = tabs.Find("TabCharacter");
                    mouseState.position = RectTransformUtility.WorldToScreenPoint(view,tab.position);
                    if (t >= 1.4 && t < 1.61) mouseState.buttons = 1;
                }
                if (t > 1.7 && t < 2 && tabs.Find("StatsPane").gameObject.activeInHierarchy)
                    inventorySteps |= 64;
            }
            if (t > 2.4 && t < 3 && !open && held.Weapon == seen.Weapon && kit.Value.Value.VisualPreset == SliceLoadout.Fists)
                inventorySteps |= 2;
            if (t > 4.55 && held.Weapon == blade && seen.Weapon == blade)
                foreach (var item in em.GetBuffer<InventoryItem>(owner,true))
                    if (item.Item == rapier && item.X == -1 && item.Y == 1) inventorySteps |= 4;
            if (t > 6.5 && !open) inventorySteps |= 8;
            if ((t >= 6.6 && t < 7.15) || (t >= 9.7 && t < 10.3))
            {
                keys.Press(Key.Digit3);
                mouseState.position = new Vector2(Screen.width/2f,Screen.height/2f) +
                    (t < 8 ? new Vector2(0,170) : new Vector2(145,-85));
            }
            if ((t >= 7.4 && t < 7.6) || (t >= 10.6 && t < 10.8)) mouseState.buttons = 1;
            if (t >= 15.1 && t < 15.3) keys.Press(Key.Digit1);
            if (use.Start.IsValid) inventorySteps |= use.Interruptible ? 32 : 16;
            if (!winding && use.Start.IsValid && use.Interruptible)
                foreach (var part in actor.GetComponentsInChildren<Renderer>())
                    if (part.enabled && part.name == "Linen on forearm") winding = true;
            if (t >= 16) ObserveFloor(t,em,client);
            InputSystem.QueueStateEvent(keyboard,keys);
            InputSystem.QueueStateEvent(mouse,mouseState);
            Capture(t, t < 2 ? "unequip" : t < 3 ? "empty" : t < 4.9 ? "equip" : t < 6 ? "drop" :
                t < 7 ? "rapier" : t < 9.6 ? "potion" : t < 14.8 ? "bandage" : t < 16 ? "restored" :
                t < 17.3 ? "ground" : t < 21 ? "corpse" : "zone");
        }

        private bool InventoryPassed()
        {
            var em = game.Server.EntityManager;
            using var q = em.CreateEntityQuery(typeof(ContainerInfo),typeof(InventoryItem));
            using var entities = q.ToEntityArray(Allocator.Temp);
            int copies = 0, onFloor = 0;
            foreach (var e in entities)
                foreach (var row in em.GetBuffer<InventoryItem>(e,true))
                    if (row.Uid == sword)
                    {
                        copies++;
                        if (em.GetComponentData<ContainerInfo>(e).Kind == ContainerKind.Ground) onFloor++;
                    }
            float hp = em.GetComponentData<Health>(owner).Value;
            Debug.Log($"[RaidSample] inventory steps={inventorySteps} sword={sword} copies={copies} ground={onFloor} hp={wounded}->{hp}");
            Debug.Log($"[RaidSample] focus ground={sawGround} corpse={sawCorpse} boundary={sawBoundary}");
            int bandages = 0;
            foreach (var row in em.GetBuffer<InventoryItem>(owner,true)) if (row.Item == linen) bandages += row.Count;
            Debug.Log($"[RaidSample] bandages={initialBandages}->{bandages} winding={winding}");
            return inventorySteps == 127 && sawGround && sawCorpse && sawBoundary && winding && bandages == initialBandages-1 && copies == 1 && onFloor == 1 && hp > wounded;
        }

        // Isolated Solo profile only. Set up a stationary rival, an item at (4,0)
        // and a loaded backup. Use normal mouse, key, damage and inventory paths.
        private bool impactInput;
        private Entity rival;
        private Vector3 duel;
        private bool boltReady, bowReady, fallen;
        private float nockError = -1, corpseTime = -1;
        private bool corpseReplayed;
        private bool landed, reacted, slowed, marked, hitStopped, boltVisible, arrowVisible, searched, moved;
        private readonly List<string> impacts = new() {
            "time,hp,movement,impactAge,marker,raw,stop,weapon,loaded,range,trail,focus,container,x,y,offset,nockError,corpseTime" };

        private void PlaceRival(EntityManager server, Vector3 position)
        {
            var body = server.GetComponentData<LocalTransform>(rival);
            body.Position = position;
            server.SetComponentData(rival,body);
        }

        private void EquipSample(EntityManager server, bool bow)
        {
            var items = server.GetBuffer<InventoryItem>(owner);
            for (int i = items.Length-1; i >= 0; --i)
                if (items[i].X == -1 && items[i].Y == 12) items.RemoveAt(i);
            var data = ReadOne<ItemRecipes>(server);
            ref var book = ref data.Book.Value;
            for (int i = 0; i < book.Items.Length; ++i)
            {
                ref var spec = ref book.Items[i];
                string id = spec.Key.ToString();
                bool blade = !bow && rapier == 0 && id == "ember_fang_blade";
                if (!blade && id != (bow ? "hollow_bow" : "ember_crossbow")) continue;
                var stack = spec.Stack;
                stack.X = blade ? 4 : -1;
                stack.Y = blade ? 0 : 12;
                if (blade) rapier = stack.Item;
                else stack.Magazine = bow ? 8 : 1;
                server.GetBuffer<LootGrant>(owner).Add(new LootGrant { Stack = stack, Positioned = true });
            }
        }

        private void ImpactInput(double t)
        {
            var server = game.Server.EntityManager;
            var client = game.Clients[0].EntityManager;
            var keys = new KeyboardState();
            var mouseState = new MouseState { position = new Vector2(960,540) };
            using var input = client.CreateEntityQuery(ComponentType.ReadWrite<SliceControl>());
            var controls = input.GetSingleton<SliceControl>();
            controls.Aim.x = 18;
            controls.Aim.y = t < 2.4 ? 10 : t < 9 ? -2 : 36;
            input.SetSingleton(controls);
            Vector3 direction = Quaternion.Euler(0,18,0) * Vector3.forward;
            if (rival == Entity.Null)
            {
                using var bots = server.CreateEntityQuery(typeof(BotBrain),typeof(Health),typeof(LocalTransform));
                using var rivals = bots.ToEntityArray(Allocator.Temp);
                foreach (var e in rivals)
                {
                    if (server.GetComponentData<Health>(e).Value <= 0 ||
                        server.GetComponentData<CombatKitRef>(e).Value.Value.Preset != SliceLoadout.Archer) continue;
                    rival = e;
                    break;
                }
                if (rival == Entity.Null) throw new InvalidOperationException("No live archer for sparring");
                var brain = server.GetComponentData<BotBrain>(rival);
                brain.Leaving = true; // neutral command, no AI walk/guard in the capture lane
                server.SetComponentData(rival,brain);
                duel = actor.position + direction * 1.48f;
                PlaceRival(server,duel);
                EquipSample(server,false);
            }
            if (t >= 2.4 && !boltReady)
            {
                PlaceRival(server,duel + Vector3.right * 2.6f);
                boltReady = true;
            }
            if (t >= 5.35 && !bowReady)
            {
                EquipSample(server,true);
                bowReady = true;
            }
            if (t >= 9 && !fallen)
            {
                PlaceRival(server,duel);
                server.GetBuffer<DamageEvent>(rival).Add(new DamageEvent {
                    Tick = ReadOne<NetworkTime>(server).ServerTick, Amount = 10000, Point = duel });
                fallen = true;
            }

            if (t >= .91 && t < 1.09 || t >= 3.25 && t < 3.9 || t >= 6.35 && t < 8.15) mouseState.buttons = 1;
            if (t >= 2.6 && t < 2.78 || t >= 5.7 && t < 5.9) keys.Press(Key.Digit2);
            if (t >= 4.85 && t < 5.05 || t >= 8.8 && t < 8.97) keys.Press(Key.Digit1);
            if (t >= 10 && t < 12.5) keys.Press(Key.G);
            if (t >= 16.23 && t < 16.5 && controls.BagOpen) keys.Press(Key.Tab);

            var access = client.GetComponentData<ContainerAccess>(clientPlayer);
            var focus = client.GetComponentData<HoldProgress>(clientPlayer);
            var bag = GameObject.Find("Raid inventory/Inventory/Contents");
            bool inspecting = access.HasLoadout && access.Number != 0 && bag;
            searched |= inspecting;
            if (inspecting && t >= 13 && t < 14.8)
            {
                // Pick the middle cell and drag two columns left, two rows down.
                var centre = bag.transform;
                var from = new Vector3(-104,-90,0);
                var to = from + new Vector3(-96,-96,0);
                mouseState.position = RectTransformUtility.WorldToScreenPoint(view,centre.TransformPoint(
                    Vector3.Lerp(from,to,Mathf.InverseLerp(13.45f,14f,(float)t))));
                if (t >= 13.2 && t < 14.21) mouseState.buttons = 1;
            }
            if (inspecting && t >= 15 && t < 16)
            {
                mouseState.position = RectTransformUtility.WorldToScreenPoint(view,bag.transform.TransformPoint(
                    new Vector3(244,-90,0)));
                if (t >= 15.3 && t < 15.54) mouseState.buttons = 2;
            }
            InputSystem.QueueStateEvent(keyboard,keys);
            InputSystem.QueueStateEvent(mouse,mouseState);

            var pool = game.Clients[0].GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            var self = pool.Instances[client.GetComponentData<ViewId>(clientPlayer).Value];
            var shot = client.GetBuffer<ProjectileState>(clientPlayer,true);
            float range = shot.IsEmpty ? 0 : shot[0].Range;
            bool line = range > 0 && self.Arrows.Count > 0 && self.Arrows[0].activeInHierarchy &&
                self.Arrows[0].TryGetComponent<LineRenderer>(out var trail) && trail.enabled;
            var hp = server.GetComponentData<Health>(rival);
            float speed = server.GetComponentData<StatBlock>(rival).Movement;
            float age = -1;
            foreach (var instance in pool.Instances)
                if (instance.Pose != null && !instance.Frame.Local && instance.Object &&
                    Vector3.Distance(instance.Object.transform.position,duel)<.5f)
                {
                    age = instance.Frame.HurtAge;
                    if (t >= 16.5 && !controls.BagOpen && instance.Frame.Dead && !instance.Hidden)
                    {
                        var anim = instance.Object.GetComponentInChildren<Animator>();
                        if (anim)
                        {
                            var state = anim.GetCurrentAnimatorStateInfo(0);
                            corpseTime = state.normalizedTime;
                            corpseReplayed |= !state.IsName("Death") || corpseTime < .95f;
                        }
                    }
                }
            bool marker = GameObject.Find("HudRoot/Crosshair/HitMarker") != null;
            int x = -1, y = -1;
            foreach (var row in server.GetBuffer<InventoryItem>(owner,true))
                if (row.Item == rapier) { x = row.X; y = row.Y; }
            if (t < 2.4)
            {
                marked |= marker;
                landed |= hp.Value > 0 && hp.Value < hp.Max;
                reacted |= age > 0 && age < .45f;
                hitStopped |= self.Frame.HitStopAt > 0 && self.Frame.Elapsed >= self.Frame.HitStopAt;
                slowed |= server.GetComponentData<HitReaction>(rival).Impact.IsValid && speed < .99f;
            }
            if (line && t < 5) boltVisible = true;
            if (line && t > 7)
            {
                arrowVisible = true;
                if (nockError < 0 && self.TipTick.IsValid && self.LaunchShift != Vector3.zero)
                    nockError = Vector3.Distance(self.ReadyTip, (Vector3)shot[0].Origin + self.LaunchShift);
            }
            moved |= inspecting && x == 2 && y == 2;
            var hands = server.GetComponentData<WeaponState>(owner);
            var ammo = server.GetComponentData<AmmoState>(owner);
            impacts.Add(FormattableString.Invariant($"{t:F5},{hp.Value},{speed:F4},{age:F4},{marker},{self.Frame.Elapsed:F4},{self.Frame.HitStopAt:F4},{hands.Weapon},{ammo.Loaded},{range:F3},{line},{focus.FocusNumber},{access.Number},{x},{y},{self.LaunchShift.magnitude:F4},{nockError:F5},{corpseTime:F3}"));
            Capture(t, t < 2.4 ? "hit" : t < 5 ? "bolt" : t < 9 ? "arrow" : t < 13 ? "search" : "transfer");
        }

        private bool ImpactPassed()
        {
            File.WriteAllLines(Path.Combine(folder,"impact.csv"),impacts);
            Debug.Log($"[RaidSample] impact landed={landed} slowed={slowed} stop={hitStopped} marker={marked} nock={nockError:F5} death={corpseTime:F2} repeated={corpseReplayed} reacted={reacted} bolt={boltVisible} arrow={arrowVisible} search={searched} moved={moved}");
            return landed && slowed && hitStopped && marked && reacted && boltVisible && arrowVisible && searched && moved &&
                nockError >= 0 && nockError < .003f && corpseTime >= .95f && !corpseReplayed;
        }

        private Entity skeleton, cask, testChest;
        private Vector3 bonesAt, bonesFeet, caskAt, chestAt, chestFeet, caskFeet;
        private uint bonesNumber, chestNumber;
        private bool killed, smashed, distant, bonesFocus, remainsSearched, persisted, chestOpened, chestClosed, bagAlone;
        private int flying, rimPixels;
        private double killedAt;

        // Pick a walkable approach to a real authored prop. The normal interaction ray
        // must reach this exact collider before the player is moved to the site.
        private Entity ReviewSite(EntityManager server, bool chest, out Vector3 feet, out Vector3 target)
        {
            var grid = ReadOne<NavGrid>(server);
            var physics = ReadOne<Unity.Physics.PhysicsWorldSingleton>(server);
            using var q = server.CreateEntityQuery(chest ? typeof(ChestState) : typeof(Breakable),typeof(LocalTransform));
            using var ids = q.ToEntityArray(Allocator.Temp);
            float best = float.MaxValue;
            var result = Entity.Null;
            feet = target = default;
            foreach (var e in ids)
            {
                if (chest)
                {
                    if (server.GetComponentData<ChestState>(e).Open) continue;
                }
                else
                {
                    var prop = server.GetComponentData<FloorProp>(e);
                    if (prop.Pottery || prop.Vessel.Count <= 0 || server.GetComponentData<Breakable>(e).Remaining <= 0) continue;
                }
                Vector3 p = server.GetComponentData<LocalTransform>(e).Position;
                int index = grid.Index(p);
                for (int z = -2; z <= 2; ++z)
                for (int x = -2; x <= 2; ++x)
                {
                    int i = index+grid.Width*z+x;
                    if ((uint)i >= grid.Graph.Value.Nodes.Length || grid.Graph.Value.Nodes[i].Links == 0) continue;
                    Vector3 at = grid.Center(i);
                    float d = Vector3.ProjectOnPlane(p-at,Vector3.up).magnitude;
                    if (d < 1.15f || d > 2.1f || p.y-at.y < .1f || p.y-at.y > 1.1f) continue;
                    float score = Mathf.Abs(d-1.6f)+Vector3.Distance(at,bonesFeet)*.02f;
                    if (score >= best) continue;
                    var ray = new Unity.Physics.RaycastInput { Start = at+Vector3.up*1.6f, End = p,
                        Filter = new Unity.Physics.CollisionFilter { BelongsTo = (uint)CollisionLayers.Body,
                            CollidesWith = (uint)(CollisionLayers.World | CollisionLayers.Interact) } };
                    if (!physics.CollisionWorld.CastRay(ray,out var hit) || hit.Entity != e) continue;
                    best = score;
                    result = e;
                    feet = at;
                    target = p;
                }
            }
            if (result == Entity.Null) throw new InvalidOperationException("No clear approach to "+(chest ? "chest" : "wood barrel"));
            return result;
        }

        private void RemainsInput(double t)
        {
            var server = game.Server.EntityManager;
            var client = game.Clients[0].EntityManager;
            var keys = new KeyboardState();
            void StandAt(Vector3 at)
            {
                var pose = server.GetComponentData<LocalTransform>(owner);
                pose.Position = at + Vector3.up*.03f;
                server.SetComponentData(owner,pose);
            }
            if (skeleton == Entity.Null)
            {
                using var q = server.CreateEntityQuery(typeof(Components.EnemyBrain),typeof(Health));
                using var ids = q.ToEntityArray(Allocator.Temp);
                foreach (var e in ids)
                    if (server.GetComponentData<Components.EnemyBrain>(e).Stats.Kind == Rules.CryptPostPlan.Kind.Axeman &&
                        server.GetComponentData<Health>(e).Value > 0) { skeleton = e; break; }
                if (skeleton == Entity.Null) throw new InvalidOperationException("Missing live axeman");
                bonesFeet = server.GetComponentData<LocalTransform>(owner).Position;
                // Keep the new parcel clear of the rival's corpse in the previous take.
                var grid = ReadOne<NavGrid>(server);
                float best = float.MaxValue;
                for (int i = 0; i < grid.Graph.Value.Nodes.Length; ++i)
                {
                    if (grid.Graph.Value.Nodes[i].Links == 0) continue;
                    Vector3 at = grid.Center(i);
                    float distance = Vector3.Distance(at,bonesFeet);
                    if (distance < 1.3f || distance > 2f || Mathf.Abs(at.y-bonesFeet.y) > .3f) continue;
                    float score = Mathf.Abs(distance-1.6f)-Vector3.Distance(at,duel)*.2f;
                    if (score < best) { best = score; bonesAt = at; }
                }
                if (best == float.MaxValue) throw new InvalidOperationException("No clear skeleton site");
                Debug.Log($"[RaidSample] skeleton at={bonesAt} from={bonesFeet}");
            }
            if (!killed)
            {
                var pose = server.GetComponentData<LocalTransform>(skeleton);
                pose.Position = bonesAt+Vector3.up*.02f;
                server.SetComponentData(skeleton,pose);
                if (t >= 1)
                {
                    server.GetBuffer<DamageEvent>(skeleton).Add(new DamageEvent {
                        Tick = ReadOne<NetworkTime>(server).ServerTick, Amount = 10000, Point = bonesAt+Vector3.up });
                    killedAt = t;
                    killed = true;
                }
            }
            if (killed && bonesNumber == 0)
            {
                using var bodies = server.CreateEntityQuery(typeof(CorpseOwner),typeof(Interactable));
                using var ids = bodies.ToEntityArray(Allocator.Temp);
                foreach (var e in ids)
                    if (server.GetComponentData<CorpseOwner>(e).Actor == skeleton)
                    {
                        bonesNumber = server.GetComponentData<ContainerInfo>(e).Number;
                        bonesAt = (Vector3)server.GetComponentData<LocalTransform>(e).Position-Vector3.up*.24f;
                    }
            }
            if (t >= 7 && cask == Entity.Null)
            {
                cask = ReviewSite(server,false,out caskFeet,out caskAt);
                StandAt(caskFeet);
            }
            if (t >= 8.6 && !smashed)
            {
                server.GetBuffer<PropHit>(cask).Add(new PropHit { Amount = 24 });
                smashed = true;
            }
            if (smashed && t < 10 && flying < 2)
                foreach (var group in FindObjectsByType<Interaction.PropDebris>(FindObjectsSortMode.None))
                {
                    if (Vector3.Distance(group.transform.position,caskAt) > 1.2f) continue;
                    int count = group.GetComponentsInChildren<Rigidbody>().Count(b => !b.isKinematic &&
                        b.linearVelocity.sqrMagnitude > .01f && b.TryGetComponent<BoxCollider>(out _));
                    flying = Mathf.Max(flying,count);
                }
            if (t >= 11 && testChest == Entity.Null)
            {
                testChest = ReviewSite(server,true,out chestFeet,out chestAt);
                chestNumber = server.GetComponentData<ContainerInfo>(testChest).Number;
                StandAt(chestFeet);
            }
            if (t >= 20 && t < 20.5) StandAt(bonesFeet);
            bool atBones = t < 7 || t >= 20;
            var aim = atBones ? bonesAt+Vector3.up*(t < 1.3 ? 1f : .24f) : t < 11 ? caskAt : chestAt;
            var direction = aim-view.transform.position;
            using var input = client.CreateEntityQuery(ComponentType.ReadWrite<SliceControl>());
            var controls = input.GetSingleton<SliceControl>();
            controls.Aim.x = Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
            controls.Aim.y = -Mathf.Atan2(direction.y,Vector3.ProjectOnPlane(direction,Vector3.up).magnitude)*Mathf.Rad2Deg;
            input.SetSingleton(controls);
            foreach (var marker in client.GetBuffer<NearbyLoot>(clientPlayer,true))
                if (marker.Kind == ContainerKind.Chest && Vector3.Distance(actor.position,marker.Position) > 12) distant = true;

            var access = client.GetComponentData<ContainerAccess>(clientPlayer);
            var focus = client.GetComponentData<HoldProgress>(clientPlayer);
            bool both = controls.BagOpen && controls.LootOpen;
            if (bonesNumber != 0 && access.Number == bonesNumber && access.Kind == ContainerKind.Corpse && both)
                remainsSearched = true;
            if (t >= 4.2 && t < 5.85 || t >= 12.15 && t < 14.6) keys.Press(Key.G);
            if (t >= 6.1 && t < 6.4 && controls.BagOpen || t >= 15 && t < 15.26 && controls.BagOpen ||
                t >= 16.3 && t < 16.58 || t >= 18.5 && t < 18.8 && controls.BagOpen) keys.Press(Key.Tab);
            if (chestNumber != 0 && access.Number == chestNumber && focus.FocusNumber == chestNumber)
            {
                chestOpened |= t < 15 && both && server.GetComponentData<ChestState>(testChest).Open;
                chestClosed |= chestOpened && t > 15 && t < 16.3 && !controls.BagOpen && !controls.LootOpen;
                bagAlone |= chestClosed && t > 16.6 && t < 18.5 && controls.BagOpen && !controls.LootOpen;
            }
            var mouseState = new MouseState { position = new Vector2(Screen.width/2f,Screen.height/2f) };
            if (t >= 14 && t < 15 && both && access.Number == chestNumber)
            {
                var bag = GameObject.Find("Raid inventory/Inventory/Contents");
                if (bag)
                {
                    mouseState.position = RectTransformUtility.WorldToScreenPoint(view,bag.transform.TransformPoint(
                        new Vector3(268,163,0)));
                    if (t >= 14.33 && t < 14.52) mouseState.buttons = 2;
                }
            }
            InputSystem.QueueStateEvent(keyboard,keys);
            InputSystem.QueueStateEvent(mouse,mouseState);
            Capture(t+17,atBones ? t < 4.2 ? "skeleton" : t < 7 ? "bones-search" : "bones-late" :
                t < 11 ? "barrel" : t < 16.3 ? "chest" : "own-bag");
            if (!atBones || controls.BagOpen || bonesNumber == 0 || focus.FocusNumber != bonesNumber ||
                !client.HasComponent<ViewId>(focus.FocusBody)) return;
            var pool = game.Clients[0].GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            var body = pool.Instances[client.GetComponentData<ViewId>(focus.FocusBody).Value].Monster?.LootBody;
            // LootBody only switches to the independent ragdoll root after Scatter.
            if (!body || !body.TryGetComponent<AI.SkeletonBreak>(out _)) return;
            bool visible = body.GetComponentsInChildren<MeshRenderer>().Any(r => {
                var p = view.WorldToViewportPoint(r.bounds.center);
                return r.enabled && !r.forceRenderingOff && p.z > 0 && p.x > 0 && p.x < 1 && p.y > 0 && p.y < 1;
            });
            bonesFocus |= visible;
            persisted |= visible && t >= 21 && t-killedAt > 18;
            if (visible && texture && rimPixels < 100)
            {
                // Screen-space amber rim, sampled from the same RGB24 image as the recording.
                var pixels = texture.GetRawTextureData<byte>();
                int found = 0;
                for (int y = texture.height/4; y < texture.height*3/4; y+=2)
                for (int x = texture.width/4; x < texture.width*3/4; x+=2)
                {
                    int i = (y*texture.width+x)*3;
                    if (pixels[i] > 196 && pixels[i+1] > 140 && pixels[i+1] < pixels[i] &&
                        pixels[i+2]+32 < pixels[i+1]) ++found;
                }
                rimPixels = Mathf.Max(found,rimPixels);
            }
        }

        private bool RemainsPassed()
        {
            Debug.Log($"[RaidSample] remains rigid={flying} skeleton={bonesNumber} focus={bonesFocus} amber={rimPixels} search={remainsSearched} late={persisted} distant={distant} chest={chestNumber} open={chestOpened} close={chestClosed} bag={bagAlone}");
            return flying > 1 && bonesFocus && rimPixels > 20 && remainsSearched && persisted && distant && chestOpened && chestClosed && bagAlone;
        }

        private int beforeBolts, afterBolts, bowStart, bowEnd;
        private bool pickupObserved;
        private bool torchOn, torchSwing, floorStop, resetBolt;
        private Vector3 previousStrikeEye;
        private float largestStopStep, largestBraceStep;
        private int braceCount;
        private bool clearLane;
        private readonly List<string> weaponFrames = new() {
            "time,weapon,load,draw,shot,torch,swing,stop,eyeY,focus,container,bolts,brace,braceEye,hurtAge,elapsed,stopFraction,blade,gripY,tipY" };

        private void WeaponInput(double t)
        {
            var server = game.Server.EntityManager;
            var client = game.Clients[0].EntityManager;
            var keys = new KeyboardState();
            var mouseState = new MouseState { position = new Vector2(Screen.width/2f,Screen.height/2f) };
            using var input = client.CreateEntityQuery(ComponentType.ReadWrite<SliceControl>());
            var controls = input.GetSingleton<SliceControl>();
            if (t >= 49 && !clearLane)
            {
                // In the last ten seconds isolate floor contact from the damage flinch.
                // Keep the normal actor, weapon, world collision and camera systems.
                clearLane = true;
                using var mobs = server.CreateEntityQuery(typeof(AttackChoice));
                using var attackers = mobs.ToEntityArray(Allocator.Temp);
                foreach (var attacker in attackers)
                {
                    var attack = server.GetComponentData<AttackChoice>(attacker);
                    attack.Cooldown = 12 * SliceRoom.Hz;
                    server.SetComponentData(attacker,attack);
                }
                using var bots = server.CreateEntityQuery(typeof(BotBrain));
                using var rivals = bots.ToEntityArray(Allocator.Temp);
                foreach (var bot in rivals)
                {
                    var plan = server.GetComponentData<BotBrain>(bot);
                    plan.Leaving = true;
                    server.SetComponentData(bot,plan);
                }
            }
            controls.Aim.x = t < 53 ? 45 : 109;
            controls.Aim.y = t < 53 ? 0 : t < 55 ? 73 : 63;
            input.SetSingleton(controls);
            if (t < 42.24 || t >= 55.35 && t < 55.6) keys.Press(Key.Digit2);
            if (t >= 42.6 && t < 43.43 || t >= 43.65 && t < 45.65 || t >= 45.83 && t < 48.5 ||
                t >= 50.85 && t < 51.08 || t >= 53.6 && t < 53.84 || t >= 55.93 && t < 56.4)
                mouseState.buttons = 1;
            if (t >= 49.05 && t < 49.28 || t >= 52.86 && t < 53.1) keys.Press(Key.Digit1);
            if (t >= 49.58 && t < 50.16)
            {
                keys.Press(Key.Digit3);
                mouseState.position += new Vector2(-150,-85);
            }
            if (t >= 53 && t < 54.85) keys.Press(Key.C);
            var recipes = ReadOne<ItemRecipes>(server);
            int bolts = 0;
            foreach (var row in server.GetBuffer<InventoryItem>(owner,true))
                if (row.Item == recipes.Book.Value.Bolt) bolts += row.Count;
            if (t >= 55 && !resetBolt)
            {
                EquipSample(server,false);
                beforeBolts = bolts;
                resetBolt = true;
            }
            if (!pickupObserved && t >= 56.4 && t < 57)
            {
                foreach (var marker in client.GetBuffer<NearbyLoot>(clientPlayer,true))
                {
                    if (marker.GroundModel != recipes.Book.Value.Bolt || Vector3.Distance(actor.position,marker.Position)>1.5f)
                        continue;
                    foreach (var mesh in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                    {
                        if (mesh.name != "Ammunition" || Vector3.Distance(mesh.bounds.center,marker.Position) > .3f) continue;
                        var bounds = mesh.bounds;
                        var at = view.WorldToViewportPoint(bounds.center);
                        Debug.Log($"[RaidSample] bolt id={marker.Number} at={bounds.center} size={bounds.size} inView={at} camera={view.transform.position}");
                        pickupObserved |= at.z > 0 && at.x > 0 && at.x < 1 && at.y > 0 && at.y < 1 && mesh.enabled;
                    }
                }
            }
            if (t >= 56.98 && t < 57.75) keys.Press(Key.G);
            if (t >= 57.75)
            {
                afterBolts = bolts;
                var bag = GameObject.Find("Raid inventory/Inventory/Contents");
                if (bag)
                {
                    mouseState.position = RectTransformUtility.WorldToScreenPoint(view,bag.transform.TransformPoint(
                        new Vector3(244,163,0)));
                    if (t >= 58.18 && t < 58.46) mouseState.buttons = 2;
                }
            }
            InputSystem.QueueStateEvent(keyboard,keys);
            InputSystem.QueueStateEvent(mouse,mouseState);
            var pool = game.Clients[0].GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            var playerView = pool.Instances[client.GetComponentData<ViewId>(clientPlayer).Value];
            var frame = playerView.Frame;
            if (t >= 53 && t < 55 && playerView.Braced)
            {
                ++braceCount;
                largestBraceStep = Mathf.Max(largestBraceStep,playerView.BraceEyeStep);
            }
            int ammo = server.GetComponentData<AmmoState>(owner).Loaded;
            if (t < 43.4 && frame.Bow) bowStart = Mathf.Max(bowStart,ammo);
            if (t > 48.6 && t < 49 && frame.Bow) bowEnd = ammo;
            bool torch = server.GetComponentData<CombatKitRef>(owner).Value.Value.VisualPreset == SliceLoadout.Torch;
            if (torch)
            {
                var flame = actor.GetComponentInChildren<Player.HandheldTorchVisual>();
                torchOn |= flame && flame.source && flame.source.isActiveAndEnabled && flame.source.intensity > 0;
                torchSwing |= frame.Swing;
            }
            if (t >= 53 && t < 55 && frame.Recoiling)
            {
                largestStopStep = Mathf.Max(largestStopStep,Vector3.Distance(previousStrikeEye,view.transform.position));
                floorStop = true;
            }
            previousStrikeEye = view.transform.position;
            var focus = client.GetComponentData<HoldProgress>(clientPlayer).FocusNumber;
            var container = client.GetComponentData<ContainerAccess>(clientPlayer).Number;
            Vector3 grip = default, tip = default;
            bool blade = t >= 53 && t < 55 && playerView.Pose != null && playerView.Pose.Blade(out grip,out tip);
            weaponFrames.Add(FormattableString.Invariant($"{t:F5},{frame.Preset},{ammo},{frame.Charge:F3},{frame.BowShot},{torch},{frame.Swing},{frame.Recoiling},{view.transform.position.y:F4},{focus},{container},{bolts},{playerView.Braced},{playerView.BraceEyeStep:F6},{frame.HurtAge:F3},{frame.Elapsed:F4},{frame.Stop:F4},{blade},{grip.y:F4},{tip.y:F4}"));
            // Avoid synchronous readback of two 1080p JPEGs during the contact probe.
            // Keep the paired contact itself and allow continuous footage via -Video.
            if (!record && t >= 53.55 && t < 54.85 && !(playerView.Braced && braceCount == 1)) return;
            Capture(t, t < 49 ? "rapid" : t < 53 ? "torch" : t < 55 ? "floor" : "recover");
        }

        private bool WeaponsPassed()
        {
            File.WriteAllLines(Path.Combine(folder,"weapons.csv"),weaponFrames);
            Debug.Log($"[RaidSample] weapons bow={bowStart}->{bowEnd} torch={torchOn} swing={torchSwing} floor={floorStop} pickup={pickupObserved} stopStep={largestStopStep:F4} bolts={beforeBolts}->{afterBolts}");
            Debug.Log($"[RaidSample] pairs={pairedFrames} handPoints={pairedHandPoints} driftMm={1000*pairedMetres:F4} angle={pairedDegrees:F4}");
            Debug.Log($"[RaidSample] braceSamples={braceCount} braceEyeMm={largestBraceStep*1000:F4}");
            return braceCount > 0 && largestBraceStep < .001f && pairedFrames > 0 && pairedHandPoints > 2*pairedFrames && pairedMetres <= .003f && pairedDegrees <= 2f &&
                bowStart-bowEnd == 3 && torchOn && torchSwing && floorStop && largestStopStep < .10f &&
                pickupObserved && afterBolts == beforeBolts+1;
        }

        private bool archerInput;
        private Entity clientPlayer;
        private readonly List<string> inputTrace = new() {
            "seconds,rootY,eyeY,support,airTicks,pressed,held,release,charge,pending,serverLoaded,clientLoaded,serverBow,clientBow"
        };
        private int initialLoaded, fullDraws, slots, jumps;
        private float jumpBase;
        private bool queued, cancelled, jumped;
        private bool inputFailed;

        // Use the ordinary keyboard and mouse path, including the input tick between
        // releasing a charged arrow and pressing again while the bow recovers.
        private void ArcherInput(double t)
        {
            var server = game.Server.EntityManager;
            var client = game.Clients[0].EntityManager;
            var cmd = client.GetComponentData<PlayerCommand>(clientPlayer);
            var draw = server.GetComponentData<DrawState>(owner);
            var motion = client.GetComponentData<MoveState>(clientPlayer);
            var ammo = server.GetComponentData<AmmoState>(owner);
            int predicted = client.GetComponentData<AmmoState>(clientPlayer).Loaded;
            ref var kit = ref server.GetComponentData<CombatKitRef>(owner).Value.Value;
            bool bow = server.GetComponentData<WeaponState>(owner).Weapon == kit.Bow;
            bool shown = client.GetComponentData<WeaponState>(clientPlayer).Weapon == kit.Bow;
            if (inputTrace.Count == 1)
            {
                initialLoaded = ammo.Loaded;
                jumpBase = actor.position.y;
                inputFailed = kit.Preset != SliceLoadout.Archer || !bow || initialLoaded < 2;
            }
            int spent = initialLoaded - ammo.Loaded;
            if (draw.Charge >= .999f && draw.Start.IsValid && spent == 0 && t < 2.2) fullDraws |= 1;
            if (draw.Pending && spent == 1) queued = true;
            if (draw.Charge >= .999f && draw.Start.IsValid && spent == 1 && t < 5) fullDraws |= 2;
            if (bow && (spent < 0 || spent > 2 || (t < 2.2 && spent != 0) || (t < 5 && spent > 1))) inputFailed = true;
            if (t > 6 && t < 6.46 && draw.Start.IsValid && draw.Charge > .2f) fullDraws |= 4;
            if (t > 6.6 && t < 7 && !draw.Start.IsValid && !draw.Pending && spent == 2) cancelled = true;
            if (!bow && !shown && t > 7.3 && t < 7.5) slots |= 1;
            if (t > 7.8 && t < 8 && !bow && !shown) slots |= 2;
            if (t > 8.3 && t < 8.5 && bow && shown) slots |= 4;
            if (t > 8.8 && t < 9 && bow && shown) slots |= 8;
            if (actor.position.y - jumpBase > .45f && !jumped) { jumps++; jumped = true; }
            if (actor.position.y - jumpBase < .12f) jumped = false;
            inputTrace.Add(FormattableString.Invariant($"{t:F5},{actor.position.y:F5},{view.transform.position.y:F5},{motion.Surface},{motion.AirTicks},{cmd.Attack.IsSet},{cmd.AttackHeld},{cmd.Release.IsSet},{draw.Charge:F4},{draw.Pending},{ammo.Loaded},{predicted},{bow},{shown}"));
            var keys = new KeyboardState();
            if ((t >= 7 && t < 7.15) || (t >= 7.5 && t < 7.65)) keys.Press(Key.Digit2);
            if ((t >= 8 && t < 8.15) || (t >= 8.5 && t < 8.65)) keys.Press(Key.Digit1);
            if ((t >= 9 && t < 9.16) || (t >= 10.55 && t < 10.71)) keys.Press(Key.Space);
            if (t >= 10.35 && t < 11.25) keys.Press(Key.W);
            bool left = (t >= .35 && t < 2.2) || (t >= 2.34 && t < 5) || (t >= 5.7 && t < 6.62);
            bool right = t >= 6.45 && t < 6.83;
            InputSystem.QueueStateEvent(keyboard,keys);
            InputSystem.QueueStateEvent(mouse,new MouseState { position = new Vector2(Screen.width/2f,Screen.height/2f),
                buttons = (ushort)((left ? 1 : 0) | (right ? 2 : 0)) });
            Capture(t, t < 2.2 ? "draw" : t < 5.2 ? "repeat" : t < 7 ? "cancel" : t < 9 ? "slots" : t < 10.35 ? "jump" : "moving-jump");
        }

        private bool ArcherPassed()
        {
            File.WriteAllLines(Path.Combine(folder,"archer-input.csv"),inputTrace);
            int loaded = game.Server.EntityManager.GetComponentData<AmmoState>(owner).Loaded;
            int predicted = game.Clients[0].EntityManager.GetComponentData<AmmoState>(clientPlayer).Loaded;
            Debug.Log($"[RaidSample] archer loaded={initialLoaded}->{loaded} predicted={predicted} draws={fullDraws} queued={queued} cancelled={cancelled} slots={slots} jumps={jumps} invalid={inputFailed}");
            return !inputFailed && loaded == initialLoaded - 2 && predicted == loaded && fullDraws == 7 &&
                queued && cancelled && slots == 15 && jumps == 2;
        }

        private void Walk(double t)
        {
            var keys = new KeyboardState();
            if (t >= 1.5 && t < 2.45) keys.Press(Key.D);
            if (t >= 2.45 && t < 3.40) keys.Press(Key.A);
            if (t >= 3.4 && t < 4.25) keys.Press(Key.W);
            float turn = t < 6 ? 0 : 84*Mathf.SmoothStep(0,1,(float)(t-6)/3)
                - 84*Mathf.SmoothStep(0,1,(float)(t-9)/3);
            float delta = Mathf.DeltaAngle(view.transform.eulerAngles.y,yaw+turn);
            InputSystem.QueueStateEvent(keyboard,keys);
            InputSystem.QueueStateEvent(mouse,new MouseState {
                position = new Vector2(Screen.width/2f,Screen.height/2f),
                delta = new Vector2(Mathf.Clamp(delta*4,-36,36),0),
                buttons = (ushort)(t >= 4.45 && t < 6 ? 1 : 0)
            });
        }

        // Entities appends PresentationSystemGroup after MonoBehaviour.LateUpdate.
        // A manual render in LateUpdate sees the Animator after Update undid last
        // frame's IK, but before the new grip, foot solve and eye have been applied.
        private bool afterPose;
        private readonly List<(SkinnedMeshRenderer skin, bool matrices, bool offscreen)> pairedSkins = new();
        private sealed class ReviewAfterPose { }
        private void SetCapturePhase(bool enable)
        {
            if (enable == afterPose) return;
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            var groups = loop.subSystemList;
            int at = Array.FindIndex(groups, g => g.type == typeof(UnityEngine.PlayerLoop.PostLateUpdate));
            if (at < 0) throw new InvalidOperationException("Missing PostLateUpdate");
            var list = new List<LoopNode>(groups[at].subSystemList);
            list.RemoveAll(node => node.type == typeof(ReviewAfterPose));
            if (enable)
            {
                // Both cameras must sample the same frame of the skinned body and rigid gear.
                // At the start of PostLateUpdate the body still shows the previous frame.
                int render = list.FindIndex(node => node.type == typeof(UnityEngine.PlayerLoop.PostLateUpdate.FinishFrameRendering));
                int skin = list.FindIndex(node => node.type == typeof(UnityEngine.PlayerLoop.PostLateUpdate.UpdateAllSkinnedMeshes));
                if (look && (skin < 0 || render <= skin)) throw new InvalidOperationException("Capture requires skinning before render");
                if (look && actor)
                    foreach (var mesh in actor.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        pairedSkins.Add((mesh, mesh.forceMatrixRecalculationPerRender, mesh.updateWhenOffscreen));
                        mesh.forceMatrixRecalculationPerRender = true;
                        mesh.updateWhenOffscreen = true;
                    }
                list.Insert(look ? render : 0,new LoopNode { type = typeof(ReviewAfterPose), updateDelegate = SampleFrame });
            }
            else
            {
                foreach (var original in pairedSkins)
                    if (original.skin)
                    {
                        original.skin.forceMatrixRecalculationPerRender = original.matrices;
                        original.skin.updateWhenOffscreen = original.offscreen;
                    }
                pairedSkins.Clear();
            }
            groups[at].subSystemList = list.ToArray();
            PlayerLoop.SetPlayerLoop(loop);
            afterPose = enable;
        }
        private void LateUpdate()
        {
            if (!afterPose) SampleFrame();
        }
        private void SampleFrame()
        {
            if (stopped) return;
            try
            {
                double now = lateAt = Time.realtimeSinceStartupAsDouble;
                if (now > deadline) throw new TimeoutException("Stage "+stage);
                if (stage == 9) { SampleLobby(now); return; }
                if (stage == 10)
                {
                    if (now-heapStart > 45) throw new TimeoutException("Saving lobby snapshot");
                    if (!savingHeap) FinishVisit();
                    return;
                }
                // Standalone batch mode can omit the automatic camera loop even on a graphics device.
                if (stage >= 3)
                {
                    // A scene change can dispose the ECS worlds one player loop
                    // before Unity destroys the old camera and actor.
                    if (!view || !actor || ((!game || game.Server == null || !game.Server.IsCreated ||
                        (stage == 5 && !game.Server.EntityManager.Exists(owner)))))
                    {
                        // A legitimate elimination can return the raid to the lobby before
                        // the route completes. Never include lobby frames or accept a short run.
                        if (stage == 5 && series.Count > 0) WriteFrames("incomplete-");
                        Debug.LogWarning($"[RaidSample] raid ended during stage {stage}, rejected samples={series.Count} elapsed={now-start:F2}");
                        Stop(5);
                        return;
                    }
                    if (++warmFrames == 5 && rendered == 0)
                    {
                        if (windowAudio) throw new InvalidOperationException("Automatic camera did not present");
                        manual = true;
                        SetCapturePhase(true);
                        Debug.Log("[RaidSample] submitting the game camera after ECS presentation");
                        return;
                    }
                    if (monsters && stage == 8) MonsterTour(now-start);
                    if (manual)
                    {
                        if (view.targetTexture != target) view.targetTexture = target;
                        double before = Time.realtimeSinceStartupAsDouble;
                        var position = view.transform.position;
                        var rotation = view.transform.rotation;
                        if (stage == 7) FrameSubject(now-start < 9 ? bot : mob);
                        if (stage == 5 && roomSample != null) roomSample.Render(view, series.Count);
                        else
                        {
                            try { view.Render(); }
                            finally { if (stage == 7) view.transform.SetPositionAndRotation(position,rotation); }
                        }
                        now = Time.realtimeSinceStartupAsDouble;
                        submission = (now-before)*1000;
                    }
                }
                switch (stage)
                {
                    case 0:
                        if (!Click("ModeSolo")) return;
                        if (!Click(archerInput ? "Card_archer" : "Card_warrior") || !Click("DescendButton")) throw new InvalidOperationException("Lobby selection");
                        stage = 1;
                        break;
                    case 1:
                        if (Click("EnterRaid")) stage = 2;
                        break;
                    case 2:
                        if (!RaidInspection.ProfileLeased())
                            throw new InvalidOperationException("Raid ended before the player was admitted");
                        if (!Bind()) return;
                        start = now;
                        stage = 3;
                        break;
                    case 3:
                        if (descent) { Descend(now); return; }
                        if (tracePhases && warmFrames%30 == 0)
                            visibilityChecks += RaidInspection.CheckVisibility(view);
                        Commands(-1);
                        if (lifecycle)
                        {
                            if (now-start >= 5 && rendered >= 10) ReturnToLobby();
                            return;
                        }
                        if (now-start < (look ? 3 : Warmup) || rendered < 5) return;
                        if (tracePhases)
                        {
                            if (visibilityChecks == 0) throw new InvalidOperationException("No visible room sample");
                            Debug.Log($"[RaidSample] visibility comparisons={visibilityChecks}");
                        }
                        Census("warm");
                        origin = actor.position;
                        if (!monsters && !windowAudio) PrepareHud();
                        if (look)
                        {
                            firstRender = rendered;
                            stage = 8;
                            start = now;
                        }
                        else
                        {
#if DEVELOPMENT_BUILD
                            if (System.Environment.GetCommandLineArgs().Contains("-ember-sample-systems") && tracePhases && duration == 20)
                            {
                                systemCosts = new RaidSystemCosts();
                                systemCosts.Start(game.Server, game.PresentedClient);
                            }
#endif
                            stage = 4;
                        }
                        break;
                    case 8:
                        double tour = now-start;
                        if (monsters)
                        {
                            if (tour%chapterSeconds > .16 && mob && mob.gameObject.activeInHierarchy) Capture(tour,currentRole);
                        }
                        else if (cryptStairs) CryptWalk(tour);
                        else if (impactInput)
                        {
                            // This stationary recording exposes the owner to incoming shots for a full minute.
                            // Restore only the test actor, leaving enemies, physics and hit reactions active.
                            var em = game.Server.EntityManager;
                            var health = em.GetComponentData<Health>(owner);
                            if (health.Value > 0 && health.Value < health.Max)
                            {
                                health.Value = health.Max;
                                em.SetComponentData(owner,health);
                            }
                            if (tour < 17) ImpactInput(tour);
                            else if (tour < 42) RemainsInput(tour-17);
                            else WeaponInput(tour);
                        }
                        else if (archerInput) ArcherInput(tour);
                        else if (inventoryInput) InventoryInput(tour);
                        else if (compareEffects)
                        {
                            EffectsTour(tour);
                            Capture(tour,tour < 1.35 ? "base" : tour < 2.95 ? "J" : tour < 4.2 ? "off" : tour < 5.5 ? "reset" : "turn");
                        }
                        else
                        {
                            Walk(tour);
                            Capture(tour,tour < 1.5 ? "spawn" : tour < 4.45 ? "walk" : tour < 6 ? "attack" : "turn");
                        }
                        if (tour >= (inventoryInput ? 24 : impactInput ? 59 : 12))
                        {
                            Census("end");
                            if (compareEffects) Observe("end");
                            var pool = game.Clients[0].GetExistingSystemManaged<ViewSpawnSystem>().Pool;
                            int rigs = pool.Instances.Count(x => x.Monster != null && x.Object && x.Object.GetComponentInChildren<Animator>(true));
                            Debug.Log($"[RaidSample] look frames={shots.Count-1} renders={rendered-firstRender} monsterRigs={rigs} eye={view.transform.position}");
                            Stop(rigs > 0 && shots.Count > 60 && rendered-firstRender >= shots.Count-1 && (!archerInput || ArcherPassed()) &&
                                (!impactInput || (ImpactPassed() & RemainsPassed() & WeaponsPassed())) && (!cryptStairs || climbedOut) && (!inventoryInput || InventoryPassed()) ? 0 : 4);
                        }
                        break;
                    case 4:
                        roomSample?.Bind(folder);
                        if (tracePhases) TraceLoop();
                        start = last = now;
                        firstRender = previous = rendered;
                        if (windowAudio)
                        {
                            blocksAtStart = mix.Blocks;
                            signalAtStart = mix.Signal;
                        }
                        previousProbe = 0;
                        stage = 5;
                        break;
                    case 5:
                        Measure(now);
#if DEVELOPMENT_BUILD
                        systemCosts?.Sample();
#endif
                        Commands(now-start);
                        previousProbe = (Time.realtimeSinceStartupAsDouble-now)*1000;
                        if (now-start < duration) return;
                        Commands(-1);
                        Save();
                        if (windowAudio)
                        {
                            Census("end");
                            Stop(timingValid ? 0 : 4);
                            return;
                        }
                        roomSample?.Finish(series.Count);
                        EndTrace();
                        Census("end");
                        start = Time.realtimeSinceStartupAsDouble;
                        stage = 6;
                        break;
                    case 6:
                        if (tracePhases && !record)
                            RaidInspection.CheckVisibility(view);
                        double t = now-start;
                        if (t < 6)
                        {
                            Commands(t);
                            Capture(t,"player");
                            if (!record) Stop(timingValid ? 0 : 4);
                            return;
                        }
                        Commands(-1); Observe(); stage = 7;
                        break;
                    case 7:
                        double elapsed = now-start;
                        var subject = elapsed < 9 ? bot : mob;
                        if (watched != null) watched.ObserverTarget = subject;
                        if (subject && !subject.gameObject.activeInHierarchy) subject = null;
                        if (!manual) FrameSubject(subject);
                        Capture(elapsed,subject ? elapsed < 9 ? "bot" : "enemy" : "absent");
                        if (elapsed >= 12) Stop(timingValid ? 0 : 4);
                        break;
                }
            }
            catch (Exception ex) { Debug.LogError("[RaidSample] "+ex); Stop(3); }
        }

        private void ReleaseCapture()
        {
            EndTrace();
#if DEVELOPMENT_BUILD
            systemCosts?.Dispose();
            systemCosts = null;
#endif
            SetCapturePhase(false);
            tickSample?.Dispose();
            tickSample = null;
            if (windowAudio) AudioListener.volume = 0f;
            RenderPipelineManager.endCameraRendering -= Count;
            if (view) view.targetTexture = null;
            if (overlay)
            {
                var result = overlay.targetTexture;
                overlay.targetTexture = null;
                if (result) { result.Release(); Destroy(result); }
                Destroy(overlay.gameObject);
            }
            if (target) { target.Release(); Destroy(target); }
            if (texture) Destroy(texture);
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
            if (main.Valid) main.Dispose();
            if (render.Valid) render.Dispose();
            if (draws.Valid) draws.Dispose();
            if (tris.Valid) tris.Dispose();
            if (alloc.Valid) alloc.Dispose();
        }

        private void Stop(int code)
        {
            stopped = true;
            if (!FinishSmooth() && code == 0) code = 4;
            ReleaseCapture();
            if (impactInput && code != 0 && code != 4)
            {
                ImpactPassed();
                RemainsPassed();
                WeaponsPassed();
            }
            if (shots.Count > 1) File.WriteAllLines(Path.Combine(folder,"shots.csv"),shots);
            if (game) game.CloseSession();
            StartCoroutine(Finish(code));
        }

        private System.Collections.IEnumerator Finish(int code)
        {
            // Complete deferred GameObject destruction and drain rendering jobs outside
            // the measured interval, before the standalone player shuts its workers down.
            for (int i = 0; i < 5; i++) yield return null;
            Debug.Log($"[RaidSample] done={code}");
            Application.Quit(code);
        }
    }
}
#endif
