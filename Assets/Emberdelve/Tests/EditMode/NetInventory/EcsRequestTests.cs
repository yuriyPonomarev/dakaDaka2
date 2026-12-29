using System;
using System.Linq;
using Emberdelve.Components;
using Emberdelve.Net;
using Emberdelve.Rules;
using Emberdelve.UI;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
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
        public void ThrottledSequenceStaysSpentAndAnotherConnectionHasItsOwnBudget()
        {
            void At(uint tick) => em.SetComponentData(queue, new NetworkTime { ServerTick = new NetworkTick(tick) });
            var other = em.CreateEntity(typeof(ConnectionState), typeof(NetworkStreamInGame));
            var otherActor = em.CreateEntity();
            em.SetComponentData(other, new ConnectionState { Character = otherActor, Player = 13 });

            At(100);
            Send(client, 1);
            At(105);
            Send(client, 2);
            Send(other, 2);
            At(106);
            Send(client, 2);
            Send(client, 3);

            var events = em.GetBuffer<InventoryIntent>(queue);
            Assert.AreEqual(5, events.Length);
            Assert.AreEqual(InventoryCode.Applied, events[0].Validation);
            Assert.AreEqual(InventoryCode.Throttled, events[1].Validation);
            Assert.AreEqual(InventoryCode.Applied, events[2].Validation);
            Assert.AreEqual(otherActor, events[2].Actor);
            Assert.AreEqual(InventoryCode.Duplicate, events[3].Validation);
            Assert.AreEqual(InventoryCode.Applied, events[4].Validation);
            Assert.AreEqual(2, em.GetComponentData<SliceMetrics>(queue).Rejected);
        }

        private PlayerCommand Sanitize(PlayerCommand input)
        {
            var sanitizer = world.GetOrCreateSystem<CommandSanitizeSystem>();
            em.AddComponentData(actor, input);
            em.AddComponent<Simulate>(actor);
            sanitizer.Update(world.Unmanaged);
            return em.GetComponentData<PlayerCommand>(actor);
        }

        [Test]
        public void NonFiniteMovementAndAimNeverReachSimulation()
        {
            var command = Sanitize(new PlayerCommand {
                Move = new float2(float.NaN, 1), Aim = new float2(20, float.PositiveInfinity)
            });
            Assert.AreEqual(float2.zero, command.Move);
            Assert.AreEqual(float2.zero, command.Aim);
        }

        [Test]
        public void RunningPlayerKeepsActionsWithBoundedMovementAndView()
        {
            em.AddComponentData(queue, new RaidState { Phase = RaidPhase.Running });
            var input = new PlayerCommand { Move = new float2(-20, 2), Aim = new float2(810, -100), Guard = true };
            input.Attack.Set();
            var command = Sanitize(input);
            Assert.That(math.length(command.Move), Is.EqualTo(1f).Within(0.00001f));
            Assert.Less(command.Move.x, 0f);
            Assert.Greater(command.Move.y, 0f);
            Assert.AreEqual(new float2(90, -85), command.Aim);
            Assert.True(command.Guard && command.Attack.IsSet);
        }

        [TestCase(RaidPhase.Transit)]
        [TestCase(RaidPhase.Extracted)]
        [TestCase(RaidPhase.Defeated)]
        [TestCase(RaidPhase.Expired)]
        public void ClosedRaidDiscardsMovementAttacksSkillsAndInteractionButKeepsView(RaidPhase phase)
        {
            em.AddComponentData(queue, new RaidState { Phase = phase });
            var input = new PlayerCommand {
                Move = new float2(1, 0), Aim = new float2(30, 45), Sprint = true, Guard = true,
                AttackHeld = true, Interact = true, BeltWeapon = 18
            };
            input.Attack.Set();
            input.Release.Set();
            input.FirstSkill.Set();
            input.SecondSkill.Set();
            input.ChangeUtility.Set();
            input.Jump.Set();
            var command = Sanitize(input);
            Assert.AreEqual(input.Aim, command.Aim);
            Assert.AreEqual(float2.zero, command.Move);
            Assert.False(command.Sprint || command.Guard || command.Interact || command.AttackHeld);
            Assert.False(command.Attack.IsSet || command.Release.IsSet || command.Jump.IsSet);
            Assert.False(command.FirstSkill.IsSet || command.SecondSkill.IsSet || command.ChangeUtility.IsSet);
            Assert.AreEqual(0UL, command.BeltWeapon);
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
        [TestCase("full")]
        [TestCase("finished")]
        [TestCase("transit")]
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
                case "full":
                    var second = em.CreateEntity(typeof(ConnectionState), typeof(NetworkStreamInGame));
                    em.SetComponentData(second, new ConnectionState { Slot = 1, Player = 13 });
                    break;
                case "finished": em.AddComponentData(queue, new RaidState { Phase = RaidPhase.Extracted }); break;
                case "transit": em.AddComponentData(queue, new FloorTransit { Active = true }); break;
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
            if (valid)
            {
                var approved = em.GetComponentData<ConnectionState>(conn);
                Assert.AreEqual(32, approved.Player);
                Assert.AreEqual(1, approved.Slot, "Admission must take the last free slot");
            }
            Assert.AreEqual(12, em.GetComponentData<ConnectionState>(client).Player);
            Assert.AreEqual(actor, em.GetComponentData<ConnectionState>(client).Character);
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