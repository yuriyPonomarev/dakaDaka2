#if UNITY_EDITOR
using System;
using DakaDaka.CryptDemo;
using Emberdelve.App;
using Emberdelve.Components;
using Emberdelve.Level;
using Emberdelve.Rules;
using Emberdelve.Simulation.World;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ConnectionState = Emberdelve.Components.ConnectionState;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    [InitializeOnLoad]
    public static class EmberdelveNetEcsFloorGate
    {
        private const string Pending = "Emberdelve.NetEcsFloor";
        private const int Seed = 2043687868;
        private static int frame, checks, stable;
        private static double deadline;

        static EmberdelveNetEcsFloorGate()
        {
            if (Application.isBatchMode && SessionState.GetBool(Pending,false)) EditorApplication.update += Poll;
        }

        private static bool RivalRoute => SessionState.GetBool(Pending+".Rival",false);
        public static void Run() => Begin(false);
        public static void RunRivalRoute() => Begin(true);

        private static void Begin(bool rival)
        {
            EcsProbeGates.RequireBatch();
            EditorSceneManager.OpenScene(EmberdelveEcsSliceBuilder.FloorScene);
            var launcher = Object.FindFirstObjectByType<SliceLauncher>();
            launcher.Players = 2;
            launcher.SimulateFloorTransport = true;
            launcher.FloorNumber = 1;
            launcher.FloorSeedValue = Seed;
            SessionState.SetBool(Pending+".Rival",rival);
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
            SessionState.EraseBool(Pending);
            EditorApplication.update -= Poll;
            string name = RivalRoute ? "NetEcsFloor.RunRivalRoute" : "NetEcsFloor";
            SessionState.EraseBool(Pending+".Rival");
            EcsProbeGates.Report(name,pass,checks);
        }

        private static T Read<T>(EntityManager em) where T : unmanaged, IComponentData
        {
            using var q = em.CreateEntityQuery(typeof(T));
            return q.GetSingleton<T>();
        }

        private static void Inspect(EntityManager em, FloorPlanMessage expected)
        {
            var map = Read<FloorMap>(em);
            var message = map.Plan.Value.Message;
            Check(message.Equals(expected) && Read<FloorBuilt>(em).Fingerprint == FloorPlanCodec.Fingerprint(expected),
                "Server/client plan mismatch");
            var catalog = Read<FloorCatalog>(em);
            ref var floor = ref catalog.Value.Value.Floors[expected.Floor-1];
            using var q = em.CreateEntityQuery(typeof(RoomPlacement),typeof(RoomLink),typeof(LocalTransform));
            using var rooms = q.ToEntityArray(Allocator.Temp);
            Check(rooms.Length == 9,"Expected nine unique room instances");
            int seen = 0;
            foreach (var room in rooms)
            {
                var place = em.GetComponentData<RoomPlacement>(room);
                int c = place.Cell;
                Check(c >= 0 && c < 9 && (seen & (1 << c)) == 0 && !em.HasComponent<GhostInstance>(room),
                    "Replicated or duplicate room");
                seen |= 1 << c;
                var cell = map.Plan.Value.Cells[c];
                Check(place.Choice.Pack() == cell.Pack() && place.Floor == message.Floor &&
                    place.Module == floor.Modules[cell.Module].Id,"Incorrect template");
                var transform = em.GetComponentData<LocalTransform>(room);
                var center = new float3(floor.Offset + c%3 * floor.Size,0,floor.Offset + c/3 * floor.Size);
                Check(math.distance(transform.Position,center) < .001f &&
                    math.abs(math.dot(transform.Rotation,quaternion.RotateY(cell.Turns * math.PI * .5f))) > .9999f,
                    "Incorrect room transform");
                int sides = 0;
                foreach (var link in em.GetBuffer<RoomLink>(room,true))
                {
                    if ((sides & (1 << link.Side)) != 0 ||
                        em.GetComponentData<RoomPlacement>(link.Other).Cell != FloorLayoutRules.Neighbor(c,link.Side))
                        throw new InvalidOperationException("Broken room link");
                    sides |= 1 << link.Side;
                }
                Check(sides == cell.Open,"Missing room link");
            }
        }

        private static void Isolated(FloorCatalog catalog, EntityManager source, int number)
        {
            using var world = new World("Floor assembly proof", WorldFlags.GameServer);
            var em = world.EntityManager;
            var root = em.CreateEntity(typeof(FloorCatalog),typeof(FloorSeed));
            em.SetComponentData(root,catalog);
            em.SetComponentData(root,new FloorSeed { Floor = number, Seed = -13, Mode = 2 });
            em.AddComponentData(root,Read<FloorShapes>(source));
            using var sourceRooms = source.CreateEntityQuery(typeof(RoomTemplate));
            var templates = source.GetBuffer<RoomTemplate>(sourceRooms.GetSingletonEntity(),true);
            em.AddBuffer<RoomTemplate>(root);
            for (int i = 0; i < catalog.Value.Value.Floors.Length; ++i)
            {
                ref var floor = ref catalog.Value.Value.Floors[i];
                for (int j = 0; j < floor.Modules.Length; ++j)
                {
                    var template = em.CreateEntity(typeof(Prefab),typeof(RoomPlacement),typeof(RoomLink),
                        typeof(LocalTransform),typeof(LocalToWorld));
                    em.SetComponentData(template,new RoomPlacement { Module = floor.Modules[j].Id, Floor = i+1, Cell = -1 });
                    var originalRoom = templates[floor.FirstTemplate+j].Prefab;
                    em.AddComponentData(template,source.GetComponentData<RoomTerrain>(originalRoom));
                    em.AddBuffer<VesselTemplate>(template).CopyFrom(source.GetBuffer<VesselTemplate>(originalRoom,true));
                    em.GetBuffer<RoomTemplate>(root).Add(new RoomTemplate { Prefab = template });
                }
            }
            var plan = world.GetOrCreateSystem<FloorPlanSystem>();
            var build = world.GetOrCreateSystem<FloorBuildSystem>();
            plan.Update(world.Unmanaged);
            build.Update(world.Unmanaged);
            var original = Read<FloorMap>(em).Plan.Value.Message;
            world.GetOrCreateSystem<NavGridBuildSystem>().Update(world.Unmanaged);
            var barrel = InspectVessels(em);
            em.AddComponentData(root,new FloorChanges());
            em.GetBuffer<PropHit>(barrel).Add(new PropHit { Amount = 24 });
            world.GetOrCreateSystem<BreakableSystem>().Update(world.Unmanaged);
            world.GetOrCreateSystem<FloorChangesSystem>().Update(world.Unmanaged);
            world.GetOrCreateSystem<ColliderStateSystem>().Update(world.Unmanaged);
            Check(em.GetComponentData<PropState>(barrel).Changed &&
                !em.GetComponentData<Unity.Physics.PhysicsCollider>(barrel).Value.IsCreated,
                "Lower floor barrel stayed solid");
            var grid = Read<NavGrid>(em);
            var path = em.AddBuffer<PathStep>(root);
            FloorNavigation.Search(grid,grid.Start,grid.Goal,path);
            Check(!path.IsEmpty,"No physical route on floor "+number);
            Debug.Log($"[Floor] floor={number} seed=-13 steps={path.Length}");
            if (number == 2) return;
            plan.Update(world.Unmanaged);
            build.Update(world.Unmanaged);
            Inspect(em,original);
            var ack = new FloorAdmissionRpc { Floor = original.Floor, Seed = original.Seed,
                Version = SliceRoom.Protocol, Fingerprint = FloorPlanCodec.Fingerprint(original) };
            Check(FloorPlanCodec.Matches(original,ack),"Valid acknowledgement rejected");
            ack.Seed++;
            Check(!FloorPlanCodec.Matches(original,ack),"Wrong seed accepted");
            ack.Seed--;
            ack.Fingerprint++;
            Check(!FloorPlanCodec.Matches(original,ack),"Forged confirmation accepted");
            void Reject(FloorPlanMessage bad)
            {
                if (FloorPlanCodec.Decode(ref catalog.Value.Value,bad,out var unexpected))
                {
                    unexpected.Dispose();
                    throw new InvalidOperationException("Invalid plan accepted");
                }
                ++checks;
            }
            var changed = original;
            changed.C4 ^= 1;
            Reject(changed);
            changed = original;
            changed.Floor = 2;
            Reject(changed);
            changed = original;
            changed.Content ^= 1;
            Reject(changed);
            changed = original;
            changed.Fill2 = ulong.MaxValue;
            Reject(changed);
            Debug.Log("[Floor] isolated world, repeated build, malformed plans and wrong acknowledgements OK");
        }

        private static void Parity(FloorCatalog catalog)
        {
            int plans = 0, seams = 0;
            for (int floor = 1; floor <= 3; ++floor)
            {
                if (!RoyaleFloorCatalogs.TryLoad(floor,out var source,out var error)) throw new InvalidOperationException(error);
                bool mini = MiniMapRaidPlan.IsMiniMapCatalog(source.Modules);
                for (int n = 0; n < 100; ++n)
                {
                    int seed = n == 96 ? int.MinValue : n == 97 ? int.MaxValue : n == 98 ? -13 : n == 99 ? Seed : n;
                    int mode = n % 4;
                    if (!DungeonModulePlanner.TryCreate(seed,source.Modules,out var old,out error))
                        throw new InvalidOperationException($"Legacy {floor}/{seed} {error}");
                    if (mode != 0) old = old.WithRoyaleMode((RoyalePartyMode)mode);
                    var settings = new FloorSeed { Floor = floor, Seed = seed, Mode = mode };
                    if (!FloorPlanCodec.Create(ref catalog.Value.Value,settings,out var generated))
                        throw new InvalidOperationException($"No plan {floor}/{seed}");
                    BlobAssetReference<FloorPlan> decoded = default;
                    try
                    {
                        var message = generated.Value.Message;
                        if (message.Layout.ToString("X8") != old.LayoutHash || message.Catalog.ToString("X8") != old.CatalogHash ||
                            !FloorPlanCodec.Decode(ref catalog.Value.Value,message,out decoded))
                            throw new InvalidOperationException($"Plan {floor}/{seed} old={old.LayoutHash} new={message.Layout:X8}");
                        for (int c = 0; c < 9; ++c)
                        {
                            var p = old.Placements[c];
                            var cell = decoded.Value.Cells[c];
                            if (p.ModuleIndex != cell.Module || p.QuarterTurnsClockwise != cell.Turns || (int)p.OpenSockets != cell.Open ||
                                (int)p.Role != cell.Role || p.PlayerSpawnSlot != cell.Spawn || p.X != c%3 || p.Y != c/3)
                                throw new InvalidOperationException($"Cell {floor}/{seed}/{c}");
                        }
                        if (mini)
                        {
                            if (!MiniMapRaidPlan.TryReplan(old,source.Modules,out var detail,out error))
                                throw new InvalidOperationException(error);
                            if (message.Passage != detail.passage || detail.sockets.Count != decoded.Value.Seams.Length)
                                throw new InvalidOperationException($"Passage {floor}/{seed}");
                            for (int s = 0; s < detail.sockets.Count; ++s)
                            {
                                var before = detail.sockets[s];
                                var after = decoded.Value.Seams[s];
                                if (before.cellA != after.A || before.cellB != after.B || (int)before.fill != (int)after.Fill ||
                                    before.position.x != after.X || before.position.z != after.Z ||
                                    before.intoA.x != after.IntoX || before.intoA.z != after.IntoZ)
                                    throw new InvalidOperationException($"Socket {floor}/{seed}/{s}");
                                ++seams;
                            }
                        }
                        ++plans;
                    }
                    finally
                    {
                        if (decoded.IsCreated) decoded.Dispose();
                        generated.Dispose();
                    }
                }
            }
            Check(plans == 300 && seams > 0,"Insufficient catalog coverage");
            Debug.Log($"[Floor] parity plans={plans} rooms={plans*9} sockets={seams} modes=0..3");
        }

        private static Entity runner, walker, foreign;
        private static int doorIndex, barrelIndex, lampIndex, bestBot, bestMob;
        private static double progressBot, progressMob;
        private static bool moved, botDone, delayedJoin;

        private static void CompareWalkability(EntityManager em)
        {
            int samples = 0, links = 0;
            using var q = em.CreateEntityQuery(typeof(RoomTerrain),typeof(RoomPlacement));
            using var rooms = q.ToEntityArray(Allocator.Temp);
            foreach (var actor in rooms)
            {
                var place = em.GetComponentData<RoomPlacement>(actor);
                var prefab = FloorCatalogImporter.Catalog(1).Modules[place.Choice.Module];
                var contents = PrefabUtility.LoadPrefabContents(AssetDatabase.GetAssetPath(prefab));
                var old = ScriptableObject.CreateInstance<Core.NavGridData>();
                try
                {
                    contents.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                    old.width = old.height = (int)MiniMapPlanner.ModuleSize;
                    old.cellSize = 1;
                    old.origin = new Vector3(-16,0,-16);
                    old.mask = new string('.',old.width*old.height);
                    Physics.SyncTransforms();
                    AI.NavGridSurface.Bake(old,contents.transform,LayerMask.GetMask(LegacyLayers.Level));
                    var terrain = em.GetComponentData<RoomTerrain>(actor);
                    ref var data = ref terrain.Surface.Value;
                    for (int i = 0; i < old.mask.Length; ++i)
                    {
                        var cell = data.Cells[i];
                        if ((old.mask[i] == '.') != cell.Walkable || old.surfaceLinks[i] != cell.Links ||
                            math.abs(old.surfaceHeights[i]-cell.Height) > .001f)
                            throw new InvalidOperationException($"Nav mismatch {prefab.name} at {i}");
                        ++samples;
                        links += math.countbits((uint)cell.Links);
                    }
                }
                finally
                {
                    Object.DestroyImmediate(old);
                    PrefabUtility.UnloadPrefabContents(contents);
                }
            }
            Check(samples == 9*32*32 && links > 0,"Navigation coverage");
            Debug.Log($"[Floor] legacy passability, heights and links match cells={samples} directedLinks={links}");
        }

        private static Entity InspectVessels(EntityManager em)
        {
            var plan = Read<FloorMap>(em).Plan;
            int number = plan.Value.Message.Floor;
            var catalog = FloorCatalogImporter.Catalog(number);
            int expected = 0, actual = 0, highest = -1;
            for (int c = 0; c < plan.Value.Cells.Length; ++c)
            {
                var prefab = catalog.Modules[plan.Value.Cells[c].Module];
                expected += prefab.GetComponentsInChildren<Interaction.BreakableBarrel>().Length;
                foreach (var box in prefab.GetComponentsInChildren<BoxCollider>())
                    if (box.name == "Floor_wine_barrel_01") ++expected;
            }
            var target = Entity.Null;
            var seen = new FloorChanges();
            using var q = em.CreateEntityQuery(typeof(FloorProp),typeof(Breakable));
            using var ids = q.ToEntityArray(Allocator.Temp);
            foreach (var id in ids)
            {
                var prop = em.GetComponentData<FloorProp>(id);
                Check(!seen.IsBroken(prop.Index),"Duplicate barrel bit");
                seen.MarkBroken(prop.Index);
                Check(seen.IsBroken(prop.Index) && em.HasBuffer<PropHit>(id),"Unaddressable vessel");
                if (prop.Vessel.Count == 0 && prop.Vessel.Model == 0) continue;
                ++actual;
                if (prop.Index <= highest || em.GetComponentData<PropState>(id).Changed) continue;
                target = id;
                highest = prop.Index;
            }
            Check(actual == expected && target != Entity.Null && em.GetComponentData<Unity.Physics.PhysicsCollider>(target).Value.IsCreated,
                $"Floor {number} has {actual}/{expected} authored breakables");
            return target;
        }

        private static Entity Fixture(EntityManager em, PropKind kind, int index = -1)
        {
            using var q = em.CreateEntityQuery(typeof(FloorProp));
            using var ids = q.ToEntityArray(Allocator.Temp);
            foreach (var id in ids)
            {
                var prop = em.GetComponentData<FloorProp>(id);
                if (prop.Kind == kind && (index < 0 || prop.Index == index)) return id;
            }
            throw new InvalidOperationException("Missing " + kind);
        }

        private static bool Synced(EntityManager em)
        {
            var door = Fixture(em,PropKind.Door,doorIndex);
            var barrel = Fixture(em,PropKind.Barrel,barrelIndex);
            var lamp = Fixture(em,PropKind.Lamp,lampIndex);
            return em.GetComponentData<PropState>(door).Changed && em.GetComponentData<PropState>(lamp).Changed &&
                em.GetComponentData<Unity.Physics.PhysicsCollider>(door).Value == Read<FloorShapes>(em).Jamb &&
                !em.GetComponentData<Unity.Physics.PhysicsCollider>(barrel).Value.IsCreated;
        }

        private static void BeginRoute(SliceLauncher game)
        {
            var world = game.Server;
            var em = world.EntityManager;
            var grid = Read<NavGrid>(em);
            using var bots = em.CreateEntityQuery(typeof(BotBrain));
            using var enemies = em.CreateEntityQuery(typeof(EnemyBrain));
            using var mobs = enemies.ToEntityArray(Allocator.Temp);
            Check(mobs.Length == 10 && bots.CalculateEntityCount() == 1,"Population");
            using var loot = em.CreateEntityQuery(typeof(ChestState));
            Check(loot.CalculateEntityCount() == 9,"Missing chests");
            runner = bots.GetSingletonEntity();
            walker = Entity.Null;
            foreach (var actor in mobs)
                if (em.GetComponentData<EnemyBrain>(actor).Stats.Kind == CryptPostPlan.Kind.Axeman) walker = actor;
            Check(walker != Entity.Null,"Missing mobile melee actor");
            em.SetComponentData(walker,new AttackChoice());
            // Isolate traversal from combat and looting. Leave control, validation, collision, doors and KCC live.
            world.Unmanaged.ResolveSystemStateRef(world.GetExistingSystem<BotPlanSystem>()).Enabled = false;
            world.Unmanaged.ResolveSystemStateRef(world.GetExistingSystem<PerceptionSystem>()).Enabled = false;
            world.Unmanaged.ResolveSystemStateRef(world.GetExistingSystem<BrainSystem>()).Enabled = false;
            var start = grid.Center(grid.Start)+math.up()*.02f;
            foreach (var mob in mobs)
            {
                em.SetComponentData(mob,new AggroTarget());
                em.SetComponentData(mob,new PathRequest { Goal = grid.Index(em.GetComponentData<LocalTransform>(mob).Position) });
                em.GetBuffer<PathStep>(mob).Clear();
            }
            using var clients = em.CreateEntityQuery(typeof(ConnectionState),typeof(NetworkStreamInGame));
            using var members = clients.ToComponentDataArray<ConnectionState>(Allocator.Temp);
            var post = em.GetComponentData<LocalTransform>(runner);
            foreach (var member in members)
            {
                em.SetComponentData(member.Character,post);
                post.Position.x += 1;
            }
            em.SetComponentData(runner,LocalTransform.FromPosition(start));
            em.SetComponentData(runner,new BotBrain { Searched = true, Rival = RivalRoute });
            em.SetComponentData(runner,new PathRequest { Goal = grid.Goal });
            var path = em.GetBuffer<PathStep>(runner);
            FloorNavigation.Search(grid,grid.Start,grid.Goal,path);
            Check(path.Length > 30,"Disconnected floor");
            int routeLength = path.Length;
            path.Clear();
            Debug.Log($"[Floor] full route rival={RivalRoute} start={grid.Start} end={grid.Goal} steps={routeLength}");
            var door = Fixture(em,PropKind.Door);
            var lamp = Fixture(em,PropKind.Lamp);
            var barrel = InspectVessels(em);
            doorIndex = em.GetComponentData<FloorProp>(door).Index;
            lampIndex = em.GetComponentData<FloorProp>(lamp).Index;
            barrelIndex = em.GetComponentData<FloorProp>(barrel).Index;
            em.GetBuffer<InteractionDone>(members[0].Character).Add(new InteractionDone { Target = door });
            em.GetBuffer<InteractionDone>(members[0].Character).Add(new InteractionDone { Target = lamp });
            em.GetBuffer<PropHit>(barrel).Add(new PropHit { Amount = 24 });
            foreign = em.Instantiate(Read<SliceRoom>(em).Enemy);
            em.SetComponentData(foreign,new FloorResident { Floor = 2 });
            em.SetComponentData(foreign,new PlayerIdentity { Value = -999 });
            em.SetComponentData(foreign,LocalTransform.FromPosition(new float3(-100,0,-100)));
            bestMob = bestBot = int.MaxValue;
            progressBot = Time.realtimeSinceStartupAsDouble;
            deadline = progressBot+180;
            Time.timeScale = 3;
        }

        private static bool Arrived(EntityManager em, Entity actor, NavGrid grid, ref int best, ref double progress)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            var point = em.GetComponentData<LocalTransform>(actor).Position;
            var path = em.GetBuffer<PathStep>(actor);
            if (path.Length == 0 && math.distancesq(point,grid.Center(grid.Goal)) < .36f) return true;
            if (path.Length > 0 && path.Length < best) { best = path.Length; progress = now; }
            if (now-progress > 8)
            {
                int next = path.IsEmpty ? -1 : path[path.Length-1].Cell;
                string detail = next < 0 ? "no route" : grid.Center(next).ToString();
                throw new InvalidOperationException($"Stuck {em.GetComponentData<PlayerIdentity>(actor).Value} at {point} cell={grid.Index(point)} next={next} {detail}, remaining={path.Length}");
            }
            return false;
        }

        private static bool Traverse(SliceLauncher game)
        {
            var em = game.Server.EntityManager;
            var grid = Read<NavGrid>(em);
            foreach (var client in game.Clients)
            {
                using var q = client.EntityManager.CreateEntityQuery(typeof(FloorResident));
                using var visible = q.ToComponentDataArray<FloorResident>(Allocator.Temp);
                foreach (var resident in visible)
                    if (resident.Floor == 2) throw new InvalidOperationException("Foreign floor leaked");
            }
            if (!botDone && Arrived(em,runner,grid,ref bestBot,ref progressBot))
            {
                botDone = true;
                em.SetComponentData(runner,LocalTransform.FromPosition(grid.Center(grid.Start)));
                em.SetComponentData(runner,new PathRequest { Goal = grid.Start });
            }
            if (!moved && math.distance(em.GetComponentData<LocalTransform>(runner).Position,grid.Center(grid.Start)) > 2)
            {
                em.SetComponentData(walker,LocalTransform.FromPosition(grid.Center(grid.Start)+math.up()*.02f));
                var mind = em.GetComponentData<EnemyBrain>(walker);
                mind.Stats.Patrol = mind.Stats.Chase;
                em.SetComponentData(walker,mind);
                em.SetComponentData(walker,new PathRequest { Goal = grid.Goal });
                moved = true;
                progressMob = Time.realtimeSinceStartupAsDouble;
                return false;
            }
            if (!moved) return false;
            bool mob = Arrived(em,walker,grid,ref bestMob,ref progressMob);
            if (!botDone || !mob) return false;
            Check(Synced(em),"Server fixture state");
            Check(em.GetComponentData<GhostInstance>(foreign).ghostId > 0,"No off-floor test ghost");
            foreach (var client in game.Clients)
            {
                var manager = client.EntityManager;
                Check(Synced(manager),"Client fixture mismatch");
                using var visible = manager.CreateEntityQuery(typeof(FloorResident));
                Check(visible.CalculateEntityCount() == 13,"Missing same-floor actor");
                using var rooms = manager.CreateEntityQuery(typeof(RoomVisibility));
                Check(rooms.CalculateEntityCount() > 1 && rooms.CalculateEntityCount() < 9,"No room culling");
            }
            Time.timeScale = 1;
            Debug.Log("[Floor] KCC bot + axeman arrived, matching door/barrel/lamp states, 13 local ghosts, floor 2 excluded");
            return true;
        }

        private static void Poll()
        {
            if (!EditorApplication.isPlaying || !Application.isPlaying || frame == Time.frameCount) return;
            frame = Time.frameCount;
            try
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (deadline == 0) deadline = now + 180;
                if (now > deadline) throw new TimeoutException(runner == Entity.Null ? "Floor loading or handshake" : "Traversal");
                var game = Object.FindFirstObjectByType<SliceLauncher>();
                if (!game || game.Clients == null || game.Clients.Length != 2) return;
                var em = game.Server.EntityManager;
                if (runner != Entity.Null)
                {
                    if (Traverse(game)) Finish(true);
                    return;
                }
                if (!delayedJoin)
                {
                    var second = game.Clients[1];
                    ref var ready = ref second.Unmanaged.ResolveSystemStateRef(second.GetExistingSystem<FloorReadySystem>());
                    using var population = em.CreateEntityQuery(typeof(EnemyBrain));
                    delayedJoin = population.CalculateEntityCount() == 10;
                    ready.Enabled = delayedJoin;
                    if (!delayedJoin) return;
                    using var early = em.CreateEntityQuery(typeof(ConnectionState),typeof(NetworkStreamInGame));
                    Check(early.CalculateEntityCount() == 1,"Late arrival was not isolated");
                }
                using var members = em.CreateEntityQuery(typeof(ConnectionState),typeof(NetworkStreamInGame),typeof(FloorPlanSent));
                using var players = em.CreateEntityQuery(typeof(PartyMember));
                if (members.CalculateEntityCount() != 2 || players.CalculateEntityCount() != 3) return;
                foreach (var world in game.Clients)
                {
                    using var visible = world.EntityManager.CreateEntityQuery(typeof(PartyMember));
                    if (visible.CalculateEntityCount() != 3) return;
                }
                if (++stable < 6) return;
                using var joined = members.ToComponentDataArray<ConnectionState>(Allocator.Temp);
                float spacing = math.distance(em.GetComponentData<LocalTransform>(joined[0].Character).Position,
                    em.GetComponentData<LocalTransform>(joined[1].Character).Position);
                Check(spacing >= 1.9f,"Blocked party entrance");
                Debug.Log($"[Floor] second player admitted after ten mobs, spawn spacing={spacing:F2} m");
                var message = Read<FloorMap>(em).Plan.Value.Message;
                Check(game.SimulateFloorTransport && message.Floor == 1 && message.Seed == Seed,"Missing simulator or wrong seed");
                Inspect(em,message);
                foreach (var client in game.Clients) Inspect(client.EntityManager,message);
                Debug.Log($"[Floor] clients=2 RTT=150ms loss=1% hash={message.Layout:X8} server+clients=27 local rooms");
                if (!RivalRoute)
                {
                    var catalog = Read<FloorCatalog>(em);
                    Isolated(catalog,em,2);
                    Isolated(catalog,em,3);
                    Parity(catalog);
                    CompareWalkability(em);
                }
                BeginRoute(game);
            }
            catch (Exception ex)
            {
                Debug.LogError("[Floor] " + ex);
                Finish(false);
            }
        }
    }
}
#endif
