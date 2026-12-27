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

        public static void Run()
        {
            EcsProbeGates.RequireBatch();
            EditorSceneManager.OpenScene(EmberdelveEcsSliceBuilder.MainScene);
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
            SessionState.EraseBool(Pending);
            EditorApplication.update -= Poll;
            EcsProbeGates.Report("NetEcsFloor",pass,checks);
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

        private static void Isolated(FloorCatalog catalog)
        {
            using var world = new World("Floor assembly proof", WorldFlags.GameServer);
            var em = world.EntityManager;
            var root = em.CreateEntity(typeof(FloorCatalog),typeof(FloorSeed));
            em.SetComponentData(root,catalog);
            em.SetComponentData(root,new FloorSeed { Floor = 3, Seed = -13, Mode = 2 });
            em.AddBuffer<RoomTemplate>(root);
            for (int i = 0; i < catalog.Value.Value.Floors.Length; ++i)
            {
                ref var floor = ref catalog.Value.Value.Floors[i];
                for (int j = 0; j < floor.Modules.Length; ++j)
                {
                    var template = em.CreateEntity(typeof(Prefab),typeof(RoomPlacement),typeof(RoomLink),
                        typeof(LocalTransform),typeof(LocalToWorld));
                    em.SetComponentData(template,new RoomPlacement { Module = floor.Modules[j].Id, Floor = i+1, Cell = -1 });
                    em.GetBuffer<RoomTemplate>(root).Add(new RoomTemplate { Prefab = template });
                }
            }
            var plan = world.GetOrCreateSystem<FloorPlanSystem>();
            var build = world.GetOrCreateSystem<FloorBuildSystem>();
            plan.Update(world.Unmanaged);
            build.Update(world.Unmanaged);
            var original = Read<FloorMap>(em).Plan.Value.Message;
            plan.Update(world.Unmanaged);
            build.Update(world.Unmanaged);
            Inspect(em,original);
            var ack = new FloorReadyRequest { Floor = original.Floor, Seed = original.Seed,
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

        private static void Poll()
        {
            if (!EditorApplication.isPlaying || !Application.isPlaying || frame == Time.frameCount) return;
            frame = Time.frameCount;
            try
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (deadline == 0) deadline = now + 90;
                if (now > deadline) throw new TimeoutException("Floor loading or handshake");
                var game = Object.FindFirstObjectByType<SliceLauncher>();
                if (!game || game.Clients == null || game.Clients.Length != 2) return;
                var em = game.Server.EntityManager;
                using var members = em.CreateEntityQuery(typeof(ConnectionState),typeof(NetworkStreamInGame),typeof(FloorPlanSent));
                using var players = em.CreateEntityQuery(typeof(PartyMember));
                if (members.CalculateEntityCount() != 2 || players.CalculateEntityCount() != 2) return;
                foreach (var world in game.Clients)
                {
                    using var visible = world.EntityManager.CreateEntityQuery(typeof(PartyMember));
                    if (visible.CalculateEntityCount() != 2) return;
                }
                if (++stable < 6) return;
                var message = Read<FloorMap>(em).Plan.Value.Message;
                Check(game.SimulateFloorTransport && message.Floor == 1 && message.Seed == Seed,"Missing simulator or wrong seed");
                Inspect(em,message);
                foreach (var client in game.Clients) Inspect(client.EntityManager,message);
                Debug.Log($"[Floor] clients=2 RTT=150ms loss=1% hash={message.Layout:X8} server+clients=27 local rooms");
                var catalog = Read<FloorCatalog>(em);
                Isolated(catalog);
                Parity(catalog);
                Finish(true);
            }
            catch (Exception ex)
            {
                Debug.LogError("[Floor] " + ex);
                Finish(false);
            }
        }
    }
}
