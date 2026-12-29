using Emberdelve.Components;
using Emberdelve.Simulation.Combat;
using Emberdelve.Simulation.Player;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace Emberdelve.Tests
{
    public sealed class EquipmentStatTests
    {
        private World world;
        private EntityManager em;
        private Entity hero, clock;
        private BlobAssetReference<CombatProfile> profile;

        [SetUp]
        public void SetUp()
        {
            using var builder = new BlobBuilder(Allocator.Temp);
            ref var k = ref builder.ConstructRoot<CombatProfile>();
            k.Bow = 1;
            k.Magazine = 8;
            k.Stats.Dexterity = 16;
            k.DefaultMovement.Percent = new float3(.15f,.15f,0f);
            k.Ground = new MovementStats { Walk = 5.315875f, Sprint = 7.912f, Crouch = 5.315875f * .65f };
            var speeds = builder.Allocate(ref k.SpeedsByDexterity, 18);
            speeds[16] = new float2(4.3f, 6.4f) * 1.075f;
            speeds[17] = new float2(4.3f, 6.4f) * 1.085f;
            var actions = builder.Allocate(ref k.ActionTicksByDexterity, 18);
            actions[16] = new int2(121, 201);
            actions[17] = new int2(120, 199);
            k.BlockThresholds = new float2(.9f,1.5f);
            k.BlockTicks = new int3(10,20,30);
            profile = builder.CreateBlobAssetReference<CombatProfile>(Allocator.Persistent);
            world = new World("Gear modifiers", WorldFlags.GameServer);
            em = world.EntityManager;
            clock = em.CreateEntity(typeof(NetworkTime));
            hero = em.CreateEntity(typeof(Simulate), typeof(CombatKitRef), typeof(StatBlock), typeof(StatModifier),
                typeof(StatsDirty), typeof(StatusEffect), typeof(AmmoState), typeof(DrawState), typeof(WeaponState),
                typeof(ActionIntent), typeof(FireRequest), typeof(CueEvent), typeof(PlayerIdentity), typeof(LocalTransform));
            em.SetComponentData(hero, new CombatKitRef { Value = profile });
            em.SetComponentData(hero, new WeaponState { Weapon = 1 });
            em.SetComponentData(hero, new AmmoState { Loaded = 2, Reserve = 5 });
            em.GetBuffer<ActionIntent>(hero).Add(default);
            Tick(10);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
            profile.Dispose();
        }

        private void Tick(uint tick) => em.SetComponentData(clock,
            new NetworkTime { ServerTick = new NetworkTick(tick), ServerTickFraction = 1 });
        private void Run<T>() where T : unmanaged, ISystem => world.GetOrCreateSystem<T>().Update(world.Unmanaged);

        private void Intent(ActionIntent action)
        {
            var commands = em.GetBuffer<ActionIntent>(hero);
            commands[0] = action;
        }

        private StatBlock Apply(params StatModifier[] modifiers)
        {
            var mods = em.GetBuffer<StatModifier>(hero);
            mods.Clear();
            foreach (var m in modifiers) mods.Add(m);
            em.GetBuffer<StatsDirty>(hero).Add(default);
            Run<StatRecalcSystem>();
            return em.GetComponentData<StatBlock>(hero);
        }

        [Test]
        public void BootsStackAfterDexterityAndBeforeFlatWalkAndCrouch()
        {
            var boots = new StatModifier { Dexterity = 1,
                Movement = new MovementBonuses { Percent = new float3(.18f,.12f,0) } };
            var flat = new StatModifier { Movement = new MovementBonuses { Flat = new float3(.2f,0,0) } };
            var result = Apply(boots, flat);
            var baseline = profile.Value.Ground;
            Assert.AreEqual(6.3310835f + .2f, baseline.Walk + result.SpeedBonus.x, .0001f);
            Assert.AreEqual(8.943872f, baseline.Sprint + result.SpeedBonus.y, .0001f);
            Assert.AreEqual((6.3310835f + .2f) * .65f, baseline.Crouch + result.SpeedBonus.z, .0001f);
            var withoutFleet = Apply(boots, new StatModifier { Source = StatModifier.PassiveSource });
            Assert.AreEqual(4.3f * 1.085f * 1.18f, baseline.Walk + withoutFleet.SpeedBonus.x, .0001f);
            Assert.Less(math.length(Apply().SpeedBonus), .0001f);
        }

        [Test]
        public void NewActionsUseCurrentDexterityAndExistingDrawKeepsItsDuration()
        {
            var boots = new StatModifier { Dexterity = 1 };
            Apply(boots);
            Intent(new ActionIntent { Press = true, Held = true });
            Run<RangedActionSystem>();
            Assert.AreEqual(120, em.GetComponentData<DrawState>(hero).DrawTicks);
            var unequipped = Apply();
            Assert.AreEqual(121, profile.Value.DrawTicks(unequipped));
            Assert.AreEqual(201, profile.Value.ReloadTicks(unequipped));
            Tick(70);
            Intent(new ActionIntent { Held = true });
            Run<RangedActionSystem>();
            Assert.AreEqual(.5f, em.GetComponentData<DrawState>(hero).Charge, .0001f);
            em.SetComponentData(hero, default(DrawState));
            Apply(boots);
            Intent(new ActionIntent { Reload = true });
            Run<ReloadSystem>();
            Assert.AreEqual(199, em.GetComponentData<AmmoState>(hero).ReloadEnd.TicksSince(new NetworkTick(70)));
        }

        [Test]
        public void CrouchLowersSwordAndArrowContactsButKeepsFeetAndStandingVolumes()
        {
            var history = em.AddBuffer<GuardHistory>(hero);
            history.Resize(SliceRoom.History, NativeArrayOptions.ClearMemory);
            var seen = new NetworkTick(20);
            history[(int)(seen.TickIndexForValidTick % SliceRoom.History)] = new GuardHistory { Tick = seen, Crouched = true };
            Assert.IsTrue(CombatTrace.Crouched(false, history, new NetworkTick(24), seen));
            Assert.IsFalse(CombatTrace.Crouched(false, history, seen, seen));
            var zones = em.AddBuffer<HitVolume>(hero);
            void Add(Core.HitLocation zone, float min, float max, float radius) =>
                zones.Add(new HitVolume { Zone = zone, A = new float3(0,min,0), B = new float3(0,max,0), Radius = radius });
            Add(Core.HitLocation.Head,1.85f,1.85f,.24f);
            Add(Core.HitLocation.Body,1f,1.45f,.33f);
            Add(Core.HitLocation.Feet,.12f,.25f,.12f);
            Core.HitLocation Trace(float y, float radius, float lowEye) =>
                CombatTrace.Touch(RigidTransform.identity, zones, new float3(0,y,-1), new float3(0,y,1),
                    radius,out var zone,out _,out _,lowEye) ? zone : Core.HitLocation.Unspecified;
            Assert.AreEqual(Core.HitLocation.Unspecified,Trace(1.475f,.2015f,1.05f));
            Assert.AreEqual(Core.HitLocation.Unspecified,Trace(1.475f,.025f,1.05f));
            Assert.AreEqual(Core.HitLocation.Head,Trace(1f,.025f,1.05f));
            Assert.AreEqual(Core.HitLocation.Body,Trace(.7f,.2015f,1.05f));
            Assert.AreEqual(Core.HitLocation.Feet,Trace(.15f,.025f,1.05f));
            Assert.AreEqual(Core.HitLocation.Body,Trace(1.475f,.2015f,0));
        }

        [Test]
        public void BulwarkAndCuirassReduceBlockRecoilWithoutCompoundingOnRecalculation()
        {
            var passive = new StatModifier { Source = StatModifier.PassiveSource, BlockRecoilReduction = .12f };
            var cuirass = new StatModifier { BlockRecoilReduction = .08f };
            var both = Apply(passive, cuirass);
            Assert.AreEqual(.2f, both.BlockRecoilReduction, .0001f);
            var normal = HitResolveSystem.BlockReaction(ref profile.Value, 10, 10, 0);
            var reduced = HitResolveSystem.BlockReaction(ref profile.Value, 10, 10, both.BlockRecoilReduction);
            Assert.AreEqual(2, normal.Strength);
            Assert.AreEqual(1, reduced.Strength);
            Assert.AreEqual(8, reduced.Duration);
            Assert.AreEqual(.12f, Apply(passive).BlockRecoilReduction, .0001f);
            Assert.AreEqual(0, Apply().BlockRecoilReduction);
        }
    }
}
