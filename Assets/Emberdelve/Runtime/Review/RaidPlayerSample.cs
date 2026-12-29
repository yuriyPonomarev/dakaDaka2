#if (DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE) && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emberdelve.AI;
using Emberdelve.App;
using Emberdelve.Components;
using Emberdelve.Player;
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
        private bool manual, timingValid;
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
            if (!Application.isBatchMode || !args.Contains(Flag)) return;
            int at = Array.IndexOf(args,"--ember-profile-dir");
            if (at < 0 || at + 1 >= args.Length || args.Count(a => a == "--ember-profile-dir") != 1 ||
                !Path.IsPathRooted(args[at+1]) || !Directory.Exists(args[at+1]) ||
                Directory.EnumerateFileSystemEntries(args[at+1]).Any() || !args.Contains("-disableaudio") ||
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
            review.tracePhases = args.Contains("-ember-sample-phases");
            review.lifecycle = args.Contains("-ember-sample-lifecycle");
            review.traceHeap = Debug.isDebugBuild && review.lifecycle && args.Contains("-ember-sample-heap");
            if (args.Contains("-ember-sample-extended")) review.visitLimit = 30;
            review.descent = args.Contains("-ember-sample-descent");
            if (review.descent) review.crossings = new List<Crossing>(4096);
            review.noCounters = review.lifecycle || args.Contains("-ember-sample-no-counters");
            review.folder = Path.GetFullPath(args[at+1]);
            review.record = args.Contains("-ember-sample-video");
            review.look = args.Contains("-ember-sample-look");
            review.cryptStairs = args.Contains("-ember-sample-crypt-stairs");
            review.archerInput = args.Contains("-ember-sample-archer-input");
            review.inventoryInput = args.Contains("-ember-sample-inventory-input");
            review.compareEffects = args.Contains("-ember-sample-effects");
            review.monsters = args.Contains("-ember-sample-monsters");
            if (args.Contains("-ember-sample-soak"))
            {
                review.duration = 120;
                review.series.Capacity = 48000;
            }
            review.managed = new long[review.duration+1];
            review.total = new long[review.duration+1];
            review.deadline = Time.realtimeSinceStartupAsDouble + (review.lifecycle ? 45 * review.visitLimit : 125 + review.duration);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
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
            if (!game || !game.Running || rendered == 0 || !Emberdelve.Items.OfflineProfileSession.HasRaid)
                throw new InvalidOperationException("No playable offline raid");
            raidBytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            Debug.Log($"[RaidSample] leaving={visits+1} bowShapes={BowHandFit.Grip.CachedShapeCount}");
            var ui = FindFirstObjectByType<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            if (!ui || !ui.actionsAsset || ui.leftClick?.action == null || !ui.leftClick.action.enabled)
                throw new InvalidOperationException("Missing enabled UI input in the active raid");
            closed.Add(new[] { new WeakReference(game.Server), new WeakReference(game.Clients[0]),
                new WeakReference(game), new WeakReference(watched), new WeakReference(actor),
                new WeakReference(view), new WeakReference(keyboard), new WeakReference(mouse),
                new WeakReference(ui.actionsAsset), new WeakReference(ui.leftClick.action) });
            ReleaseCapture();
            game.CloseSession();
            if (Emberdelve.Items.OfflineProfileSession.HasRaid)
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
            int CountAssets<T>() where T : UnityEngine.Object => Resources.FindObjectsOfTypeAll<T>().Length;
            int meshes = InventoryMeshes(), materials = CountAssets<Material>();
            int textures = CountAssets<Texture2D>(), targets = CountAssets<RenderTexture>();
            int objects = CountAssets<GameObject>(), cameras = CountAssets<Camera>();
            string path = Path.Combine(folder,"lifecycle.csv");
            if (visits == 0) File.WriteAllText(path,
                "visit,rendered,raidBytes,lobbyBeforeGC,lobbyBytes,reserved,managed,worlds,meshes,materials,textures,targets,objects,cameras\n");
            ++visits;
            File.AppendAllText(path,FormattableString.Invariant(
                $"{visits},{rendered},{raidBytes},{before},{bytes},{reserved},{heap},{worlds},{meshes},{materials},{textures},{targets},{objects},{cameras}\n"));
            Debug.Log($"[RaidSample] return={visits} worlds={worlds} bytes={bytes} objects={objects} targets={targets} bowShapes={BowHandFit.Grip.CachedShapeCount}");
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
                if (archerInput || inventoryInput) clientPlayer = owner.GetSingletonEntity();
                if (!look && !record) watched = pool;
                view = game.Camera;
                using var controls = w.EntityManager.CreateEntityQuery(typeof(SliceControl));
                var input = controls.GetSingleton<SliceControl>();
                input.Automated = false;
                controls.SetSingleton(input);
            }
            if (!view || !view.isActiveAndEnabled) return false;
            target = new RenderTexture(1920,1080,24,RenderTextureFormat.ARGB32);
            view.targetTexture = target;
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
            Debug.Log($"[RaidSample] ecs=True screen={Screen.width}x{Screen.height} target={target.width}x{target.height} quality={QualitySettings.names[QualitySettings.GetQualityLevel()]} vsync={QualitySettings.vSyncCount} cap={Application.targetFrameRate} gpu={SystemInfo.graphicsDeviceName} api={SystemInfo.graphicsDeviceVersion} camera={view.name} fov={view.fieldOfView} actor={actor.name} time={Time.realtimeSinceStartupAsDouble}");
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
            timingValid = rendered-firstRender == series.Count && target.IsCreated() &&
                series.TrueForAll(s => s.rendered == 1 && s.width == target.width && s.height == target.height);
            if (!timingValid)
                Debug.LogError("[RaidSample] invalid render count, reject timing data");
        }

        private void Capture(double elapsed, string chapter)
        {
            if (elapsed < next) return;
            if (manual && inventoryInput)
            {
                var stageCamera = GameObject.Find("InventoryPreviewStage/PortraitCamera");
                if (stageCamera && stageCamera.TryGetComponent<Camera>(out var portrait) && portrait.isActiveAndEnabled)
                    portrait.Render();
            }
            if (overlay) overlay.Render();
            next = elapsed+1.0/15;
            var prior = RenderTexture.active;
            try
            {
                if (!texture) texture = new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                RenderTexture.active = overlay ? overlay.targetTexture : target;
                texture.ReadPixels(new Rect(0,0,target.width,target.height),0,0,false);
                int number = shots.Count-1;
                File.WriteAllBytes(Path.Combine(folder,$"image-{number:D4}.jpg"),texture.EncodeToJPG(90));
                shots.Add(FormattableString.Invariant($"{number},{elapsed:F6},{chapter}"));
                if (manual && (archerInput || inventoryInput))
                {
                    if (chapter == "repeat" && elapsed >= 4.67) SideView("bow", number);
                    if (chapter == "potion" && elapsed >= 8.15) SideView("vial", number);
                    if (chapter == "bandage" && elapsed >= 12.73) SideView("linen", number);
                }
            }
            finally { RenderTexture.active = prior; }
        }

        // Re-render this exact frame with only the camera moved. No second pose evaluation.
        private readonly HashSet<string> sideViews = new();
        private void SideView(string name, int frame)
        {
            if (!sideViews.Add(name) || !actor.TryGetComponent<ISlicePose>(out var pose)) return;
            var eye = view.transform.position;
            var turn = view.transform.rotation;
            var centre = eye + turn * new Vector3(0,-.17f,.26f);
            var point = centre + turn * new Vector3(.94f,.03f,.32f);
            try
            {
                pose.CameraEye(false,out _);
                view.transform.SetPositionAndRotation(point,Quaternion.LookRotation(centre-point));
                view.Render();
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
                if (transit.TimedOut || now-start > 65) throw new TimeoutException("Floor "+sourceFloor+" transit");
                crossings.Add(new Crossing {
                    source = sourceFloor, frame = Time.frameCount, pictures = rendered-previous,
                    server = number, client = raid.Floor, collections = GC.CollectionCount(0),
                    ms = (now-last)*1000, renderMs = submission, sinceHold = now-start,
                    draws = Read(draws), triangles = Read(tris),
                    built = built, visible = visible, active = transit.Active
                });
                previous = rendered;
                last = now;
                if (descentStep == 3 && !transit.Active && live && number == sourceFloor+1 &&
                    raid.Floor == number && visible == built)
                {
                    arrivedAt = now;
                    arrivalRender = rendered;
                    descentStep = 4;
                }
                if (descentStep == 4 && record)
                    Capture((sourceFloor-1)*2.1 + now-arrivedAt, "floor"+number);
                if (descentStep == 4 && now-arrivedAt >= 2 && rendered-arrivalRender >= 10)
                {
                    if (!live || raid.Floor != number || visible != built || !actor)
                        throw new InvalidOperationException("Arrival did not persist");
                    Debug.Log($"[RaidSample] floor={number} holdToReady={arrivedAt-start:F3} renderedAfter={rendered-arrivalRender}");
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
                if (canvas != hud && canvas.name != "CisternControls" && !(inventoryInput && canvas.name == "QuickAccessWheelCanvas")) continue;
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
            var fog = surfaces.First(r=>r.name == "Mist" && r.enabled && r.sharedMaterial.HasProperty("_Raid"));
            var block = new MaterialPropertyBlock();
            fog.GetPropertyBlock(block);
            float mist = block.GetFloat("_FogAmount");
            var wall = surfaces.First(r=>r.name == "Architecture" && r.sharedMaterials.Length > 1);
            wall.GetPropertyBlock(block,0);
            float noise = block.GetFloat("_NoiseAmount");
            var moon = lights.First(l=>l.type == LightType.Directional && l.enabled);
            var beam = fog.sharedMaterial.GetVector("_Beam");
            var glow = fog.sharedMaterial.GetVector("_Glow");
            string prefix = "Emberdelve.SceneEffects.v1."+UnityEngine.Hash128.Compute(folder)+".";
            int saved = PlayerPrefs.GetInt(prefix+"Fog.on",-1);
            Debug.Log($"[RaidFX] {phase} hdr={view.allowHDR} post={data.renderPostProcessing} depth={data.requiresDepthTexture} dither={data.dithering} far={view.farClipPlane} lights={active.Length} shadowCasters={active.Count(l=>l.shadows!=LightShadows.None)} moon={moon.shadowStrength} fog={mist} noise={noise} beam={beam} glow={glow} grain={grain.intensity.value}/{grain.response.value} bloom={bloom.intensity.value} exposure={grade.postExposure.value} tone={tone.mode.value} fogSaved={saved}");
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
            if (enable) list.Insert(0,new LoopNode { type = typeof(ReviewAfterPose), updateDelegate = SampleFrame });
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
                        try { view.Render(); }
                        finally { if (stage == 7) view.transform.SetPositionAndRotation(position,rotation); }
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
                        if (!Emberdelve.Items.OfflineProfileSession.HasRaid)
                            throw new InvalidOperationException("Raid ended before the player was admitted");
                        if (!Bind()) return;
                        start = now;
                        stage = 3;
                        break;
                    case 3:
                        if (descent) { Descend(now); return; }
                        if (tracePhases && warmFrames%30 == 0)
                            visibilityChecks += DakaDaka.CryptDemo.CryptRoomSight.CheckClientVisibility(view);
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
                        if (!monsters) PrepareHud();
                        if (look)
                        {
                            firstRender = rendered;
                            stage = 8;
                            start = now;
                        }
                        else stage = 4;
                        break;
                    case 8:
                        double tour = now-start;
                        if (monsters)
                        {
                            if (tour%chapterSeconds > .16 && mob && mob.gameObject.activeInHierarchy) Capture(tour,currentRole);
                        }
                        else if (cryptStairs) CryptWalk(tour);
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
                        if (tour >= (inventoryInput ? 24 : 12))
                        {
                            Census("end");
                            if (compareEffects) Observe("end");
                            var pool = game.Clients[0].GetExistingSystemManaged<ViewSpawnSystem>().Pool;
                            int rigs = pool.Instances.Count(x => x.Monster != null && x.Object && x.Object.GetComponentInChildren<Animator>(true));
                            Debug.Log($"[RaidSample] look frames={shots.Count-1} renders={rendered-firstRender} monsterRigs={rigs} eye={view.transform.position}");
                            Stop(rigs > 0 && shots.Count > 60 && rendered-firstRender >= shots.Count-1 && (!archerInput || ArcherPassed()) &&
                                (!cryptStairs || climbedOut) && (!inventoryInput || InventoryPassed()) ? 0 : 4);
                        }
                        break;
                    case 4:
                        if (tracePhases) TraceLoop();
                        start = last = now;
                        firstRender = previous = rendered;
                        previousProbe = 0;
                        stage = 5;
                        break;
                    case 5:
                        Measure(now);
                        Commands(now-start);
                        previousProbe = (Time.realtimeSinceStartupAsDouble-now)*1000;
                        if (now-start < duration) return;
                        Commands(-1);
                        Save();
                        EndTrace();
                        Census("end");
                        start = Time.realtimeSinceStartupAsDouble;
                        stage = 6;
                        break;
                    case 6:
                        if (tracePhases && !record)
                            DakaDaka.CryptDemo.CryptRoomSight.CheckClientVisibility(view);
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
            SetCapturePhase(false);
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
            ReleaseCapture();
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
