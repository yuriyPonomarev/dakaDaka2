#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Emberdelve.App;
using Emberdelve.Components;
using Emberdelve.Data;
using Emberdelve.Rules;
using Emberdelve.Simulation.Items;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Networking.Transport.Utilities;
using Unity.Physics;
using Unity.Transforms;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Box = Unity.Physics.BoxCollider;
using Collider = Unity.Physics.Collider;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    [InitializeOnLoad]
    public static class EmberdelveNetEcsItemsGate
    {
        private const string Pending = "Emberdelve.NetEcsItems";
        private const uint ChestNumber = 42;
        private static readonly float3 At = new(1.35f, 1.1f, 0);
        private static readonly Entity[] Actors = new Entity[2];
        private static readonly int[] Players = new int[2];
        private static SliceLauncher game;
        private static Entity chest;
        private static BlobAssetReference<Collider> shape;
        private static int phase, checks, frame, winner, units;
        private static double deadline;
        private static ulong weapon, coins, split, utility, potion;
        private static InventoryRequest retry;

        static EmberdelveNetEcsItemsGate()
        {
            if (Application.isBatchMode && SessionState.GetBool(Pending, false)) EditorApplication.update += Poll;
        }

        public static void Run()
        {
            EcsProbeGates.RequireBatch();
            EditorSceneManager.OpenScene(EmberdelveEcsSliceBuilder.MainScene);
            var launcher = Object.FindFirstObjectByType<SliceLauncher>();
            launcher.SpawnChest = false;
            launcher.LocalKit = SliceLoadout.Warrior;
            launcher.PartnerKit = SliceLoadout.Archer;
            SessionState.SetBool(Pending,true);
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
            EditorApplication.EnterPlaymode();
        }

        private static void Check(bool success, string reason)
        {
            ++checks;
            if (!success) throw new InvalidOperationException(reason);
        }

        private static void Finish(bool pass)
        {
            SessionState.EraseBool(Pending);
            EditorApplication.update -= Poll;
            if (shape.IsCreated && game && game.Server != null && game.Server.IsCreated)
            {
                var em = game.Server.EntityManager;
                em.CompleteAllTrackedJobs();
                if (em.Exists(chest)) em.DestroyEntity(chest);
                shape.Dispose();
            }
            EcsProbeGates.Report("NetEcsItems", pass, checks);
        }

        private static Entity Single<T>(EntityManager em) where T : unmanaged, IComponentData
        {
            using var q = em.CreateEntityQuery(typeof(T));
            return q.CalculateEntityCount() == 1 ? q.GetSingletonEntity() : Entity.Null;
        }

        private static LootGrant Grant(string name, int count) =>
            StartingInventoryImporter.Grant(AssetDatabase.LoadAssetAtPath<ItemData>(
                "Assets/Emberdelve/Data/Item_" + name + ".asset"), count);

        private static Entity Grid(EntityManager em, ContainerKind kind, int w, int h)
        {
            var entity = em.CreateEntity(typeof(ContainerInfo), typeof(InventoryVersion));
            em.SetComponentData(entity, new ContainerInfo { Kind = kind, Number = ChestNumber, Width = w, Height = h });
            em.AddBuffer<InventoryItem>(entity);
            em.AddBuffer<ItemAffix>(entity);
            em.AddBuffer<LootGrant>(entity);
            if (kind == ContainerKind.Chest || kind == ContainerKind.Corpse)
                em.AddBuffer<SearchDiscovery>(entity);
            return entity;
        }

        private static void Isolated()
        {
            Check(!InventoryGridRules.Fits(10,5,int.MaxValue,0,2,1) && !InventoryGridRules.Fits(10,5,0,-1,1,1),
                "Coordinate overflow");
            Check(InventoryGridRules.Fits(10,5,9,2,1,3) && !InventoryGridRules.Overlap(0,0,1,2,1,0,1,2),
                "Grid edge");
            Check(InventoryGridRules.MergeAmount(5,7,8) == 1 && InventoryGridRules.MergeAmount(5,8,8) == 0,
                "Bounded merge");
            using var world = new World("Inventory commands", WorldFlags.GameServer);
            var em = world.EntityManager;
            var singleton = em.CreateEntity(typeof(ItemUid),typeof(NetworkTime));
            em.SetComponentData(singleton,new NetworkTime { ServerTick = new NetworkTick(1u) });
            em.AddBuffer<BagDeparture>(singleton).Add(default); // Empty departure must still drain at the end of the command phase.
            em.AddBuffer<InventoryIntent>(singleton);
            var identity = world.GetOrCreateSystem<ItemIdentitySystem>();
            var apply = world.GetOrCreateSystem<InventoryCommandSystem>();
            foreach (var kind in new[] { ContainerKind.Bag, ContainerKind.Chest, ContainerKind.Corpse, ContainerKind.Ground })
            {
                var grid = Grid(em,kind,1,1);
                var grants = em.GetBuffer<LootGrant>(grid);
                grants.Add(Grant("EmberCoin",3));
                grants.Add(Grant("LinenBandage",1));
                identity.Update(world.Unmanaged);
                apply.Update(world.Unmanaged);
                var items = em.GetBuffer<InventoryItem>(grid);
                Check(items.Length == 1 && items[0].Uid != 0 && items[0].Count == 3 &&
                    em.GetBuffer<LootGrant>(grid).Length == 1, "Full container discarded grant " + kind);
                em.DestroyEntity(grid);
            }
            Check(em.GetBuffer<BagDeparture>(singleton).IsEmpty, "Command phase did not complete");
            var exhausted = Grid(em,ContainerKind.Bag,2,2);
            em.SetComponentData(singleton,new ItemUid { Last = ulong.MaxValue });
            em.GetBuffer<LootGrant>(exhausted).Add(Grant("EmberCoin",2));
            identity.Update(world.Unmanaged);
            apply.Update(world.Unmanaged);
            Check(em.GetBuffer<InventoryItem>(exhausted).IsEmpty && em.GetBuffer<LootGrant>(exhausted).Length == 1,
                "Allocator wrapped around");
        }

        private static void Setup(EntityManager server)
        {
            Isolated();
            EcsLootParity.Check(server);
            chest = Grid(server,ContainerKind.Chest,5,4);
            shape = Box.Create(new BoxGeometry { Size = new float3(.8f,.8f,.8f), Orientation = quaternion.identity },
                CollisionMatrix.For(CollisionLayers.Interact));
            server.AddSharedComponent(chest, new PhysicsWorldIndex());
            server.AddComponentData(chest, new PhysicsCollider { Value = shape });
            server.AddComponentData(chest, LocalTransform.FromPosition(At));
            server.AddComponentData(chest, new LocalToWorld { Value = float4x4.Translate(At) });
            server.AddComponentData(chest, new Interactable { Reach = 3,
                HoldTicks = Mathf.CeilToInt(Emberdelve.Interaction.ChestInteractable.EmberHoldSeconds * SliceRoom.Hz) });
            server.AddComponentData(chest, new ChestState());
            var boots = Grant("FootpadBoots",1);
            boots.Affix = new ItemAffix { Property = 91, Stat = 6, Value = 2.75f };
            var grants = server.GetBuffer<LootGrant>(chest);
            grants.Add(boots);
            grants.Add(Grant("EmberCoin",8));
            for (int i = 0; i < 2; ++i)
            {
                var em = game.Clients[i].EntityManager;
                using var driverQuery = em.CreateEntityQuery(typeof(NetworkStreamDriver));
                em.CompleteAllTrackedJobs();
                var driver = driverQuery.GetSingleton<NetworkStreamDriver>();
                var parameters = new SimulatorUtility.Parameters { Mode = ApplyMode.AllPackets, PacketDelayMs = 75,
                    PacketDropPercentage = 1 };
                NetworkSimulatorSettings.RefreshSimulationPipelineParametersLive(in parameters,ref driver.DriverStore);
                Players[i] = em.GetComponentData<PlayerIdentity>(Actors[i]).Value;
                var bag = em.GetBuffer<InventoryItem>(Actors[i]);
                Check(bag.Length == (i == 0 ? 3 : 4) && bag[0].Count == (i == 0 ? 1 : 8), "Starter inventory " + i);
            }
            Privacy();
            Debug.Log("[Items] owner-only starter bags, RTT=150ms loss=1%");
        }

        private static void Privacy()
        {
            foreach (var client in game.Clients)
            {
                var em = client.EntityManager;
                using var q = em.CreateEntityQuery(typeof(PartyMember));
                using var actors = q.ToEntityArray(Allocator.Temp);
                Check(actors.Length == 2, "Both player ghosts must exist");
                foreach (var other in actors)
                {
                    if (em.IsComponentEnabled<GhostOwnerIsLocal>(other)) continue;
                    Check(em.GetBuffer<InventoryItem>(other).IsEmpty && em.GetBuffer<ItemAffix>(other).IsEmpty &&
                        em.GetBuffer<SearchProgress>(other).IsEmpty && em.GetBuffer<RevealedAffix>(other).IsEmpty && em.GetComponentData<InventoryVersion>(other).Value == 0 &&
                        em.GetComponentData<ContainerAccess>(other).Number == 0 && !em.HasBuffer<LootGrant>(other),
                        "Private inventory visible to another player");
                }
            }
        }

        private static int Audit(EntityManager server)
        {
            var ids = new HashSet<ulong>();
            int count = 0, properties = 0;
            using var q = server.CreateEntityQuery(typeof(ContainerInfo),typeof(InventoryItem));
            using var containers = q.ToEntityArray(Allocator.Temp);
            foreach (var entity in containers)
            {
                var items = server.GetBuffer<InventoryItem>(entity);
                foreach (var item in items)
                {
                    if (item.Uid == 0 || !ids.Add(item.Uid) || item.Count <= 0 || item.Count > item.Limit)
                        throw new InvalidOperationException("Duplicate or corrupt stack " + item.Uid);
                    count += item.Count;
                }
                foreach (var property in server.GetBuffer<ItemAffix>(entity))
                {
                    bool here = false;
                    foreach (var item in items) if (item.Uid == property.Uid) here = true;
                    if (!here || property.Uid != weapon || property.Value != 2.75f || property.Property != 91)
                        throw new InvalidOperationException("Detached or changed affix");
                    ++properties;
                }
            }
            if (properties != 1 || !ids.Contains(weapon) || !ids.Contains(coins)) throw new InvalidOperationException("Lost loot");
            return count;
        }

        private static void Hold(int i, bool down)
        {
            var em = game.Clients[i].EntityManager;
            var actor = Actors[i];
            var slot = em.GetComponentData<PartyMember>(actor).Slot;
            float3 delta = At - em.GetComponentData<LocalTransform>(actor).Position;
            float2 aim = new(math.degrees(math.atan2(delta.x,delta.z)) - (slot == 1 ? 180 : 0), 12f);
            var control = Single<SliceControl>(em);
            var input = em.GetComponentData<SliceControl>(control);
            input.Next = new PlayerCommand { Aim = aim, Interact = down };
            em.SetComponentData(control,input);
        }

        private static InventoryRequest Request(int i, uint sequence, InventoryAction action, ulong source, int x, int y)
        {
            var em = game.Clients[i].EntityManager;
            var access = em.GetComponentData<ContainerAccess>(Actors[i]);
            bool external = action == InventoryAction.Take || action == InventoryAction.Store;
            return new InventoryRequest { Action = action, Sequence = sequence, Source = source, X = x, Y = y,
                BagVersion = em.GetComponentData<InventoryVersion>(Actors[i]).Value,
                Container = external ? ChestNumber : 0, OtherVersion = external ? access.Version : 0 };
        }

        private static void Send(int i, InventoryRequest request)
        {
            var em = game.Clients[i].EntityManager;
            var rpc = em.CreateEntity();
            em.AddComponentData(rpc, request);
            em.AddComponentData(rpc, new SendRpcCommandRequest());
        }

        private static bool Answer(int i, uint sequence, out InventoryCode code)
        {
            var em = game.Clients[i].EntityManager;
            var replies = em.GetBuffer<InventoryReply>(Single<SliceRoom>(em));
            code = default;
            for (int j = 0; j < replies.Length; ++j)
            {
                var result = replies[j].Result;
                if (result.Sequence != sequence) continue;
                code = result.Code;
                return true;
            }
            return false;
        }

        private static bool Arrived(uint sequence, InventoryCode expected)
        {
            if (!Answer(winner,sequence,out var code)) return false;
            if (code != expected) throw new InvalidOperationException($"request {sequence} got {code}, expected {expected}");
            return true;
        }

        private static bool Has(int i, ulong id, int count)
        {
            foreach (var stack in game.Clients[i].EntityManager.GetBuffer<InventoryItem>(Actors[i]))
                if (stack.Uid == id && stack.Count == count) return true;
            return false;
        }

        private static bool Step(EntityManager em)
        {
            if (phase == 0)
            {
                if (Single<SliceRoom>(em) == Entity.Null) return false;
                for (int i = 0; i < 2; ++i)
                {
                    var client = game.Clients[i].EntityManager;
                    using var owners = client.CreateEntityQuery(typeof(PartyMember),typeof(GhostOwnerIsLocal));
                    using var all = client.CreateEntityQuery(typeof(PartyMember));
                    if (owners.CalculateEntityCount() != 1 || all.CalculateEntityCount() != 2) return false;
                    using var local = owners.ToEntityArray(Allocator.Temp);
                    Actors[i] = local[0];
                    if (client.GetBuffer<InventoryItem>(Actors[i]).IsEmpty) return false;
                }
                Setup(em);
                return true;
            }
            if (phase == 1)
            {
                var content = em.GetBuffer<InventoryItem>(chest);
                if (content.Length != 2) return false;
                weapon = content[0].Uid;
                coins = content[1].Uid;
                units = Audit(em);
                Check(units == 23, "Expected 14 starter units and 9 loot units");
                Send(0,Request(0,1,InventoryAction.Take,weapon,7,1));
                return true;
            }
            if (phase == 2)
            {
                if (!Arrived(1,InventoryCode.Unauthorized)) return false;
                Check(!em.GetComponentData<ChestState>(chest).Open, "Remote take opened chest");
                Hold(0,true);
                Hold(1,true);
                return true;
            }
            if (phase == 3)
            {
                if (!em.GetComponentData<ChestState>(chest).Open) return false;
                for (int i = 0; i < 2; ++i)
                {
                    var seen = game.Clients[i].EntityManager.GetBuffer<SearchProgress>(Actors[i]);
                    if (seen.Length < 2) return false;
                    var shown = game.Clients[i].EntityManager.GetBuffer<RevealedAffix>(Actors[i]);
                    Check(shown.Length == 1 && shown[0].Value.Uid == weapon && shown[0].Value.Value == 2.75f, "Revealed loot roll");
                    Check(seen[0].Uid == weapon && seen[1].Uid == coins, "Search order");
                }
                var history = em.GetBuffer<SearchDiscovery>(chest);
                Check(history.Length == 4, "Both viewers discover the two stacks once");
                Hold(0,false);
                Hold(1,false);
                Privacy();
                Send(0, Request(0,2,InventoryAction.Take,weapon,7,1));
                Send(1, Request(1,2,InventoryAction.Take,weapon,7,1));
                return true;
            }
            if (phase == 4)
            {
                if (!Answer(0,2,out var first) || !Answer(1,2,out var second)) return false;
                winner = first == InventoryCode.Applied ? 0 : 1;
                Check((winner == 0 ? first : second) == InventoryCode.Applied &&
                      (winner == 0 ? second : first) == InventoryCode.Stale, $"Contest: {first}/{second}");
                if (!Has(winner,weapon,1)) return false;
                var client = game.Clients[winner].EntityManager;
                if (client.GetBuffer<ItemAffix>(Actors[winner]).Length != 1 ||
                    client.GetComponentData<ContainerAccess>(Actors[winner]).Version != 3) return false;
                Check(!Has(1-winner,weapon,1), "Both clients received weapon");
                Privacy();
                Debug.Log($"[Items] shared chest winner={winner} results={first}/{second} uid={weapon}");
                retry = Request(winner,3,InventoryAction.Take,coins,8,4);
                Send(winner,retry);
                return true;
            }

            if (phase >= 15) return Departure(em);
            var owner = game.Clients[winner].EntityManager;
            var actor = Actors[winner];
            if (phase == 5)
            {
                if (!Arrived(3,InventoryCode.Applied) || !Has(winner,coins,8)) return false;
                Send(winner,retry);
                return true;
            }
            if (phase == 6)
            {
                bool duplicate = false;
                foreach (var reply in owner.GetBuffer<InventoryReply>(Single<SliceRoom>(owner)))
                    if (reply.Result.Sequence == 3 && reply.Result.Code == InventoryCode.Duplicate) duplicate = true;
                if (!duplicate) return false;
                Check(em.GetBuffer<InventoryItem>(chest).IsEmpty && Has(winner,coins,8),"Retry changed contents");
                Send(winner,Request(winner,4,InventoryAction.Move,coins,7,2));
                return true;
            }
            if (phase == 7)
            {
                if (!Arrived(4,InventoryCode.Occupied)) return false;
                var command = Request(winner,5,InventoryAction.Split,coins,9,4);
                command.Amount = 3;
                Send(winner,command);
                return true;
            }
            if (phase == 8)
            {
                if (!Arrived(5,InventoryCode.Applied) || !Has(winner,coins,5)) return false;
                foreach (var row in owner.GetBuffer<InventoryItem>(actor))
                    if (row.X == 9 && row.Y == 4 && row.Count == 3) split = row.Uid;
                Check(split != 0 && split != coins,"Split must create a unique ID");
                var swap = Request(winner,6,InventoryAction.Swap,coins,9,4);
                swap.Target = split;
                Send(winner,swap);
                return true;
            }
            if (phase == 9)
            {
                if (!Arrived(6,InventoryCode.Applied)) return false;
                bool swapped = false;
                foreach (var row in owner.GetBuffer<InventoryItem>(actor))
                    if (row.Uid == coins && row.X == 9) swapped = true;
                if (!swapped) return false;
                var merge = Request(winner,7,InventoryAction.Merge,split,9,4);
                merge.Target = coins;
                Send(winner,merge);
                return true;
            }
            if (phase == 10)
            {
                if (!Arrived(7,InventoryCode.Applied) || !Has(winner,coins,8)) return false;
                Check(!Has(winner,split,3), "Merged source still present");
                Privacy();
                Send(winner,Request(winner,8,InventoryAction.Equip,weapon,8,0));
                return true;
            }
            if (phase == 11)
            {
                if (!Arrived(8,InventoryCode.Applied) || owner.GetBuffer<EquipmentSlotRef>(actor).IsEmpty) return false;
                var gear = owner.GetBuffer<EquipmentSlotRef>(actor)[0];
                Check(gear.Slot == 8 && gear.Uid == weapon,"Equipment lost identity");
                uint bandage = Grant("LinenBandage",1).Stack.Item;
                foreach (var stack in owner.GetBuffer<InventoryItem>(actor)) if (stack.Item == bandage) utility = stack.Uid;
                Check(utility != 0,"No starting bandage");
                Send(winner,Request(winner,9,InventoryAction.Belt,utility,0,0));
                return true;
            }
            if (phase == 12)
            {
                if (!Arrived(9,InventoryCode.Applied) || owner.GetBuffer<BeltSlot>(actor).IsEmpty) return false;
                Check(owner.GetBuffer<BeltSlot>(actor)[0].Uid == utility,"Belt is not physical");
                Send(winner,Request(winner,10,InventoryAction.Drop,utility,0,0));
                return true;
            }
            if (phase == 13)
            {
                if (!Arrived(10,InventoryCode.Applied) || Has(winner,utility,1)) return false;
                bool dropped = false;
                foreach (var marker in owner.GetBuffer<NearbyLoot>(actor))
                    if (marker.Kind == ContainerKind.Ground) dropped = true;
                if (!dropped) return false;
                using var pending = em.CreateEntityQuery(typeof(PendingDrop));
                Check(pending.IsEmptyIgnoreFilter,"Drop not finalized");
                using var parcels = em.CreateEntityQuery(typeof(ContainerInfo),typeof(InventoryItem));
                using var holders = parcels.ToEntityArray(Allocator.Temp);
                int copies = 0;
                foreach (var holder in holders)
                foreach (var item in em.GetBuffer<InventoryItem>(holder,true))
                {
                    if (item.Uid != utility) continue;
                    copies++;
                    Check(em.GetComponentData<ContainerInfo>(holder).Kind == ContainerKind.Ground &&
                        em.HasComponent<Interactable>(holder),"Dropped item has no reachable parcel");
                }
                Check(copies == 1,"Missing or duplicate drop");
                Debug.Log("[Items] equipment, physical belt and ground transfer OK");
                Send(winner,Request(winner,11,InventoryAction.Store,coins,0,0));
                return true;
            }
            if (phase == 14)
            {
                if (em.GetBuffer<InventoryItem>(chest).Length != 1) return false;
                Check(!Answer(winner,11,out _),"Reply already delivered before disconnect");
                using var connections = em.CreateEntityQuery(typeof(NetworkId));
                using var list = connections.ToEntityArray(Allocator.Temp);
                foreach (var entity in list)
                    if (em.GetComponentData<NetworkId>(entity).Value == Players[winner])
                    {
                        em.AddComponent<NetworkStreamRequestDisconnect>(entity);
                        Debug.Log("[Items] store committed, disconnect requested before receipt");
                        return true;
                    }
                throw new InvalidOperationException("No winning connection");
            }
            throw new InvalidOperationException("Bad inventory phase");
        }

        private static bool Departure(EntityManager em)
        {
            int survivor = 1 - winner;
            var client = game.Clients[survivor].EntityManager;
            var other = Actors[survivor];
            var remaining = Single<PartyMember>(em);
            if (remaining == Entity.Null) return false;
            if (phase == 16)
            {
                if (!Answer(survivor,3,out var result)) return false;
                if (result != InventoryCode.Applied) throw new InvalidOperationException("Consume " + result);
                if (Has(survivor,potion,1) || em.GetComponentData<Health>(remaining).Value <= 25) return false;
                --units;
                // Die on the way up. The static loot volume goes on the floor immediately.
                var pose = em.GetComponentData<LocalTransform>(remaining);
                pose.Position.y += 1f;
                em.SetComponentData(remaining,pose);
                var jump = em.GetComponentData<Unity.CharacterController.KinematicCharacterBody>(remaining);
                jump.IsGrounded = false;
                jump.RelativeVelocity = math.up() * 4f;
                em.SetComponentData(remaining,jump);
                em.GetBuffer<DamageEvent>(remaining).Add(new DamageEvent { Amount = 9999 });
                return true;
            }
            if (phase == 17)
            {
                var corpse = Single<CorpseOwner>(em);
                if (corpse == Entity.Null || !em.HasComponent<PhysicsCollider>(corpse)) return false;
                var body = em.GetComponentData<Unity.CharacterController.KinematicCharacterBody>(remaining);
                if (!body.IsGrounded) return false;
                var live = em.GetComponentData<CharacterTuning>(remaining).Standing;
                var standing = live.Value.GetCollisionFilter();
                var fallen = em.GetComponentData<PhysicsCollider>(remaining).Value;
                var filter = fallen.Value.GetCollisionFilter();
                Check(CollisionFilter.IsCollisionEnabled(standing,standing) &&
                    !CollisionFilter.IsCollisionEnabled(standing,filter) &&
                    CollisionFilter.IsCollisionEnabled(CollisionMatrix.For(CollisionLayers.World),filter),
                    "A corpse must settle on the floor without blocking a living motor");
                var parcel = em.GetComponentData<PhysicsCollider>(corpse).Value;
                var ray = new RaycastInput { Start = math.up(), End = -math.up(), Filter = new CollisionFilter
                    { BelongsTo = (uint)CollisionLayers.Body, CollidesWith = (uint)(CollisionLayers.World | CollisionLayers.Interact) } };
                Check(parcel.Value.CastRay(ray, out var hit) && !Unity.CharacterController.PhysicsUtilities.IsCollidable(hit.Material),
                    "The corpse container must be searchable and passable");
                float3 feet = em.GetComponentData<LocalTransform>(remaining).Position;
                float3 belowLoot = em.GetComponentData<LocalTransform>(corpse).Position - math.up() * .24f;
                Check(math.distance(feet,belowLoot) < .1f, "Airborne corpse did not settle under its loot");
                Check(em.GetBuffer<InventoryItem>(remaining).IsEmpty && !em.GetBuffer<InventoryItem>(corpse).IsEmpty &&
                    em.GetComponentData<CorpseOwner>(corpse).Player == Players[survivor], "Corpse transfer failed");
                Debug.Log($"[Items] healing, single debit and corpse transfer OK, remaining={Audit(em)} consumed=1");
                return true;
            }
            var bag = Single<RetainedBag>(em);
            if (bag == Entity.Null) return false;
            Check(em.GetComponentData<RetainedBag>(bag).Player == Players[winner] && !em.HasComponent<GhostInstance>(bag),
                "Incorrect custody on leave");
            Check(em.GetBuffer<ItemAffix>(bag).Length == 1 && em.GetBuffer<ItemAffix>(bag)[0].Uid == weapon,
                "Affixed gear missing after disconnect");
            Check(em.GetBuffer<InventoryItem>(chest)[0].Uid == coins && em.GetBuffer<InventoryItem>(chest)[0].Count == 8,
                "Chest lost the deposit");
            Check(Audit(em) == units, "Inventory conservation after disconnect");
            Debug.Log($"[Items] units={units} after={Audit(em)} unique IDs, gear affix, retained bag and deposit OK");
            uint drink = Grant("BloodDraught",1).Stack.Item;
            foreach (var row in client.GetBuffer<InventoryItem>(other)) if (row.Item == drink) potion = row.Uid;
            Check(potion != 0, "Missing potion");
            var hp = em.GetComponentData<Health>(remaining);
            hp.Value = 24;
            em.SetComponentData(remaining,hp);
            Send(survivor,Request(survivor,3,InventoryAction.Use,potion,0,0));
            return true;
        }

        private static void Poll()
        {
            if (!EditorApplication.isPlaying || !Application.isPlaying || frame == Time.frameCount) return;
            frame = Time.frameCount;
            try
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (deadline == 0) deadline = now + 90;
                if (now > deadline) throw new TimeoutException("Inventory phase " + phase);
                if (!game) game = Object.FindFirstObjectByType<SliceLauncher>();
                if (!game || game.Clients == null || game.Clients.Length != 2) return;
                var server = game.Server.EntityManager;
                if (!Step(server)) return;
                if (phase >= 1) Check(Audit(server) == units, "Unit count at phase " + phase);
                if (++phase == 18) { Finish(true); return; }
                deadline = now + 15;
            }
            catch (Exception ex)
            {
                Debug.LogError("[Items] phase " + phase + " " + ex);
                Finish(false);
            }
        }
    }
}
#endif
