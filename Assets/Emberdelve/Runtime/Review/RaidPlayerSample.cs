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
        private bool ecs, record, look, monsters, tracePhases, noCounters;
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
        private PlayerRig rig;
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
            review.ecs = Emberdelve.Core.NetLobbyBridge.UseEcs;
            review.tracePhases = args.Contains("-ember-sample-phases");
            review.lifecycle = args.Contains("-ember-sample-lifecycle");
            review.traceHeap = Debug.isDebugBuild && review.lifecycle && args.Contains("-ember-sample-heap");
            if (args.Contains("-ember-sample-extended")) review.visitLimit = 30;
            review.descent = args.Contains("-ember-sample-descent");
            if (review.descent) review.crossings = new List<Crossing>(4096);
            if ((review.lifecycle || review.descent) && !review.ecs)
            {
                Debug.LogError("[RaidSample] Lifecycle and descent require the ECS offline route");
                Application.Quit(2);
                return;
            }
            review.noCounters = review.lifecycle || args.Contains("-ember-sample-no-counters");
            review.folder = Path.GetFullPath(args[at+1]);
            review.record = args.Contains("-ember-sample-video");
            review.look = args.Contains("-ember-sample-look");
            review.compareEffects = args.Contains("-ember-sample-effects");
            review.monsters = review.ecs && args.Contains("-ember-sample-monsters");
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
            if (ecs)
            {
                if (!game) game = FindFirstObjectByType<SliceLauncher>();
                if (!game || game.Clients == null || game.Clients.Length != 1 || game.Mode != LaunchMode.Offline) return false;
                var w = game.Clients[0];
                using var owner = w.EntityManager.CreateEntityQuery(typeof(GhostOwnerIsLocal),typeof(RaidSnapshot),typeof(ViewId),typeof(Health));
                if (!owner.TryGetSingleton<RaidSnapshot>(out var raid) || raid.Phase != RaidPhase.Running ||
                    owner.GetSingleton<Health>().Value <= 0) return false;
                var pool = w.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
                actor = pool.Instances[owner.GetSingleton<ViewId>().Value].Object.transform;
                if (!look && !record) watched = pool;
                view = game.Camera;
                using var controls = w.EntityManager.CreateEntityQuery(typeof(SliceControl));
                var input = controls.GetSingleton<SliceControl>();
                input.Automated = false;
                controls.SetSingleton(input);
            }
            else
            {
                rig = FindObjectsByType<PlayerRig>(FindObjectsSortMode.None).FirstOrDefault(x => x.IsLocallyControlled);
                if (!rig || !rig.IsInPlay || rig.IsDead || !rig.Look) return false;
                actor = rig.transform;
                view = rig.Look.AimTransform.GetComponentInChildren<Camera>();
                if (!view) view = Camera.main;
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
            Debug.Log($"[RaidSample] ecs={ecs} screen={Screen.width}x{Screen.height} target={target.width}x{target.height} quality={QualitySettings.names[QualitySettings.GetQualityLevel()]} vsync={QualitySettings.vSyncCount} cap={Application.targetFrameRate} gpu={SystemInfo.graphicsDeviceName} api={SystemInfo.graphicsDeviceVersion} camera={view.name} fov={view.fieldOfView} actor={actor.name} time={Time.realtimeSinceStartupAsDouble}");
            return true;
        }

        private void Count(ScriptableRenderContext context, Camera camera)
        {
            if (camera == view) rendered++;
        }

        private void Census(string name)
        {
            if (!ecs)
            {
                var enemies = FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None);
                var bots = FindObjectsByType<RoyaleBotController>(FindObjectsSortMode.None);
                string types = string.Join(" ",enemies.GroupBy(x => x.Data ? x.Data.name : x.name).Select(x => $"{x.Key}={x.Count()}"));
                Debug.Log($"[RaidSample] {name} pos={actor.position} hp={rig.CurrentHealth} bots={bots.Length} aliveBots={bots.Count(x => x.TryGetComponent<PlayerRig>(out var b) && !b.IsDead && b.IsInPlay)} mobs={enemies.Length} live={enemies.Count(x=>!x.IsDead)} awake={enemies.Count(x=>!x.IsDormant)} {types}");
                return;
            }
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
            if (ecs)
            {
                var em = game.Server.EntityManager;
                var move = em.GetComponentData<MoveParams>(owner);
                intended = move.Direction.Equals(default(Unity.Mathematics.float3)) ? 0 : move.Speed;
                actual = em.GetComponentData<MoveState>(owner).Speed;
                if (watched != null && HasIndependentProjectile()) remoteFlightFrames++;
            }
            else
            {
                intended = rig.Movement.DesiredMoveIntent.magnitude;
                actual = Time.deltaTime > 0 && series.Count > 0 ?
                    Vector2.Distance(new Vector2(pos.x,pos.z),new Vector2(series[series.Count-1].x,series[series.Count-1].z))/Time.deltaTime : 0;
            }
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
            }
            finally { RenderTexture.active = prior; }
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
            if (ecs)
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
            else
            {
                mob = FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None).Where(x => !x.IsDead)
                    .OrderBy(x => (x.transform.position-actor.position).sqrMagnitude).FirstOrDefault()?.transform;
                bot = FindObjectsByType<RoyaleBotController>(FindObjectsSortMode.None)
                    .Where(x => x.TryGetComponent<PlayerRig>(out var player) && !player.IsDead && player.IsInPlay)
                    .OrderBy(x => (x.transform.position-actor.position).sqrMagnitude).FirstOrDefault()?.transform;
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
                if (canvas != hud && canvas.name != "CisternControls") continue;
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

        private void LateUpdate()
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
                    if (!view || !actor || (ecs && (!game || game.Server == null || !game.Server.IsCreated ||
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
                        Debug.Log("[RaidSample] submitting the game camera explicitly");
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
                        if (!Click("Card_warrior") || !Click("DescendButton")) throw new InvalidOperationException("Lobby selection");
                        stage = 1;
                        break;
                    case 1:
                        if (Click("EnterRaid")) stage = 2;
                        break;
                    case 2:
                        if (ecs && !Emberdelve.Items.OfflineProfileSession.HasRaid)
                            throw new InvalidOperationException("Raid ended before the player was admitted");
                        if (!Bind()) return;
                        start = now;
                        stage = 3;
                        break;
                    case 3:
                        if (descent) { Descend(now); return; }
                        if (tracePhases && ecs && warmFrames%30 == 0)
                            visibilityChecks += DakaDaka.CryptDemo.CryptRoomSight.CheckClientVisibility(view);
                        Commands(-1);
                        if (lifecycle)
                        {
                            if (now-start >= 5 && rendered >= 10) ReturnToLobby();
                            return;
                        }
                        if (now-start < (look ? 3 : Warmup) || rendered < 5) return;
                        if (tracePhases && ecs)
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
                        if (tour >= 12)
                        {
                            Census("end");
                            if (compareEffects) Observe("end");
                            Debug.Log($"[RaidSample] look frames={shots.Count-1} renders={rendered-firstRender} eye={view.transform.position}");
                            Stop(shots.Count > 60 && rendered-firstRender >= shots.Count-1 ? 0 : 4);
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
                        if (tracePhases && ecs && !record)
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
