using System;
using Emberdelve.App;
using Emberdelve.Components;
using Emberdelve.Simulation.World;
using System.IO;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine.Profiling;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Flow;
using Emberdelve.Items;
using Emberdelve.Rules;
using Unity.Entities;
using ConnectionState = Emberdelve.Components.ConnectionState;
using Unity.NetCode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    [InitializeOnLoad]
    public static class EmberdelveNetEcsEscapeGate
    {
        private const string Pending = "Emberdelve.NetEcsEscape";
        private const int Seed = 2043687868;
        private static int frame, checks, stage;
        private static int run, floor = 1, nextFrame;
        private static SliceLauncher game, remote;
        private static World[] clients;
        private static World server;
        private static OfflineProfile profile;
        private static EcsRaidProfile bridge;
        private static string expectedKit, expectedAmmo, lastStep;
        private static double phaseTime;
        private static long firstBytes;
        private static AsyncOperation unload;
        private static bool detached;
        private static readonly long[] samples = new long[10];
        private static double deadline;

        static EmberdelveNetEcsEscapeGate()
        {
            if (Application.isBatchMode && SessionState.GetBool(Pending,false)) EditorApplication.update += Poll;
        }

        public static void Run()
        {
            EcsProbeGates.RequireBatch();
            EditorSceneManager.OpenScene(EmberdelveEcsSliceBuilder.FloorScene);
            var launcher = Object.FindFirstObjectByType<SliceLauncher>();
            launcher.Players = 2;
            launcher.SimulateFloorTransport = true;
            launcher.FloorNumber = 1;
            launcher.FloorSeedValue = Seed;
            SessionState.SetBool(Pending,true);
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
            EditorApplication.EnterPlaymode();
        }

        private static void Check(bool valid, string description)
        {
            if (!valid) throw new InvalidOperationException(description);
            ++checks;
        }

        private static void Finish(bool pass)
        {
            profile?.Dispose();
            SessionState.EraseBool(Pending);
            EditorApplication.update -= Poll;
            EcsProbeGates.Report("NetEcsEscape",pass,checks);
        }

        private static T Read<T>(EntityManager em) where T : unmanaged, IComponentData
        {
            using var q = em.CreateEntityQuery(typeof(T));
            return q.GetSingleton<T>();
        }

        private static void StartNext()
        {
            floor = 1;
            stage = 0;
            game.Players = 1;
            game.Mode = run == 1 ? LaunchMode.Dedicated : LaunchMode.Offline;
            if (run >= 2)
            {
                var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Emberdelve/Data/EmberdelveGameConfig.asset");
                bool archer = run%2 != 0;
                var hero = AssetDatabase.LoadAssetAtPath<CharacterClassData>(
                    "Assets/Emberdelve/Data/Class_"+(archer ? "Archer" : "Warrior")+".asset");
                string root = Path.Combine(Application.temporaryCachePath,"RaidProof",Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(root);
                Check(OfflineProfile.TryOpen(Path.Combine(root,"save.json"),config.itemCatalog,hero,out profile,out string error),error);
                Check(profile.BeginRoyaleRaid(out _,out var kit,out var ammo,out error),error);
                expectedKit = kit.ToJson();
                expectedAmmo = ammo.ToJson();
                bridge = new EcsRaidProfile(profile,kit,ammo);
                game.Profile = bridge;
                game.LocalKit = archer ? SliceLoadout.Archer : SliceLoadout.Warrior;
            }
            game.StartSession();
            if (run == 1)
            {
                Check(game.Clients.Length == 0,"Dedicated launcher created a client");
                remote = new GameObject("Independent UDP client").AddComponent<SliceLauncher>();
                remote.Content = game.Content;
                remote.Modules = game.Modules;
                remote.Mode = LaunchMode.Client;
                remote.Port = game.Launch.Address.Port;
                remote.LocalKit = SliceLoadout.Archer;
                remote.SimulateFloorTransport = true;
            }
            phaseTime = Time.realtimeSinceStartupAsDouble;
        }

        private static void Controls(World client, bool hold)
        {
            using var q = client.EntityManager.CreateEntityQuery(typeof(SliceControl));
            var input = q.GetSingleton<SliceControl>();
            input.Next.Interact = hold;
            q.SetSingleton(input);
        }

        private static bool Ready(EntityManager em, int number)
        {
            using var state = em.CreateEntityQuery(typeof(RaidState));
            if (!state.TryGetSingleton<RaidState>(out var phase) || phase.Phase != RaidPhase.Running ||
                Read<FloorPhase>(em).Number != number) return false;
            using var members = em.CreateEntityQuery(typeof(ConnectionState),typeof(NetworkStreamInGame));
            if (members.CalculateEntityCount() != clients.Length) return false;
            foreach (var client in clients)
            {
                using var owner = client.EntityManager.CreateEntityQuery(typeof(GhostOwnerIsLocal),typeof(RaidSnapshot));
                if (!owner.TryGetSingleton<RaidSnapshot>(out var view) || view.Floor != number ||
                    view.Phase != RaidPhase.Running || view.Members != (game.Mode == LaunchMode.Offline ? 16 : clients.Length+1)) return false;
                if (Read<FloorBuilt>(client.EntityManager).Fingerprint != Read<FloorBuilt>(em).Fingerprint) return false;
            }
            return true;
        }

        private static void AdvanceToWave(EntityManager em)
        {
            using var timer = em.CreateEntityQuery(ComponentType.ReadWrite<RaidClock>());
            var clock = timer.GetSingleton<RaidClock>();
            Check(clock.Floor == floor && clock.Started.IsValid && !clock.Expired,"Floor timer");
            if (floor == 3) return;
            clock.Started = Read<NetworkTime>(em).ServerTick;
            clock.Started.Subtract((uint)(clock.DurationTicks*3/4));
            timer.SetSingleton(clock);
        }

        private static void PlaceGroup(EntityManager em)
        {
            var grid = Read<NavGrid>(em);
            var point = grid.Center(Read<GateSites>(em).A);
            // The fixture starts the hold after room combat. Use the same damage queue as a lethal hit.
            using var nearby = em.CreateEntityQuery(new EntityQueryDesc {
                All = new [] { ComponentType.ReadOnly<DamageEvent>() },
                Any = game.Mode == LaunchMode.Offline
                    ? new [] { ComponentType.ReadOnly<EnemyBrain>(), ComponentType.ReadOnly<BotTag>() }
                    : new [] { ComponentType.ReadOnly<EnemyBrain>() }
            });
            using var threats = nearby.ToEntityArray(Allocator.Temp);
            foreach (var actor in threats)
            {
                var at = em.GetComponentData<LocalTransform>(actor).Position;
                if (math.distance(at,point) <= 24)
                    em.GetBuffer<DamageEvent>(actor).Add(new DamageEvent { Tick = Read<NetworkTime>(em).ServerTick,
                        Point = at+math.up(), Amount = 10000 });
            }
            using var members = em.CreateEntityQuery(typeof(ConnectionState),typeof(NetworkStreamInGame));
            using var players = members.ToComponentDataArray<ConnectionState>(Allocator.Temp);
            foreach (var player in players)
            {
                var pose = em.GetComponentData<LocalTransform>(player.Character);
                pose.Position = point + new float3(players.Length == 1 ? 0 : player.Slot == 0 ? -.58f : .58f,.03f,0);
                em.SetComponentData(player.Character,pose);
                Check(em.GetComponentData<FloorResident>(player.Character).Floor == floor,"Unmoved actor");
            }
        }

        private static void Lifecycle(double now)
        {
            if (game.Failure != null || remote && remote.Failure != null)
                throw new InvalidOperationException(game.Failure ?? remote.Failure);
            if (!game.Running || remote && !remote.Running)
            {
                if (game.Running || remote && remote.Running) return;
                Check(stage == 3 && floor == 3 && game.Result.Outcome == RaidPhase.Extracted,"Missing extraction " + game.Result.Outcome);
                if (remote)
                {
                    Check(remote.Server == null && remote.Result.Number == game.Result.Number &&
                        remote.Result.Outcome == RaidPhase.Extracted,"Dedicated receipt");
                    Object.Destroy(remote.gameObject);
                    remote = null;
                }
                Check(!server.IsCreated,"Server remained live");
                foreach (var client in clients) Check(!client.IsCreated,"Client remained live");
                if (profile != null)
                {
                    var ready = profile.Snapshot;
                    Check(string.IsNullOrEmpty(profile.ActiveRaid),"Lease retained");
                    Check(ready.Ready.ToJson() == expectedKit,"Returned kit "+ready.Ready.ToJson()+" expected "+expectedKit);
                    Check(ready.Ammunition.ToJson() == expectedAmmo,"Returned ammunition "+ready.Ammunition.ToJson()+" expected "+expectedAmmo);
                    long revision = profile.Revision;
                    Check(bridge.Finish(default,Entity.Null,game.Result,out _) && profile.Revision == revision,"Duplicate credited twice");
                    profile.Dispose();
                    profile = null;
                }
                Debug.Log($"[Escape] run={run+1} {game.Mode} floor=3 items={game.Result.Units} extracted, worlds disposed");
                detached = true;
                nextFrame = frame+4;
                return;
            }
            server = game.Server;
            clients = remote ? remote.Clients : game.Clients;
            if (server == null || clients == null || clients.Length == 0) return;
            var em = server.EntityManager;
            if (now-phaseTime > 60 && (run != 0 || floor != 1 || stage != 0))
            {
                var clock = Read<RaidClock>(em);
                throw new TimeoutException($"Step {run}/{floor}/{stage}, phase={Read<RaidState>(em).Phase}, clock={clock.Floor}/{clock.RemainingTicks}, holds={Read<DescentPortal>(em).Groups}");
            }
            if (stage == 3 && now-phaseTime > 8 && frame%45 == 0)
            {
                using var inspect = em.CreateEntityQuery(typeof(GroupHold));
                foreach (var hold in inspect.GetSingletonBuffer<GroupHold>(true))
                    Debug.Log($"[Escape] waiting {hold.Floor} gate={hold.Gate} ticks={hold.Ticks}, pos={em.GetComponentData<LocalTransform>(hold.Actor).Position} hp={em.GetComponentData<Health>(hold.Actor).Value}");
            }
            if (stage == 0)
            {
                if (!Ready(em,floor)) return;
                using var rooms = em.CreateEntityQuery(typeof(RoomPlacement));
                using var mobs = em.CreateEntityQuery(typeof(EnemyBrain));
                Check(rooms.CalculateEntityCount() == 9 && mobs.CalculateEntityCount() == (floor == 1 ? 12 : 8),"Floor duplicated or incomplete");
                if (game.Mode == LaunchMode.Offline)
                {
                    using var rivals = em.CreateEntityQuery(typeof(BotBrain),typeof(BotTag),typeof(PartyMember));
                    using var bots = rivals.ToEntityArray(Allocator.Temp);
                    int archers = 0, warriors = 0;
                    var seats = new System.Collections.Generic.HashSet<int>();
                    var ids = new System.Collections.Generic.HashSet<int>();
                    foreach (var actor in bots)
                    {
                        if (em.GetComponentData<CombatKitRef>(actor).Value.Value.Preset == SliceLoadout.Archer) archers++;
                        if (em.GetComponentData<CombatKitRef>(actor).Value.Value.Preset == SliceLoadout.Warrior) warriors++;
                        seats.Add(em.GetComponentData<PartyMember>(actor).Slot);
                        ids.Add(em.GetComponentData<PlayerIdentity>(actor).Value);
                    }
                    Check(bots.Length == 15 && seats.Count == 15 && ids.Count == 15 && archers == 8 && warriors == 7,
                        "Solo roster must contain fifteen distinct rivals, eight archers and seven warriors");
                }
                AdvanceToWave(em);
                stage = 1;
                phaseTime = now;
            }
            else if (stage == 1)
            {
                var portal = Read<DescentPortal>(em);
                if (portal.Groups == 0) return;
                Check(portal.Groups == (floor < 3 ? 2 : 1),"Wave timing");
                if (run == 0 && floor == 1)
                {
                    using var members = em.CreateEntityQuery(typeof(ConnectionState));
                    using var rows = members.ToComponentDataArray<ConnectionState>(Allocator.Temp);
                    if (!em.GetComponentData<Health>(rows[0].Character).Hurt.IsValid) return;
                    Check(Read<ZoneState>(em).Phase == 2,"No swarm damage");
                }
                PlaceGroup(em);
                Controls(clients[0],true);
                stage = 2;
                phaseTime = now;
            }
            else if (stage == 2)
            {
                if (clients.Length == 2)
                {
                    if (run == 0 && floor == 1 && now-phaseTime < 2.7) return;
                    Check(Read<FloorPhase>(em).Number == floor && !Read<FloorTransit>(em).Active,"Partial party went through");
                    Controls(clients[1],true);
                }
                stage = 3;
            }
            else if (stage == 3 && floor < 3 && (Read<FloorTransit>(em).Active || Read<FloorPhase>(em).Number > floor))
            {
                foreach (var client in clients) Controls(client,false);
                ++floor;
                stage = 0;
                phaseTime = now;
            }
        }

        private static void Poll()
        {
            if (!EditorApplication.isPlaying || !Application.isPlaying || frame == Time.frameCount) return;
            frame = Time.frameCount;
            try
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (deadline == 0) { deadline = now+1000; phaseTime = now; }
                if (now > deadline) throw new TimeoutException(lastStep);
                if (!game)
                {
                    game = Object.FindFirstObjectByType<SliceLauncher>();
                    if (!game || !game.Running) { game = null; return; }
                    Check(RaidProgressRules.Waves(269,600,1) == 0 && RaidProgressRules.Waves(270,600,1) == 1 &&
                        RaidProgressRules.Waves(432,600,1) == 2 && RaidProgressRules.Waves(540,600,1) == 3 &&
                        RaidProgressRules.Waves(600,600,1) == 0,"Wave boundary");
                    Check(RaidProgressRules.Radius(480,600,100,out int phase) == 28 && phase == 3,"Swarm boundary");
                }
                if (detached)
                {
                    if (frame < nextFrame) return;
                    if (unload == null) { unload = Resources.UnloadUnusedAssets(); return; }
                    if (!unload.isDone) return;
                    unload = null;
                    // Editor and streaming worlds can appear asynchronously. No gameplay world may remain.
                    foreach (var world in World.All)
                    {
                        if (run == 0) Debug.Log("[Escape] after unload " + world.Name + " " + world.Flags);
                        Check(world != server && Array.IndexOf(clients,world) < 0 && !world.IsServer() && !world.IsClient(),
                            "World retained after unload " + world.Name);
                    }
                    server = null;
                    clients = null;
                    bridge = null;
                    if (run >= 2)
                    {
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                        GC.Collect();
                        long used = Profiler.GetTotalAllocatedMemoryLong();
                        samples[run-2] = used;
                        if (run == 2) firstBytes = used;
                        Debug.Log($"[Escape] idle={used} delta={used-firstBytes} worlds={World.All.Count}");
                    }
                    if (++run == 12)
                    {
                        Debug.Log("[Escape] ten offline samples, bytes "+string.Join(",",samples));
                        Finish(true);
                        return;
                    }
                    detached = false;
                    StartNext();
                    return;
                }
                string step = run+"/"+floor+"/"+stage;
                if (step != lastStep) { Debug.Log("[Escape] step "+step); lastStep = step; }
                Lifecycle(now);
            }
            catch (Exception ex)
            {
                Debug.LogError("[Escape] " + ex);
                Finish(false);
            }
        }
    }
}
