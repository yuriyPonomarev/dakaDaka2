#if UNITY_EDITOR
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
        private static string expectedKit, expectedAmmo, lastStep, saveFile;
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

        private static bool RivalsOnly => SessionState.GetBool(Pending+".Rivals",false);
        public static void Run() => Begin(false);
        public static void RunRivals() => Begin(true);

        private static bool DoorsOnly => SessionState.GetBool(Pending+".Doors",false);
        public static void RunDoorQueue() => Begin(true,true);
        private static bool LobbyOnly => SessionState.GetBool(Pending+".Lobby",false);
        public static void RunLobby() => Begin(false,false,true);

        private static void Begin(bool rivals, bool doors = false, bool lobby = false)
        {
            EcsProbeGates.RequireBatch();
            SessionState.SetBool(Pending+".Rivals",rivals);
            SessionState.SetBool(Pending+".Doors",doors);
            SessionState.SetBool(Pending+".Lobby",lobby);
            // Reloading the active floor in Play uses the editor backup of that scene.
            // Start outside NetworkFloor so both lobby transitions load the shipped launcher.
            if (lobby) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            else
            {
                EditorSceneManager.OpenScene(EmberdelveEcsSliceBuilder.FloorScene);
                var launcher = Object.FindFirstObjectByType<SliceLauncher>();
                launcher.Players = rivals ? 1 : 2;
                if (rivals) launcher.Port = 0;
                launcher.SimulateFloorTransport = true;
                launcher.FloorNumber = 1;
                launcher.FloorSeedValue = Seed;
            }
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
            string name = LobbyOnly ? "NetEcsEscape.RunLobby" : DoorsOnly ? "NetEcsEscape.RunDoorQueue" : RivalsOnly ? "NetEcsEscape.RunRivals" : "NetEcsEscape";
            SessionState.EraseBool(Pending+".Rivals");
            SessionState.EraseBool(Pending+".Doors");
            SessionState.EraseBool(Pending+".Lobby");
            EcsProbeGates.Report(name,pass,checks);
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
                bool archer = run%2 != 0 || run == 12;
                var hero = AssetDatabase.LoadAssetAtPath<CharacterClassData>(
                    "Assets/Emberdelve/Data/Class_"+(archer ? "Archer" : "Warrior")+".asset");
                if (run != 12)
                {
                    string root = Path.Combine(Application.temporaryCachePath,"RaidProof",Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(root);
                    saveFile = Path.Combine(root,"save.json");
                }
                Check(OfflineProfile.TryOpen(saveFile,config.itemCatalog,hero,out profile,out string error),error);
                LoadoutSnapshot kit;
                OfflineAmmunition ammo;
                if (run == 12)
                {
                    // Reuse the last extracted archer's real gear and ammunition.
                    Check(profile.BeginEcsRaid(false,out _,out kit,out ammo,out error),error);
                    Check(kit.equipment.entries.Length > 0 && kit.ToJson() == expectedKit && ammo.ToJson() == expectedAmmo,
                        "Refusal probe must start with the actual extracted loadout");
                }
                else Check(profile.BeginEcsRaid(true,out _,out kit,out ammo,out error),error);
                expectedKit = kit.ToJson();
                expectedAmmo = ammo.ToJson();
                bridge = new EcsRaidProfile(profile,kit,ammo);
                game.Profile = bridge;
                game.LocalKit = archer ? SliceLoadout.Archer : SliceLoadout.Warrior;
                game.LocalSkills = run == 2 || run == 3 ? Net.Rules.SkillNetLimits.PackKit(3,0,2,3) : 0;
                if (run == 12) game.LocalSkills = 0x04030101u; // Repeated active, rejected by the server.
            }
            game.StartSession();
            if (run == 1)
            {
                Check(game.Clients.Length == 0,"Dedicated launcher created a client");
                remote = new GameObject("Independent UDP client").AddComponent<SliceLauncher>();
                remote.Content = game.Content;
                remote.ModuleCatalogs = game.ModuleCatalogs;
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

        // Focused route and descent proof. Only this fixture isolates one rival,
        // shortens the wave timer and positions participants for the holds.
        private static Entity runner, obstruction;
        private static int barrierCell, destination;
        private static bool avoided;
        private static float lateral;
        private static InventoryItem[] gear;
        private static ItemAffix[] properties;
        private static int loaded, reserve;
        private static uint weapon;
        private const int Runner = -100;

        private static void CheckBag(EntityManager em, Entity actor)
        {
            var items = em.GetBuffer<InventoryItem>(actor,true);
            var affixes = em.GetBuffer<ItemAffix>(actor,true);
            Check(items.Length == gear.Length && affixes.Length == properties.Length,"Extra or missing stacks/affixes");
            for (int i = 0; i < items.Length; ++i) Check(items[i].Equals(gear[i]),"Changed stack "+i);
            for (int i = 0; i < affixes.Length; ++i) Check(affixes[i].Equals(properties[i]),"Changed affix "+i);
            using var bags = em.CreateEntityQuery(typeof(InventoryItem));
            using var owners = bags.ToEntityArray(Allocator.Temp);
            var ids = new System.Collections.Generic.HashSet<ulong>();
            foreach (var owner in owners)
                foreach (var item in em.GetBuffer<InventoryItem>(owner,true))
                    if (item.Uid == 0 || !ids.Add(item.Uid)) throw new InvalidOperationException("Duplicate stack "+item.Uid);
        }

        private static void PrepareRunner(EntityManager em)
        {
            using var chests = em.CreateEntityQuery(typeof(ChestState));
            using var transfers = em.CreateEntityQuery(typeof(RivalArrival));
            Check(chests.CalculateEntityCount() == 9 && transfers.IsEmptyIgnoreFilter,"Stale loot or unclaimed reservation");
            using var participants = em.CreateEntityQuery(typeof(PlayerIdentity),typeof(Health));
            using var actors = participants.ToEntityArray(Allocator.Temp);
            runner = Entity.Null;
            foreach (var actor in actors)
            {
                if (em.GetComponentData<PlayerIdentity>(actor).Value == Runner) { runner = actor; continue; }
                if (!em.HasComponent<BotTag>(actor) && !em.HasComponent<EnemyBrain>(actor)) continue;
                if (em.HasComponent<BotTag>(actor) && floor > 1)
                    Check(em.GetComponentData<PlayerIdentity>(actor).Value <= -100-(floor-1)*RoyaleRoster.MaxParticipants,
                        "Dead rival identity reused");
                em.GetBuffer<DamageEvent>(actor).Add(new DamageEvent { Tick = Read<NetworkTime>(em).ServerTick,
                    Point = em.GetComponentData<LocalTransform>(actor).Position, Amount = 10000 });
            }
            Check(runner != Entity.Null && em.GetComponentData<PartyMember>(runner).Slot == 2 &&
                em.GetComponentData<FloorResident>(runner).Floor == floor &&
                em.GetComponentData<CombatKitRef>(runner).Value.Value.Preset == SliceLoadout.Archer,"Rival lost its seat or class");
            var ammo = em.GetComponentData<AmmoState>(runner);
            var hp = em.GetComponentData<Health>(runner);
            if (floor > 1)
            {
                CheckBag(em,runner);
                CheckVitals(hp,ammo,em.GetComponentData<WeaponState>(runner),"spawn");
                Debug.Log($"[Rivals] floor={floor} restored={Runner} hp={hp.Value} ammo={ammo.Loaded}/{ammo.Reserve} stacks={gear.Length}");
                return;
            }
            var grid = Read<NavGrid>(em);
            // Put a real solid collider in an otherwise passable three-lane
            // strip after the grid was baked. The planner still sees a straight path.
            for (int c = grid.Width+2; c < grid.Width*grid.Width-grid.Width-2; ++c)
            {
                if (c%grid.Width < 2 || c%grid.Width >= grid.Width-2 ||
                    math.distance(grid.Center(c),grid.Center(grid.Start)) < 32) continue;
                bool clear = true;
                for (int z = -1; z <= 1; ++z)
                for (int x = -2; x <= 2; ++x)
                {
                    var node = grid.Graph.Value.Nodes[c+x+z*grid.Width];
                    if (!node.Walkable || node.Links != 255 || math.abs(node.Height) > .05f) clear = false;
                }
                if (!clear) continue;
                foreach (var actor in actors)
                    if (math.distance(grid.Center(c),em.GetComponentData<LocalTransform>(actor).Position) < 4) clear = false;
                if (!clear) continue;
                barrierCell = c;
                break;
            }
            Check(barrierCell > 0,"No clear strip for obstacle");
            destination = barrierCell+2;
            var at = grid.Center(barrierCell)+math.up()*.61f;
            obstruction = em.CreateEntity();
            em.AddComponentData(obstruction,LocalTransform.FromPosition(at));
            em.AddComponentData(obstruction,new LocalToWorld { Value = float4x4.Translate(at) });
            em.AddSharedComponent(obstruction,new Unity.Physics.PhysicsWorldIndex());
            em.AddComponentData(obstruction,new Unity.Physics.PhysicsCollider { Value = Read<FloorShapes>(em).Barrel });
            em.SetComponentData(runner,LocalTransform.FromPosition(grid.Center(barrierCell-2)+math.up()*.02f));
            em.SetComponentData(runner,new BotBrain { Rival = true, Outfitted = true });
            em.SetComponentData(runner,new PathRequest { Goal = destination });
            em.GetBuffer<PathStep>(runner).Clear();
            using var patrol = em.CreateEntityQuery(typeof(BotPatrolStop));
            var stops = em.GetBuffer<BotPatrolStop>(patrol.GetSingletonEntity());
            for (int i = 0; i < stops.Length; ++i) stops.ElementAt(i).Cell = destination;
        }

        private static void CheckVitals(Health hp, AmmoState ammo, WeaponState hands, string phase)
        {
            Debug.Log($"[Rivals] {phase} floor={floor} hp={hp.Value} ammo={ammo.Loaded}/{ammo.Reserve} weapon={hands.Weapon}");
            Check(hp.Value == 41,$"{phase} HP {hp.Value} expected 41");
            Check(ammo.Loaded == loaded && ammo.Reserve == reserve,$"{phase} ammo {ammo.Loaded}/{ammo.Reserve} expected {loaded}/{reserve}");
            Check(hands.Weapon == weapon,$"{phase} weapon {hands.Weapon} expected {weapon}");
        }

        private static void StartRivalHold(EntityManager em)
        {
            var hp = em.GetComponentData<Health>(runner);
            if (floor == 1)
            {
                hp.Value = 41;
                var ammo = em.GetComponentData<AmmoState>(runner);
                ammo.Loaded = loaded = 3;
                ammo.Reserve = reserve = 5;
                em.SetComponentData(runner,ammo);
                weapon = em.GetComponentData<WeaponState>(runner).Weapon;
                gear = em.GetBuffer<InventoryItem>(runner,true).AsNativeArray().ToArray();
                Check(gear.Length > 0 && weapon != 0,"Empty runner loadout");
                properties = em.GetBuffer<ItemAffix>(runner,true).AsNativeArray().ToArray();
                var enhanced = Array.FindAll(gear, row => row.Rarity != 0);
                Check(enhanced.Length == 1 && enhanced[0].X == -1 && properties.Length > 0 &&
                    AffixRarities.TryExpectedAffixCount(enhanced[0].Rarity, out var expected) && expected == properties.Length &&
                    Array.TrueForAll(properties, p => p.Uid == enhanced[0].Uid && p.Property != 0),
                    "Expected one worn rival item with its own rolled properties");
            }
            // Start the damage-free hold before advancing the zone. Otherwise
            // the accelerated swarm can already have queued a hit at the old position.
            hp.Hurt = Read<NetworkTime>(em).ServerTick;
            em.SetComponentData(runner,hp);
            int cell = Read<GateSites>(em).A;
            em.SetComponentData(runner,LocalTransform.FromPosition(Read<NavGrid>(em).Center(cell)+math.up()*.02f));
            em.SetComponentData(runner,new BotBrain { Rival = true, Outfitted = true });
            em.SetComponentData(runner,new PathRequest { Goal = cell });
            em.GetBuffer<PathStep>(runner).Clear();
            em.SetComponentData(runner,default(PlayerCommand));
        }

        private static bool RivalDeparted(EntityManager em)
        {
            if (em.HasComponent<BotBrain>(runner)) return false;
            using var transfers = em.CreateEntityQuery(typeof(RivalArrival));
            if (floor < RaidProgressRules.FinalFloor)
            {
                var waiting = transfers.GetSingletonEntity();
                var arrival = em.GetComponentData<RivalArrival>(waiting);
                Check(arrival.Player == Runner && arrival.Floor == floor+1 && arrival.Slot == 2 &&
                    !em.HasComponent<GhostInstance>(waiting),"Wrong destination or public reservation");
                CheckVitals(arrival.Health,arrival.Ammo,arrival.Hands,"portal");
                CheckBag(em,waiting);
            }
            else
            {
                using var extracted = em.CreateEntityQuery(typeof(RetainedBag));
                var bag = extracted.GetSingletonEntity();
                Check(transfers.IsEmptyIgnoreFilter && em.GetComponentData<RetainedBag>(bag).Player == Runner,"Bad final custody");
                CheckBag(em,bag);
            }
            Check(!Read<FloorTransit>(em).Active && Read<DescentPortal>(em).Capacity == 1,"Rival changed the human hold");
            Debug.Log($"[Rivals] floor={floor} independent departure={Runner} extracted={floor == 3}");
            return true;
        }

        private static Entity testDoor, first, second, third;
        private static bool opened, passedFirst, passedSecond, passedThird, queued;
        private static NetworkTick began;

        private static void DoorQueue(EntityManager em)
        {
            if (stage == 0)
            {
                if (!Ready(em,1)) return;
                testDoor = first = second = third = Entity.Null;
                opened = passedFirst = passedSecond = passedThird = queued = false;
                // Fix only the destinations. All three rivals use the real route, controller,
                // look ray, hold command, latch, hinge and collisions throughout.
                server.Unmanaged.ResolveSystemStateRef(server.GetExistingSystem<BotPlanSystem>()).Enabled = false;
                server.Unmanaged.ResolveSystemStateRef(server.GetExistingSystem<PerceptionSystem>()).Enabled = false;
                server.Unmanaged.ResolveSystemStateRef(server.GetExistingSystem<BrainSystem>()).Enabled = false;
                var grid = Read<NavGrid>(em);
                using var population = em.CreateEntityQuery(typeof(PathRequest),typeof(LocalTransform));
                using var actors = population.ToEntityArray(Allocator.Temp);
                foreach (var actor in actors)
                {
                    var p = em.GetComponentData<LocalTransform>(actor).Position;
                    em.SetComponentData(actor,new PathRequest { Goal = grid.Index(p) });
                    em.GetBuffer<PathStep>(actor).Clear();
                    if (em.HasComponent<AggroTarget>(actor)) em.SetComponentData(actor,default(AggroTarget));
                    if (!em.HasComponent<BotBrain>(actor) || em.GetComponentData<Health>(actor).Value <= 0) continue;
                    em.SetComponentData(actor,new BotBrain { Rival = true, Outfitted = true });
                    if (first == Entity.Null) first = actor;
                    else if (second == Entity.Null) second = actor;
                    else if (third == Entity.Null) third = actor;
                }
                Check(third != Entity.Null,"Missing rivals");
                using var doors = em.CreateEntityQuery(typeof(DoorLatch),typeof(LocalTransform));
                using var candidates = doors.ToEntityArray(Allocator.Temp);
                foreach (var door in candidates)
                {
                    if (em.GetComponentData<DoorLatch>(door).Open) continue;
                    var pose = em.GetComponentData<LocalTransform>(door);
                    int a = grid.Index(pose.TransformPoint(new float3(-.5f,0,-2.5f)));
                    int b = grid.Index(pose.TransformPoint(new float3(-.5f,0,2.5f)));
                    if (a < 0 || b < 0 || !grid.Graph.Value.Nodes[a].Walkable || !grid.Graph.Value.Nodes[b].Walkable) continue;
                    int c = grid.Index(pose.TransformPoint(new float3(.5f,0,-2.5f)));
                    int d = grid.Index(pose.TransformPoint(new float3(.5f,0,2.5f)));
                    if (c < 0 || d < 0 || c == a || d == b || !grid.Graph.Value.Nodes[c].Walkable ||
                        !grid.Graph.Value.Nodes[d].Walkable) continue;
                    var route = em.GetBuffer<PathStep>(first);
                    FloorNavigation.Search(grid,a,b,route);
                    if (route.IsEmpty || route.Length*grid.Pitch > 7f) { route.Clear(); continue; }
                    var parallel = em.GetBuffer<PathStep>(third);
                    FloorNavigation.Search(grid,c,d,parallel);
                    if (parallel.IsEmpty || parallel.Length*grid.Pitch > 7f) { parallel.Clear(); route.Clear(); continue; }
                    testDoor = door;
                    em.SetComponentData(third,LocalTransform.FromPosition(grid.Center(c)+math.up()*.02f));
                    em.SetComponentData(third,new PathRequest { Goal = d });
                    em.SetComponentData(first,LocalTransform.FromPosition(grid.Center(a)+math.up()*.02f));
                    em.SetComponentData(second,LocalTransform.FromPosition(grid.Center(b)+math.up()*.02f));
                    em.SetComponentData(first,new PathRequest { Goal = b });
                    em.SetComponentData(second,new PathRequest { Goal = a });
                    break;
                }
                Check(testDoor != Entity.Null,"No short route through a closed door");
                began = Read<NetworkTime>(em).ServerTick;
                stage = 1;
                return;
            }

            var frame = em.GetComponentData<LocalTransform>(testDoor);
            var lane = em.GetComponentData<DoorLatch>(testDoor);
            float3 left = frame.InverseTransformPoint(em.GetComponentData<LocalTransform>(first).Position);
            float3 right = frame.InverseTransformPoint(em.GetComponentData<LocalTransform>(second).Position);
            float3 other = frame.InverseTransformPoint(em.GetComponentData<LocalTransform>(third).Position);
            int elapsed = Read<NetworkTime>(em).ServerTick.TicksSince(began);
            if (opened && !lane.Open) throw new InvalidOperationException("Bot closed the door on its peer");
            opened |= lane.Open;
            queued |= lane.Passing == first && math.abs(right.x) > .85f || lane.Passing == second && math.abs(left.x) > .85f;
            passedFirst |= left.z > 1.65f;
            passedSecond |= right.z < -1.65f;
            passedThird |= other.z > 1.65f;
            if (elapsed > SliceRoom.Hz*8)
                throw new TimeoutException($"Door open={opened} owner={lane.Passing} queued={queued} first={left} second={right} third={other}");
            if (!passedFirst || !passedSecond || !passedThird) return;
            Check(opened && queued && lane.Passing == Entity.Null,"Missing open, yield or release");
            Debug.Log($"[Escape] door queue passed ticks={elapsed} first={left} second={right} third={other}");
            game.CloseSession();
            Check(!server.IsCreated && !clients[0].IsCreated,"Door test retained a world");
            Finish(true);
        }

        private static void Lifecycle(double now)
        {
            if (run == 12)
            {
                if (now-phaseTime > 30) throw new TimeoutException("Malformed loadout did not disconnect");
                if (game.Running)
                {
                    using var pending = game.Server.EntityManager.CreateEntityQuery(typeof(EntryLoadout));
                    if (!pending.IsEmptyIgnoreFilter) stage = 1;
                    return;
                }
                Check(stage == 1 && game.Failure == "Raid connection lost" && game.Result.Number == 0,
                    "Expected a refusal between staging and admission");
                var restored = profile.Snapshot;
                Check(string.IsNullOrEmpty(profile.ActiveRaid) && restored.Ready.ToJson() == expectedKit &&
                    restored.Ammunition.ToJson() == expectedAmmo,"Refused admission lost or duplicated gear or ammunition");
                Debug.Log("[Escape] rejected duplicate skill, extracted gear and ammunition restored");
                Finish(true);
                return;
            }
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
                if (RivalsOnly) { Finish(true); return; }
                detached = true;
                nextFrame = frame+4;
                return;
            }
            server = game.Server;
            clients = remote ? remote.Clients : game.Clients;
            if (server == null || clients == null || clients.Length == 0) return;
            var em = server.EntityManager;
            if (DoorsOnly) { DoorQueue(em); return; }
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
                Check(rooms.CalculateEntityCount() == 9 && mobs.CalculateEntityCount() == (floor == 1 ? 10 : 8),"Floor duplicated or incomplete");
                if (run == 2)
                {
                    var view = clients[0].GetExistingSystemManaged<Emberdelve.View.RoomViewSystem>();
                    var hud = clients[0].GetExistingSystemManaged<Emberdelve.UI.HudBindSystem>();
                    var source = FloorCatalogImporter.Catalog(floor).Modules;
                    var catalog = Read<FloorCatalog>(em);
                    ref var spec = ref catalog.Value.Value.Floors[floor-1];
                    Check(source.Length == spec.Modules.Length,
                        "Baked and presented module counts differ on floor " + floor);
                    for (int i = 0; i < source.Length; i++)
                    {
                        var prefab = source[i].gameObject;
                        Check(view.GetModule(floor,i) == prefab && hud.ModuleName(floor,i) == prefab.name,
                            $"Incorrect room model or HUD name for floor {floor}, module {i}");
                    }
                }
                if (game.Mode == LaunchMode.Offline)
                {
                    using var rivals = em.CreateEntityQuery(typeof(BotBrain),typeof(BotTag),typeof(PartyMember));
                    using var bots = rivals.ToEntityArray(Allocator.Temp);
                    using var room = em.CreateEntityQuery(typeof(RoomLoadout));
                    var kits = room.GetSingletonBuffer<RoomLoadout>(true);
                    uint archer = em.GetComponentData<ClassRef>(kits[(int)SliceLoadout.Archer].Prefab).Id;
                    uint warrior = em.GetComponentData<ClassRef>(kits[(int)SliceLoadout.Warrior].Prefab).Id;
                    int archers = 0, warriors = 0;
                    var seats = new System.Collections.Generic.HashSet<int>();
                    var ids = new System.Collections.Generic.HashSet<int>();
                    foreach (var actor in bots)
                    {
                        // A warrior can carry the short sword or the greatsword preset.
                        uint role = em.GetComponentData<ClassRef>(actor).Id;
                        if (role == archer) archers++;
                        if (role == warrior) warriors++;
                        seats.Add(em.GetComponentData<PartyMember>(actor).Slot);
                        ids.Add(em.GetComponentData<PlayerIdentity>(actor).Value);
                    }
                    Check(bots.Length == 15 && seats.Count == 15 && ids.Count == 15 && archers == 8 && warriors == 7,
                        "Solo roster must contain fifteen distinct rivals, eight archers and seven warriors");
                }
                if (game.LocalSkills != 0)
                {
                    var pawn = Read<ConnectionState>(em).Character;
                    var selected = em.GetBuffer<Components.SkillSlot>(pawn,true);
                    ref var data = ref em.GetComponentData<CombatKitRef>(pawn).Value.Value;
                    Check(selected.Length == 4 && selected[0].Skill == data.Abilities[5].Id &&
                        selected[1].Skill == data.Abilities[game.LocalKit == SliceLoadout.Archer ? 2 : 0].Id &&
                        selected[2].Skill == data.PassiveIds[2] && selected[3].Skill == data.PassiveIds[3],
                        "Selected class and universal skills did not survive the floor transition");
                    var block = em.GetComponentData<StatBlock>(pawn);
                    Check(block.MaxHealth > data.Stats.MaxHealth && block.MaxMana > data.Stats.MaxMana,
                        "Selected passive pair has no effect");
                    if (floor == 1)
                    {
                        using var controls = clients[0].EntityManager.CreateEntityQuery(typeof(SliceControl));
                        var input = controls.GetSingleton<SliceControl>();
                        input.Next.FirstSkill.Set();
                        controls.SetSingleton(input);
                        stage = 6;
                        phaseTime = now;
                        return;
                    }
                }
                if (RivalsOnly) PrepareRunner(em);
                phaseTime = now;
                if (RivalsOnly && floor == 1) { stage = 4; return; }
                if (RivalsOnly) StartRivalHold(em);
                AdvanceToWave(em);
                stage = 1;
            }
            else if (stage == 6)
            {
                var pawn = Read<ConnectionState>(em).Character;
                var timers = em.GetBuffer<Cooldown>(pawn,true);
                if (!timers[5].Ready.IsValid) return;
                var presentation = clients[0].EntityManager;
                using var owner = presentation.CreateEntityQuery(typeof(GhostOwnerIsLocal),typeof(RaidSnapshot));
                using var owned = owner.ToEntityArray(Allocator.Temp);
                if (owned.Length == 0) return;
                Check(owned.Length == 1, "HUD must bind to exactly one local owner");
                var local = owned[0];
                var slots = presentation.GetBuffer<Components.SkillSlot>(local,true);
                var cooldowns = presentation.GetBuffer<Cooldown>(local,true);
                if (slots.Length != 4 || cooldowns.Length <= 5 || !cooldowns[5].Ready.IsValid) return;
                Check(!timers[0].Ready.IsValid && !timers[2].Ready.IsValid,"Default Q fired instead of the selected skill");
                ref var kit = ref presentation.GetComponentData<CombatKitRef>(local).Value.Value;
                bool archer = game.LocalKit == SliceLoadout.Archer;
                Check(AbilitySpec.IndexForSlot(ref kit,slots,0,archer) == 5 && !kit.Abilities[5].UsesBow &&
                    AbilitySpec.IndexForSlot(ref kit,slots,1,archer) == (archer ? 2 : 0),"HUD cooldown lookup lost selected skills");
                Debug.Log($"[Escape] {game.LocalKit} custom Q slot confirmed");
                AdvanceToWave(em);
                stage = 1;
                phaseTime = now;
            }
            else if (stage == 4)
            {
                var grid = Read<NavGrid>(em);
                var pos = em.GetComponentData<LocalTransform>(runner).Position;
                var request = em.GetComponentData<PathRequest>(runner);
                avoided |= request.Avoid == barrierCell+1;
                lateral = math.max(lateral,math.abs(pos.z-grid.Center(barrierCell).z));
                if (now-phaseTime > 12)
                    throw new TimeoutException($"Rival at {pos}, barrier={grid.Center(barrierCell)}, goal={request.Goal}, avoid={request.Avoid}");
                if (math.distance(pos,grid.Center(destination)) > .45f) return;
                Check(avoided && lateral > .65f,"No measured detour");
                Debug.Log($"[Rivals] bot={Runner} bypassed cell={barrierCell} lateral={lateral} goal={destination}");
                em.DestroyEntity(obstruction);
                StartRivalHold(em);
                AdvanceToWave(em);
                stage = 1;
                phaseTime = now;
            }
            else if (stage == 1 || stage == 5)
            {
                var portal = Read<DescentPortal>(em);
                if (portal.Groups == 0) return;
                if (stage == 1) Check(portal.Groups == (floor < 3 ? 2 : 1),"Wave timing");
                if (RivalsOnly)
                {
                    stage = 5;
                    if (!RivalDeparted(em)) return;
                }
                else if (run == 0 && floor == 1)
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

        private static int lobbyPort;
        private static double floorLoadedAt;
        private static void Lobby(double now)
        {
            if (NetLobbyBridge.Phase == NetLobbyPhase.Failed)
                throw new InvalidOperationException("Lobby connection failed: "+NetLobbyBridge.Status);
            if (now-phaseTime > 360) throw new TimeoutException("Lobby scene or subscene not loaded, stage "+stage);
            if (stage == 0)
            {
                Check(NetLobbyBridge.IsAvailable && NetLobbyBridge.TryGetRaidScene(out var scene, out _) && scene == SliceLauncher.SceneName,"ECS lobby not registered");
                Check(!OfflineProfileSession.HasRaid,"Unexpected departure");
                using (var socket = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback,0)))
                    lobbyPort = ((System.Net.IPEndPoint)socket.Client.LocalEndPoint).Port;
                RunContext.SetNextRaidSeed(Seed);
                Check(NetLobbyBridge.TryStart(true,"127.0.0.1",lobbyPort,"archer",out var error),error);
                ++stage;
                return;
            }
            game = null;
            foreach (var owner in Object.FindObjectsByType<SliceLauncher>(FindObjectsSortMode.None))
                if (owner.enabled && owner.Running && owner != remote) { game = owner; break; }
            if (!game) return;
            bool host = stage == 1;
            if (!host && !remote)
            {
                // Both simulated processes share one Unity scene manager. The old
                // SubScene unloads from every world on the single-scene transition.
                // Attach the dedicated test world to the new scene's content.
                remote = new GameObject("Lobby proof dedicated server").AddComponent<SliceLauncher>();
                remote.enabled = false;
                remote.Content = game.Content;
                remote.ModuleCatalogs = game.ModuleCatalogs;
                remote.Mode = LaunchMode.Dedicated;
                remote.FloorSeedValue = Seed;
                remote.Port = (ushort)lobbyPort;
                remote.StartSession();
            }
            server = host ? game.Server : remote.Server;
            clients = game.Clients;
            if (server == null || clients.Length != 1) throw new InvalidOperationException("Lobby role mismatch");
            if (lastStep != "lobby"+stage)
            {
                lastStep = "lobby"+stage;
                floorLoadedAt = 0;
                Debug.Log($"[Escape] {lastStep} {game.Mode} {game.LocalKit} remote={game.ListenExternal}");
            }
            // A cold editor bakes the actor prefabs during the first scene load.
            // Start the admission deadline once both worlds have the baked room.
            using (var serverRoom = server.EntityManager.CreateEntityQuery(typeof(SliceRoom)))
            using (var clientRoom = clients[0].EntityManager.CreateEntityQuery(typeof(SliceRoom)))
            {
                if (serverRoom.IsEmptyIgnoreFilter || clientRoom.IsEmptyIgnoreFilter)
                {
                    if (!host && now-phaseTime > 60)
                        throw new TimeoutException($"Warm lobby load, server missing={serverRoom.IsEmptyIgnoreFilter}, client missing={clientRoom.IsEmptyIgnoreFilter}");
                    return;
                }
            }
            if (floorLoadedAt == 0) floorLoadedAt = now;
            if (now-floorLoadedAt > 30) throw new TimeoutException("Lobby admission: "+NetLobbyBridge.Status);
            if (!Ready(server.EntityManager,1)) return;
            Check(NetLobbyBridge.Phase == NetLobbyPhase.Connected,"No successful lobby connection");
            Check(game.Mode == (host ? LaunchMode.Host : LaunchMode.Client) && game.Port == lobbyPort &&
                game.LocalKit == (host ? SliceLoadout.Archer : SliceLoadout.Warrior) &&
                game.ReturnToLobby && game.Profile == null && !game.ListenExternal && game.Clients.Length == 1 &&
                (game.Server != null) == host,"Wrong transport, kit or profile");
            Check(!OfflineProfileSession.HasRaid && !SliceLauncher.TakeLobbyConnection(game),"Reused connection or local profile");
            game.CloseSession();
            Check(NetLobbyBridge.Phase == NetLobbyPhase.Left && !clients[0].IsCreated,"Lobby not released");
            if (host)
            {
                Check(!server.IsCreated && game.FloorSeedValue == Seed,"Host world retained or wrong seed");
                using (var socket = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback,0)))
                    lobbyPort = ((System.Net.IPEndPoint)socket.Client.LocalEndPoint).Port;
                Check(NetLobbyBridge.TryStart(false,"127.0.0.1",lobbyPort,"warrior",out var error),error);
                ++stage;
                phaseTime = now;
                return;
            }
            remote.CloseSession();
            Check(!server.IsCreated,"Dedicated world retained");
            Finish(true);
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
                if (LobbyOnly) { Lobby(now); return; }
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
#endif
