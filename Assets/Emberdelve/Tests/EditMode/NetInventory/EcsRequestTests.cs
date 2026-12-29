using System;
using System.Linq;
using Emberdelve.Components;
using Emberdelve.Net;
using Emberdelve.Rules;
using Emberdelve.UI;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;
using ConnectionState = Emberdelve.Components.ConnectionState;

namespace Emberdelve.Tests.NetInventory
{
    // Drive the production receive system. No serialization or authority substitute.
    public sealed class EcsRequestTests
    {
        private World world;
        private EntityManager em;
        private Entity queue, client, actor;
        private SystemHandle gate;

        [SetUp]
        public void SetUp()
        {
            world = new World("Inventory admission", WorldFlags.GameServer);
            em = world.EntityManager;
            gate = world.GetOrCreateSystem<IntentGateSystem>();
            queue = em.CreateEntity(typeof(SliceRoom), typeof(NetworkTime), typeof(SliceMetrics), typeof(InventoryIntent));
            actor = em.CreateEntity();
            client = em.CreateEntity(typeof(ConnectionState), typeof(NetworkStreamInGame));
            em.SetComponentData(client, new ConnectionState { Character = actor, Player = 12 });
        }

        [TearDown]
        public void TearDown() => world.Dispose();

        private void Send(Entity from, uint sequence)
        {
            var rpc = em.CreateEntity(typeof(InventoryRequest), typeof(ReceiveRpcCommandRequest));
            em.SetComponentData(rpc, new ReceiveRpcCommandRequest { SourceConnection = from });
            em.SetComponentData(rpc, new InventoryRequest {
                Action = InventoryAction.Take, Sequence = sequence, Container = 91, BagVersion = 7, OtherVersion = 39,
                Source = ulong.MaxValue-5, Target = 1UL << 44, Amount = 3, X = 2, Y = 4
            });
            gate.Update(world.Unmanaged);
            Assert.That(em.Exists(rpc),Is.False);
        }

        [TestCase(0, 3, 2)]  // Rapier held in the middle, directly above the last row.
        [TestCase(0, 2, 1)]  // Middle grip away from the border.
        [TestCase(48, 1, 1)] // Grab the top cell.
        [TestCase(-48, 1, 0)] // Lower grip at the upper edge.
        public void RapierDropUsesTheGrabbedCell(int pressY, int row, int expectedTop)
        {
            var tile = new Rect(-128, -162, 48, 144); // Bag (4,0) with the search panel open.
            var origin = InventoryDrag.Origin(tile, tile.center + Vector2.up * pressY, 1, 3, 2, row, 10, 5);
            Assert.AreEqual(new Vector2Int(2, expectedTop), origin);
            Assert.IsTrue(InventoryGridRules.Fits(10, 5, origin.x, origin.y, 1, 3));
        }

        [Test]
        public void ActorComesFromConnectionAndReplayedSequenceIsRejected()
        {
            Send(client, 11);
            Send(client, 11);
            var events = em.GetBuffer<InventoryIntent>(queue);
            Assert.AreEqual(2, events.Length);
            var intent = events[0];
            Assert.AreEqual(InventoryCode.Applied, intent.Validation);
            Assert.AreEqual(client, intent.Connection);
            Assert.AreEqual(actor, intent.Actor);
            Assert.AreEqual(ulong.MaxValue-5, intent.Request.Source);
            Assert.AreEqual(1UL << 44, intent.Request.Target);
            Assert.AreEqual(7u, intent.Request.BagVersion);
            Assert.AreEqual(39u, intent.Request.OtherVersion);
            Assert.AreEqual(91u, intent.Request.Container);
            Assert.AreEqual(InventoryCode.Duplicate, events[1].Validation);
            Assert.AreEqual(1, em.GetComponentData<SliceMetrics>(queue).Rejected);
        }

        [Test]
        public void UnadmittedAndDisconnectedClientsCannotEnqueueCommands()
        {
            Send(em.CreateEntity(), 1);
            em.RemoveComponent<NetworkStreamInGame>(client);
            Send(client, 2);
            Assert.AreEqual(0, em.GetBuffer<InventoryIntent>(queue).Length);
            Assert.AreEqual(0, em.GetComponentData<ConnectionState>(client).LastIntent);
        }

        [TestCase(RaidPhase.Transit)]
        [TestCase(RaidPhase.Extracted)]
        [TestCase(RaidPhase.Defeated)]
        [TestCase(RaidPhase.Expired)]
        public void InventoryFreezesAcrossDepartureAndSettlement(RaidPhase phase)
        {
            em.AddComponentData(queue, new RaidState { Phase = phase });
            Send(client, 1);
            Assert.AreEqual(InventoryCode.Unavailable, em.GetBuffer<InventoryIntent>(queue)[0].Validation);
        }

        [TestCase(typeof(InventoryRequest))]
        [TestCase(typeof(FloorAdmissionRpc))]
        [TestCase(typeof(PlayerCommand))]
        public void CommandsDoNotSupplyIdentityVitalsOrItemDefinitions(Type command)
        {
            foreach (var field in command.GetFields())
            {
                Assert.That(new[] { "Owner", "Player", "Sender", "Connection", "NetworkId", "Damage", "Health", "Rarity" },
                    Does.Not.Contain(field.Name));
                Assert.AreNotEqual(typeof(Entity),field.FieldType);
                Assert.AreNotEqual(typeof(InventoryItem),field.FieldType);
            }
        }

        [TestCase(typeof(InventoryItem))]
        [TestCase(typeof(ItemAffix))]
        [TestCase(typeof(InventoryVersion))]
        [TestCase(typeof(ContainerAccess))]
        [TestCase(typeof(SearchProgress))]
        [TestCase(typeof(RevealedAffix))]
        [TestCase(typeof(RaidSnapshot))]
        public void PrivateStateIsReplicatedOnlyToOwner(Type type)
        {
            var settings = type.GetCustomAttributes(typeof(GhostComponentAttribute),false).Cast<GhostComponentAttribute>().Single();
            Assert.AreEqual(SendToOwnerType.SendToOwner, settings.OwnerSendType);
        }

        [Test]
        public void RaidClockRoundsUpAndStopsAtExpiry()
        {
            var raid = new RaidSnapshot { Started = new NetworkTick(200), Phase = RaidPhase.Running,
                DurationTicks = 2 * SliceRoom.Hz };
            Assert.AreEqual(2,raid.SecondsLeft(raid.Started));
            Assert.AreEqual(1,raid.SecondsLeft(new NetworkTick(200 + SliceRoom.Hz)));
            Assert.AreEqual(0,raid.SecondsLeft(new NetworkTick(200 + 2 * SliceRoom.Hz)));
            raid.Phase = RaidPhase.Expired;
            Assert.IsTrue(raid.Finished);
            Assert.AreEqual(0,raid.SecondsLeft(raid.Started));
        }

        [TestCase("valid")]
        [TestCase("protocol")]
        [TestCase("floor")]
        [TestCase("seed")]
        [TestCase("layout")]
        [TestCase("unsent")]
        [TestCase("class")]
        [TestCase("preset")]
        [TestCase("skills")]
        [TestCase("lease")]
        public void AdmissionIsBoundToServerPlanAndLoadout(string variant)
        {
            var approval = world.GetOrCreateSystem<ConnectApprovalSystem>();
            var plan = new FloorPlanMessage { Version = SliceRoom.Protocol, Floor = 1, Seed = 812, Layout = 41 };
            using var mapBuilder = new BlobBuilder(Allocator.Temp);
            ref var floor = ref mapBuilder.ConstructRoot<FloorPlan>();
            floor.Message = plan;
            using var map = mapBuilder.CreateBlobAssetReference<FloorPlan>(Allocator.Persistent);
            using var kitBuilder = new BlobBuilder(Allocator.Temp);
            ref var profile = ref kitBuilder.ConstructRoot<CombatProfile>();
            kitBuilder.Allocate(ref profile.Abilities,4);
            kitBuilder.Allocate(ref profile.PassiveIds,2);
            using var kit = kitBuilder.CreateBlobAssetReference<CombatProfile>(Allocator.Persistent);
            var prefab = em.CreateEntity(typeof(ClassRef),typeof(CombatKitRef));
            em.SetComponentData(prefab,new ClassRef { Id = 13 });
            em.SetComponentData(prefab,new CombatKitRef { Value = kit });
            em.AddComponentData(queue,new FloorMap { Plan = map });
            em.AddBuffer<RoomLoadout>(queue).Add(new RoomLoadout { Prefab = prefab });
            var conn = em.CreateEntity(typeof(NetworkId));
            em.SetComponentData(conn,new NetworkId { Value = 32 });
            var ack = new FloorAdmissionRpc { Version = SliceRoom.Protocol, Floor = 1, Seed = 812, ClassId = 13,
                Skills = Emberdelve.Net.Rules.SkillNetLimits.PackKit(0,1,1,0), Fingerprint = FloorPlanCodec.Fingerprint(plan) };
            switch (variant)
            {
                case "protocol": --ack.Version; break;
                case "floor": ++ack.Floor; break;
                case "seed": ++ack.Seed; break;
                case "layout": ++ack.Fingerprint; break;
                case "class": ++ack.ClassId; break;
                case "preset": ack.Preset = -1; break;
                case "skills": ack.Skills = 0x02010101u; break;
                case "lease": em.AddComponent<PreparedRaid>(queue); break;
            }
            if (variant != "unsent")
                em.AddComponentData(conn,new FloorPlanSent { Fingerprint = ack.Fingerprint });
            var ready = em.AddBuffer<FloorReady>(queue);
            ready.Add(new FloorReady { Connection = conn, Request = ack });
            ready.Add(new FloorReady { Connection = conn, Request = ack });
            approval.Update(world.Unmanaged);
            bool valid = variant == "valid";
            Assert.AreEqual(valid,em.HasComponent<NetworkStreamInGame>(conn));
            Assert.AreEqual(valid,em.HasComponent<ConnectionState>(conn));
            Assert.AreEqual(!valid,em.HasComponent<NetworkStreamRequestDisconnect>(conn));
            if (valid) Assert.AreEqual(32,em.GetComponentData<ConnectionState>(conn).Player);
            Assert.AreEqual(0,em.GetBuffer<FloorReady>(queue).Length);
        }

        [Test]
        public void RollbackCannotStartAnExtraContactWindow()
        {
            var state = new WeaponState { Phase = AttackPhase.Windup, Swings = 4 };
            var window = new SwingWindow();
            Assert.IsTrue(window.Observe(state));
            state.Phase = AttackPhase.Active;
            Assert.IsFalse(window.Observe(state));
            state.Phase = AttackPhase.Windup;
            Assert.IsFalse(window.Observe(state));
            ++state.Swings;
            Assert.IsTrue(window.Observe(state));
        }
    }
}