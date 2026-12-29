using Emberdelve.Components;
using Emberdelve.Simulation.Combat;
using Emberdelve.Simulation.Items;
using Emberdelve.Simulation.Raid;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;
using Unity.Transforms;
using ConnectionState = Emberdelve.Components.ConnectionState;

namespace Emberdelve.Tests
{
    public sealed class AmmunitionInventoryTests
    {
        private const uint Arrow = 1, Bolt = 2, Bow = 3, Crossbow = 4, Torch = 6;
        private World world;
        private EntityManager em;
        private Entity room, player, peer, chest;
        private BlobAssetReference<ItemBook> book;
        private BlobAssetReference<CombatProfile> bow, crossbow, torch;

        private static InventoryItem Stack(uint item, ulong uid, int count, int x, int y, int loaded = 0) =>
            new() { Item = item, Uid = uid, Count = count, Limit = item <= Bolt ? 40 : 1, X = x, Y = y,
                Width = 1, Height = item == Arrow ? 3 : 2, Magazine = loaded };

        private static BlobAssetReference<CombatProfile> Kit(uint weapon)
        {
            using var builder = new BlobBuilder(Allocator.Temp);
            ref var k = ref builder.ConstructRoot<CombatProfile>();
            k.Preset = SliceLoadout.Warrior;
            k.VisualPreset = weapon == Bow ? SliceLoadout.Archer : SliceLoadout.Warrior;
            k.Bow = weapon;
            k.Magazine = weapon == Bow ? 8 : 1;
            k.Reload = 4;
            k.Draw = 2;
            var abilities = builder.Allocate(ref k.Abilities, 3);
            abilities[0] = new AbilitySpec { Id = 7, Kind = 3, Cost = 26, Count = 3, Targets = 1, Cooldown = 900, Speed = 1 };
            abilities[1] = new AbilitySpec { Id = 8, Kind = 4, Cost = 22, Count = 1, Targets = 3, Cooldown = 900, Speed = 1 };
            abilities[2] = new AbilitySpec { Id = 9, Kind = 1, Cost = 10, Cooldown = 900 };
            k.MinCharge = .2f;
            k.Eye = 1.65f;
            k.Speed = 45;
            k.Range = 30;
            k.Lifetime = 100;
            k.Radius = .05f;
            builder.Allocate(ref k.SpeedsByDexterity, 31);
            if (weapon == Torch)
            {
                k.VisualPreset = SliceLoadout.Torch;
                k.Bow = Crossbow;
                k.Sword = Torch;
                k.Eye = 1;
                k.Riposte = -1;
                k.ComboLength = 1;
                var steps = builder.Allocate(ref k.Steps, 1);
                steps[0] = new SwingStep { Windup = 2, ActiveEnd = 3, End = 6, Recoil = 2, Radius = .05f };
                var path = builder.Allocate(ref steps[0].Path, 1);
                path[0] = new EdgeSample { Tick = 2, A = new float3(0,0,.4f), B = new float3(0,0,1.3f) };
            }
            return builder.CreateBlobAssetReference<CombatProfile>(Allocator.Persistent);
        }

        [SetUp]
        public void SetUp()
        {
            world = new World("Physical ammunition", WorldFlags.GameServer);
            em = world.EntityManager;
            using var builder = new BlobBuilder(Allocator.Temp);
            ref var data = ref builder.ConstructRoot<ItemBook>();
            data.Arrow = Arrow;
            data.Bolt = Bolt;
            var specs = builder.Allocate(ref data.Items,5);
            for (int i = 0; i < 4; ++i)
            {
                uint id = (uint)i+1;
                specs[i] = new ItemSpec { Stack = Stack(id,0,1,0,0), Weapon = id >= Bow ? id : 0,
                    Slot = id >= Bow ? 1 : 0, TwoHanded = id >= Bow };
            }
            specs[4] = new ItemSpec { Stack = Stack(Torch,0,1,0,0), Weapon = Torch, Slot = 1, BeltLimit = 1 };
            book = builder.CreateBlobAssetReference<ItemBook>(Allocator.Persistent);
            torch = Kit(Torch);
            bow = Kit(Bow);
            crossbow = Kit(Crossbow);
            room = em.CreateEntity(typeof(SliceRoom), typeof(NetworkTime), typeof(SliceMetrics), typeof(ItemRecipes),
                typeof(ItemUid), typeof(RecoveredRound), typeof(BagDeparture), typeof(InventoryIntent), typeof(RaidState), typeof(RaidSettings),
                typeof(RaidClock), typeof(LaunchRequest));
            em.SetComponentData(room, new ItemRecipes { Book = book });
            em.SetComponentData(room, new ItemUid { Last = 100 });
            Tick(10);

            player = em.CreateEntity(typeof(Simulate), typeof(LocalTransform), typeof(PlayerIdentity), typeof(Health),
                typeof(GhostOwner), typeof(CombatKitRef), typeof(EquipmentRevision), typeof(WeaponState), typeof(ActiveWeapon),
                typeof(GuardShapeRef), typeof(EntryLoadout), typeof(AmmoState), typeof(DrawState), typeof(EquippableKit),
                typeof(InventoryItem), typeof(UseDebit), typeof(InventoryVersion), typeof(ContainerInfo), typeof(ItemAffix), typeof(LootGrant),
                typeof(StatModifier), typeof(StatsDirty), typeof(EquipmentSlotRef), typeof(BeltSlot), typeof(InteractionTarget),
                typeof(ContainerAccess), typeof(SearchProgress), typeof(ActionIntent), typeof(CueEvent), typeof(FireRequest),
                typeof(ProjectileState), typeof(ProjectileHit), typeof(HitCandidate), typeof(CommandDataInterpolationDelay),
                typeof(LookAngles), typeof(StatBlock), typeof(MoveState), typeof(ComboState), typeof(SwingWindow), typeof(GuardState));
            em.SetComponentData(player, LocalTransform.Identity);
            em.SetComponentData(player, new LookAngles { Degrees = new float2(0,85) });
            em.SetComponentData(player, new Health { Value = 50 });
            em.SetComponentData(player, new GhostOwner { NetworkId = 1 });
            em.SetComponentData(player, new ContainerInfo { Kind = ContainerKind.Bag, Width = 10, Height = 5 });
            em.SetComponentData(player, new EntryLoadout { PreparedAmmo = true, Weapon = Bow });
            em.SetComponentData(player, new CombatKitRef { Value = bow });
            em.SetComponentData(player, new WeaponState { Weapon = Bow });
            var options = em.GetBuffer<EquippableKit>(player);
            options.Add(new EquippableKit { Weapon = 5, Visual = SliceLoadout.Fists, Value = bow });
            options.Add(new EquippableKit { Weapon = Bow, Visual = SliceLoadout.Archer, Ranged = true, Value = bow });
            options.Add(new EquippableKit { Weapon = Crossbow, Visual = SliceLoadout.Warrior, Ranged = true, Value = crossbow });
            options.Add(new EquippableKit { Weapon = Torch, Visual = SliceLoadout.Torch, Value = torch });
            var items = em.GetBuffer<InventoryItem>(player);
            items.Add(Stack(Bow,11,1,-1,1));
            items.Add(Stack(Crossbow,12,1,-1,12,1));
            em.GetBuffer<ActionIntent>(player).Add(default);

            peer = em.CreateEntity(typeof(NetworkId), typeof(NetworkStreamConnection), typeof(NetworkStreamInGame), typeof(ConnectionState));
            em.SetComponentData(peer, new NetworkId { Value = 1 });
            em.SetComponentData(peer, new ConnectionState { Character = player });
            chest = em.CreateEntity(typeof(InventoryItem),typeof(ItemAffix),typeof(ContainerInfo),typeof(InventoryVersion));
            em.SetComponentData(chest, new ContainerInfo { Kind = ContainerKind.Chest, Width = 10, Height = 6, Number = 7 });
            em.SetComponentData(player, new ContainerAccess { Target = chest, Number = 7 });
            em.SetComponentData(player, new InteractionTarget { Value = chest });
            Inventory();
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
            if (book.IsCreated) book.Dispose();
            if (bow.IsCreated) bow.Dispose();
            if (crossbow.IsCreated) crossbow.Dispose();
            if (torch.IsCreated) torch.Dispose();
        }

        private void Run<T>() where T : unmanaged, ISystem => world.GetOrCreateSystem<T>().Update(world.Unmanaged);
        private void Tick(uint tick) => em.SetComponentData(room, new NetworkTime
            { ServerTick = new NetworkTick(tick), ServerTickFraction = 1 });
        private void Inventory()
        {
            Run<InventoryCommandSystem>();
            Run<EquipSystem>();
            Run<BeltSystem>();
        }

        private void Request(InventoryAction action, ulong id, int x = 0, int y = 0,
            InventoryCode expected = InventoryCode.Applied)
        {
            bool external = action == InventoryAction.Take || action == InventoryAction.Store;
            em.GetBuffer<InventoryIntent>(room).Add(new InventoryIntent { Actor = player, Connection = peer,
                Request = new InventoryRequest { Action = action, Source = id, X = x, Y = y,
                    BagVersion = em.GetComponentData<InventoryVersion>(player).Value, Container = external ? 7u : 0u,
                    OtherVersion = external ? em.GetComponentData<InventoryVersion>(chest).Value : 0 } });
            Inventory();
            using var replies = em.CreateEntityQuery(typeof(InventoryResult));
            Assert.AreEqual(expected, replies.GetSingleton<InventoryResult>().Code);
            em.DestroyEntity(replies);
        }

        private void Take(uint item, ulong uid, int units, int x)
        {
            em.GetBuffer<InventoryItem>(chest).Add(Stack(item,uid,units,x,0));
            em.GetBuffer<SearchProgress>(player).Add(new SearchProgress { Uid = uid, Item = item });
            Request(InventoryAction.Take,uid,x,0);
        }

        private void Select(int slot)
        {
            em.SetComponentData(player, new WeaponState { Set = slot, Weapon = slot == 0 ? Bow : Crossbow });
            Inventory();
        }

        private void Expect(int loaded, int reserve)
        {
            var ammo = em.GetComponentData<AmmoState>(player);
            Assert.AreEqual((loaded,reserve),(ammo.Loaded,ammo.Reserve));
        }

        private void Intent(ActionIntent intent)
        {
            var commands = em.GetBuffer<ActionIntent>(player);
            commands[0] = intent;
        }

        private void Fire()
        {
            Tick(20);
            Intent(new ActionIntent { Press = true, Held = true });
            Run<RangedActionSystem>();
            Tick(22);
            Intent(new ActionIntent { Release = true });
            Run<RangedActionSystem>();
            Run<ProjectileSpawnSystem>();
            Assert.AreEqual(1,em.GetBuffer<ProjectileState>(player).Length);
        }

        private void PrepareSkill()
        {
            em.AddComponentData(player, new Mana { Value = 90 });
            em.AddComponent<PlayerCommand>(player);
            em.AddComponent<HitReaction>(player);
            em.AddComponent<RiposteWindow>(player);
            em.AddComponent<SkillCast>(player);
            em.AddBuffer<SpendMana>(player);
            var slots = em.AddBuffer<SkillSlot>(player);
            slots.Add(new SkillSlot { Skill = 7 });
            slots.Add(new SkillSlot { Skill = 8 });
            slots.Add(default);
            slots.Add(default);
            var cooldowns = em.AddBuffer<Cooldown>(player);
            cooldowns.Resize(bow.Value.Abilities.Length, NativeArrayOptions.ClearMemory);
            em.SetComponentData(player, new AmmoState { Loaded = 8 });
        }

        private void SkillTick(uint time, int slot = 0, bool press = false, bool held = false,
            bool release = false, bool block = false, bool cancel = false)
        {
            Tick(time);
            var command = new PlayerCommand { AttackHeld = held, Guard = block, CancelDraw = cancel };
            if (slot == 1) command.FirstSkill.Set();
            if (slot == 2) command.SecondSkill.Set();
            if (press) command.Attack.Set();
            if (release) command.Release.Set();
            em.SetComponentData(player, command);
            Run<ActionIntentSystem>();
            Run<ActionGateSystem>();
            Run<SkillCastSystem>();
            Run<SkillEffectSystem>();
            Run<RangedActionSystem>();
            Run<ProjectileSpawnSystem>();
        }

        [TestCase(1, 3, 26)]
        [TestCase(2, 1, 22)]
        public void BowSkillHoldsUntilClickAndChargesOnlyOnce(int slot, int costInArrows, int mana)
        {
            PrepareSkill();
            SkillTick(20, slot);
            SkillTick(32);
            Expect(8, 0);
            Assert.AreEqual(1, em.GetComponentData<DrawState>(player).Charge);
            Assert.IsFalse(em.GetBuffer<Cooldown>(player)[slot - 1].Ready.IsValid);
            Assert.IsTrue(em.GetBuffer<SpendMana>(player).IsEmpty);
            Assert.IsTrue(em.GetBuffer<ProjectileState>(player).IsEmpty);
            SkillTick(33, press: true, held: true);
            SkillTick(34, release: true);
            Expect(8 - costInArrows, 0);
            Assert.AreEqual(costInArrows, em.GetBuffer<ProjectileState>(player).Length);
            Assert.AreEqual(1, em.GetBuffer<SpendMana>(player).Length);
            Assert.AreEqual(mana, em.GetBuffer<SpendMana>(player)[0].Value);
            Assert.IsTrue(em.GetBuffer<Cooldown>(player)[slot - 1].Ready.IsValid);
            Assert.IsFalse(em.GetComponentData<DrawState>(player).Start.IsValid);
        }

        [TestCase(1, 3, 26)]
        [TestCase(2, 1, 22)]
        public void SimultaneousSkillAndClickFiresOnceAtFullDraw(int slot, int arrows, int mana)
        {
            PrepareSkill();
            SkillTick(20, slot, press: true, held: true);
            var draw = em.GetComponentData<DrawState>(player);
            Assert.AreEqual(slot, draw.PreparedSkill);
            Assert.IsTrue(draw.ReleaseQueued);
            SkillTick(21, release: true);
            Expect(8, 0);
            Assert.IsTrue(em.GetBuffer<ProjectileState>(player).IsEmpty);
            Assert.IsTrue(em.GetBuffer<SpendMana>(player).IsEmpty);
            Assert.IsFalse(em.GetBuffer<Cooldown>(player)[slot - 1].Ready.IsValid);
            SkillTick(22);
            Assert.AreEqual(arrows, em.GetBuffer<ProjectileState>(player).Length);
            SkillTick(23);
            Expect(8 - arrows, 0);
            Assert.AreEqual(arrows, em.GetBuffer<ProjectileState>(player).Length);
            Assert.AreEqual(1, em.GetBuffer<SpendMana>(player).Length);
            Assert.AreEqual(mana, em.GetBuffer<SpendMana>(player)[0].Value);
            Assert.IsTrue(em.GetBuffer<Cooldown>(player)[slot - 1].Ready.IsValid);
            Assert.IsFalse(em.GetComponentData<DrawState>(player).Start.IsValid);
        }

        [TestCase(7u)]   // Not enough arrows for a volley.
        [TestCase(9u)]   // The selected skill is a dash.
        [TestCase(99u)]  // Unknown skill ID.
        public void SimultaneousClickStillDrawsOrdinaryArrowWithoutAnEligibleBowSkill(uint skill)
        {
            PrepareSkill();
            em.GetBuffer<SkillSlot>(player).ElementAt(0).Skill = skill;
            em.SetComponentData(player, new AmmoState { Loaded = 2 });
            SkillTick(20, slot: 1, press: true, held: true);
            SkillTick(22, held: true);
            Expect(2, 0);
            Assert.AreEqual(0, em.GetComponentData<DrawState>(player).PreparedSkill);
            SkillTick(23, release: true);
            Expect(1, 0);
            Assert.AreEqual(1, em.GetBuffer<ProjectileState>(player).Length);
            Assert.IsTrue(em.GetBuffer<SpendMana>(player).IsEmpty);
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(false, false)]
        public void EarlyClickWaitsForFullDrawAndCanBeCancelled(bool guard, bool bag)
        {
            PrepareSkill();
            SkillTick(20, slot: 1);
            SkillTick(21, press: true);
            Expect(8, 0);
            SkillTick(22, block: guard, cancel: bag);
            SkillTick(23);
            bool cancelled = guard || bag;
            Expect(cancelled ? 8 : 5, 0);
            Assert.AreEqual(cancelled ? 0 : 1, em.GetBuffer<SpendMana>(player).Length);
            Assert.AreEqual(!cancelled, em.GetBuffer<Cooldown>(player)[0].Ready.IsValid);
            Assert.AreEqual(0, em.GetComponentData<DrawState>(player).PreparedSkill);
        }

        [Test]
        public void WarriorUsesOnlyMatchingStacksAndExtractsTheSpentMagazineOnce()
        {
            Take(Bolt,21,3,0);
            Expect(0,0);
            Take(Arrow,22,5,1);
            Take(Arrow,23,3,2);
            Expect(0,8);
            Intent(new ActionIntent { Reload = true });
            Run<ReloadSystem>();
            Expect(0,8);
            Tick(14);
            uint before = em.GetComponentData<InventoryVersion>(player).Value;
            Run<ReloadSystem>();
            Assert.AreEqual(before, em.GetComponentData<InventoryVersion>(player).Value);
            Assert.AreEqual(2, em.GetBuffer<UseDebit>(player).Length);
            Inventory();
            Assert.AreEqual(before + 1, em.GetComponentData<InventoryVersion>(player).Value);
            Assert.IsTrue(em.GetBuffer<UseDebit>(player).IsEmpty);
            Expect(8,0);
            Assert.AreEqual(3, em.GetBuffer<InventoryItem>(player).Length);
            Fire();
            Select(1);
            Expect(1,3);
            Select(0);
            Expect(7,0);
            em.SetComponentData(room,new RaidState { Phase = RaidPhase.Extracted });
            Run<RaidResultSystem>();
            Run<RaidResultSystem>();
            var stacks = em.GetBuffer<ExtractedStack>(peer);
            Assert.AreEqual(3, stacks.Length);
            Assert.AreEqual((11UL,7),(stacks[0].Value.Uid, stacks[0].Value.Magazine));
            Assert.AreEqual((12UL,1),(stacks[1].Value.Uid, stacks[1].Value.Magazine));
            Assert.AreEqual((Bolt,3),(stacks[2].Value.Item, stacks[2].Value.Count));
        }

        [Test]
        public void StoreAndDropDuringReloadCannotDuplicateRoundsOnDeath()
        {
            Take(Arrow,21,8,0);
            Request(InventoryAction.Store,21,0,0);
            Expect(0,0);
            Request(InventoryAction.Take,21,0,0);
            Take(Arrow,22,4,1);
            Intent(new ActionIntent { Reload = true });
            Run<ReloadSystem>();
            Request(InventoryAction.Drop,21);
            Expect(0,4);
            Tick(14);
            Run<ReloadSystem>();
            Expect(4,0);
            using var dropped = em.CreateEntityQuery(typeof(PendingDrop));
            Assert.AreEqual(8,em.GetBuffer<InventoryItem>(dropped.GetSingletonEntity())[0].Count);
            var corpse = em.CreateEntity(typeof(CorpseOwner),typeof(ItemPlacement),typeof(InventoryVersion),
                typeof(InventoryItem),typeof(ItemAffix),typeof(LootGrant));
            em.SetComponentData(corpse,new CorpseOwner { Actor = player });
            em.SetComponentData(player,default(Health));
            Inventory();
            Assert.IsTrue(em.GetBuffer<InventoryItem>(player).IsEmpty);
            var stacks = em.GetBuffer<InventoryItem>(corpse);
            Assert.AreEqual(2, stacks.Length);
            Assert.AreEqual((11UL,4),(stacks[0].Uid,stacks[0].Magazine));
            Assert.AreEqual((12UL,1),(stacks[1].Uid,stacks[1].Magazine));
        }

        [Test]
        public void FiredBoltLandsOnceOnTheFloorEvenAfterSwitchingToTheBow()
        {
            Select(1);
            Expect(1,0);
            Fire();
            Select(0);
            WithFloor(() =>
            {
                for (uint tick = 22; tick < 32; ++tick)
                {
                    Tick(tick);
                    Run<ProjectileMoveSystem>();
                    Run<ProjectileEndSystem>();
                }
                Assert.IsTrue(em.GetBuffer<ProjectileState>(player).IsEmpty);
                Assert.AreEqual(1, em.GetBuffer<RecoveredRound>(room).Length);
                Run<ItemIdentitySystem>();
                Assert.IsTrue(em.GetBuffer<RecoveredRound>(room).IsEmpty);
                Inventory();
                using var drops = em.CreateEntityQuery(typeof(ItemPlacement), typeof(InventoryItem));
                var parcel = drops.GetSingletonEntity();
                var stack = em.GetBuffer<InventoryItem>(parcel);
                Assert.AreEqual(1,stack.Length);
                Assert.AreEqual((Bolt,1),(stack[0].Item,stack[0].Count));
                Assert.Greater(stack[0].Uid,0UL);
                Assert.That(em.GetComponentData<ItemPlacement>(parcel).Position.y, Is.InRange(.20f,.30f));
                Select(1);
                Expect(0,0);
            });
        }

        [Test]
        public void BeltTorchHitsTheFloorAndReturnsToTheSameLoadedCrossbow()
        {
            Select(1);
            Take(Torch,21,1,0);
            Request(InventoryAction.Belt,21,2);
            em.AddComponentData(player, new PlayerCommand { BeltWeapon = 21, AttackHeld = true });
            em.AddComponent<HitReaction>(player);
            em.AddComponent<RiposteWindow>(player);
            em.AddBuffer<StrikeStop>(player);
            em.AddBuffer<MeleeContact>(player);
            Inventory();
            var active = em.GetComponentData<ActiveWeapon>(player);
            Assert.AreEqual((Torch,Torch,Bow,Crossbow),(active.Weapon,active.Item,active.First,active.Second));
            Assert.AreEqual(torch,em.GetComponentData<CombatKitRef>(player).Value);
            Expect(0,0);
            Run<ActionIntentSystem>();
            Run<ActionGateSystem>();
            Run<WeaponActionSystem>();
            Assert.AreEqual(AttackPhase.Windup,em.GetComponentData<WeaponState>(player).Phase);
            Request(InventoryAction.Drop,21,expected:InventoryCode.Unavailable);
            WithFloor(() =>
            {
                Tick(12);
                Run<WeaponActionSystem>();
                Run<MeleeSweepSystem>();
                Assert.AreEqual(1,em.GetBuffer<StrikeStop>(player).Length);
                Tick(13);
                Run<WeaponActionSystem>();
                Assert.AreEqual(AttackPhase.Recoil,em.GetComponentData<WeaponState>(player).Phase);
            });
            em.SetComponentData(player,default(PlayerCommand));
            Inventory();
            Assert.AreEqual(Torch,em.GetComponentData<WeaponState>(player).Weapon);
            Tick(14);
            Run<ActionIntentSystem>();
            Run<WeaponActionSystem>();
            Inventory();
            Assert.AreEqual(Crossbow,em.GetComponentData<WeaponState>(player).Weapon);
            Expect(1,0);
            var items = em.GetBuffer<InventoryItem>(player);
            Assert.AreEqual(3,items.Length);
            Assert.AreEqual((21UL,12,0,1),(items[2].Uid,items[2].X,items[2].Y,items[2].Count));
        }

        [Test]
        public void UnbeltedOrUnknownTorchCannotStartAnAttackOrFireTheOtherWeapon()
        {
            Take(Torch,21,1,0);
            Request(InventoryAction.Belt,21,2);
            em.AddComponentData(player,new PlayerCommand { BeltWeapon = 21, AttackHeld = true });
            Inventory();
            Assert.AreEqual(Torch,em.GetComponentData<WeaponState>(player).Weapon);
            Request(InventoryAction.Move,21);
            foreach (ulong uid in new ulong[] { 21, 11, 999 })
            {
                var cmd = new PlayerCommand { BeltWeapon = uid, AttackHeld = true };
                cmd.Attack.Set();
                cmd.Release.Set();
                em.SetComponentData(player,cmd);
                Inventory();
                Run<ActionIntentSystem>();
                var intent = em.GetBuffer<ActionIntent>(player)[0];
                Assert.IsFalse(intent.Press || intent.Held || intent.Release);
                Assert.AreEqual(Bow,em.GetComponentData<ActiveWeapon>(player).Weapon);
            }
        }

        private void WithFloor(System.Action exercise)
        {
            var floor = BoxCollider.Create(new BoxGeometry { Center = new float3(0,-.5f,0),
                Size = new float3(10,1,10), Orientation = quaternion.identity }, CollisionMatrix.For(CollisionLayers.World));
            var physics = new PhysicsWorld(1,0,0);
            try
            {
                var bodies = physics.Bodies;
                bodies[0] = new RigidBody { Entity = em.CreateEntity(), WorldFromBody = RigidTransform.identity,
                    Collider = floor, Scale = 1 };
                physics.CollisionWorld.BuildBroadphase(ref physics, 1f/SliceRoom.Hz, float3.zero);
                em.AddComponentData(room,new PhysicsWorldSingleton { PhysicsWorld = physics });
                exercise();
            }
            finally
            {
                em.SetComponentData(room,default(PhysicsWorldSingleton));
                physics.Dispose();
                floor.Dispose();
            }
        }
    }
}
