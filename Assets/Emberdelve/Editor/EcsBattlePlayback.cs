#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Emberdelve.Ballistics;
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Player;
using Emberdelve.Simulation.Combat;
using Emberdelve.Simulation.Player;
using Emberdelve.Skills;
using Emberdelve.Stats;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;
using Old = Emberdelve.Combat;
using Body = Unity.Physics.RigidBody;

namespace Emberdelve.EditorTools
{
    // Fixed command tape. All times are authority ticks. A row is replayed with each weapon.
    // The target cycles through the formation. The remaining bodies are outside the strike lane.
    internal sealed class EcsBattlePlayback : IDisposable
    {
        private const int Hz = SliceRoom.Hz;
        private const float Dt = 1f / Hz;
        private const int Source = 81;
        private readonly World world = new("Weapon replay", WorldFlags.GameServer);
        private readonly GameObject dummy = new("Legacy damage recipient");
        private readonly Old.HealthComponent health;
        private readonly Old.StatusComponent status;
        private readonly List<Old.HitShape> shapes = new();
        private readonly Entity room, actor;
        private readonly Entity[] enemies = new Entity[30];
        private readonly PhysicsCollider collider;
        private readonly Dictionary<Type, SystemHandle> systems = new();
        private EntityManager Em => world.EntityManager;
        private int now, compared, victim, pulses, fights, weapons;
        private readonly List<(int tick, DamageInfo info)> expected = new();
        private readonly Action<bool, string> check;
        private readonly System.Text.StringBuilder log = new(
            "weapon,row,mobs,x,z,hp,tick,command,source,target,zone,oldDamage,ecsDamage,dead\n");
        private static int Ticks(float t) => Mathf.CeilToInt(t * Hz - .0001f);

        private EcsBattlePlayback(EntityManager server, Entity enemy, Action<bool,string> require)
        {
            check = require;
            health = dummy.AddComponent<Old.HealthComponent>();
            status = Old.StatusComponent.Ensure(dummy);
            health.Damaged += hit => expected.Add((now, hit));
            Old.HitVolumeLayout.Collect(Old.HitVolumeLayout.EnsureHumanoid(dummy), shapes);
            room = Em.CreateEntity(typeof(SliceRoom), typeof(NetworkTime), typeof(SliceMetrics), typeof(PhysicsWorldSingleton));
            Em.AddBuffer<CombatLedger>(room);
            actor = Em.CreateEntity(typeof(Simulate), typeof(PlayerCommand), typeof(PlayerIdentity), typeof(LocalTransform),
                typeof(StatBlock), typeof(CombatKitRef), typeof(LookAngles), typeof(WeaponState), typeof(ComboState),
                typeof(GuardState), typeof(RiposteWindow), typeof(MoveState), typeof(DrawState), typeof(AmmoState),
                typeof(CommandDataInterpolationDelay), typeof(Health), typeof(HitReaction), typeof(Mana));
            Em.SetComponentData(actor, new PlayerIdentity { Value = Source });
            Em.SetComponentData(actor, LocalTransform.Identity);
            Em.AddBuffer<ActionIntent>(actor);
            Em.AddBuffer<CueEvent>(actor);
            Em.AddBuffer<HitCandidate>(actor);
            Em.AddBuffer<StrikeStop>(actor);
            Em.AddBuffer<MeleeContact>(actor);
            Em.AddBuffer<ProjectileState>(actor);
            Em.AddBuffer<ProjectileHit>(actor);
            Em.AddBuffer<FireRequest>(actor);
            Em.AddBuffer<ReactionRequest>(actor);
            Em.AddBuffer<ParryEvent>(actor);
            Em.AddBuffer<DamageEvent>(actor);
            Em.AddBuffer<SpendMana>(actor);

            collider = server.GetComponentData<PhysicsCollider>(enemy);
            var volumes = server.GetBuffer<HitVolume>(enemy, true);
            for (int i = 0; i < enemies.Length; ++i)
            {
                var target = enemies[i] = Em.CreateEntity(typeof(PlayerIdentity), typeof(LocalTransform), typeof(EnemyTag),
                    typeof(GuardState), typeof(Health), typeof(Dead), typeof(StatBlock), typeof(CombatKitRef));
                Em.SetComponentData(target, new PlayerIdentity { Value = 200 + i });
                Em.SetComponentData(target, server.GetComponentData<CombatKitRef>(enemy));
                Em.SetComponentData(target, new StatBlock { MaxHealth = 200 });
                Em.SetComponentData(target, new Health { Max = 200, Value = 200 });
                Em.SetComponentEnabled<Dead>(target, false);
                Em.AddBuffer<HitVolume>(target).CopyFrom(volumes);
                Em.AddBuffer<GuardHistory>(target);
                Em.AddBuffer<CueEvent>(target);
                Em.AddBuffer<ReactionRequest>(target);
                Em.AddBuffer<DamageEvent>(target);
                Em.AddBuffer<ApplyStatus>(target);
                Em.AddBuffer<StatusEffect>(target);
                Em.AddBuffer<StatsDirty>(target);
            }
        }

        public void Dispose()
        {
            world.Dispose();
            UnityEngine.Object.Destroy(dummy);
        }

        public static void Run(World server, Action<bool,string> check)
        {
            var em = server.EntityManager;
            using var q = em.CreateEntityQuery(typeof(SliceRoom));
            using var replay = new EcsBattlePlayback(em, q.GetSingleton<SliceRoom>().Enemy, check);
            var kits = em.GetBuffer<RoomLoadout>(q.GetSingletonEntity(), true);
            check(kits.Length == Enum.GetValues(typeof(SliceLoadout)).Length, "Incomplete weapon catalogue");
            for (int i = 1; i < kits.Length; ++i)
            {
                var kit = em.GetComponentData<CombatKitRef>(kits[i].Prefab);
                var preset = (SliceLoadout)i;
                check(kit.Value.Value.Preset == preset, "Wrong prefab mapping " + preset);
                var hero = AssetDatabase.LoadAssetAtPath<CharacterClassData>(preset == SliceLoadout.Archer
                    ? "Assets/Emberdelve/Data/Class_Archer.asset" : EmberdelveEcsSliceBuilder.Warrior);
                var gear = CombatProfileImporter.Equipment(preset, hero);
                var stat = new StatsComponent();
                stat.Initialize(hero);
                var stack = new CharacterStatStack();
                stack.Build(hero);
                var stats = EffectiveStatsResolver.Capture(hero, stat, stack, null, null, default);
                CheckAimGrid(kit, gear.melee, check);
                replay.Compare(kit, gear.melee, stats);
                if (preset == SliceLoadout.Warrior || preset == SliceLoadout.Archer || preset == SliceLoadout.ClubAndBoneBow)
                    replay.Compare(kit, gear.ranged, stats);
            }
            check(replay.weapons == 14 && replay.fights == 700, "Weapon coverage");
            replay.Lifecycle(em.GetComponentData<CombatKitRef>(kits[1].Prefab));
            if (Application.isBatchMode && !string.IsNullOrEmpty(Application.consoleLogPath))
                System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.consoleLogPath),
                    "combat-replay.csv"), replay.log.ToString());
            Debug.Log($"[CombatReplay] weapons={replay.weapons} fights={replay.fights} mobs=1/10/30 ledger={replay.compared} dot={replay.pulses}");
        }

        private static void CheckAimGrid(CombatKitRef kit, WeaponData weapon, Action<bool,string> check)
        {
            ref var k = ref kit.Value.Value;
            var eye = new Vector3(.3f, k.Eye, -.2f);
            for (int step = 0; step < k.Steps.Length; ++step)
            {
                ref var data = ref k.Steps[step];
                var pattern = weapon.swingPatterns[data.Pattern];
                int blades = Old.WeaponContactPath.Find(weapon, pattern)?.Paired == true ? 2 : 1;
                int n = data.Path.Length / blades - 1;
                var warning = Old.BladeWarning.Describe(pattern, weapon, eye, 0, 0, CombatFlowTuning.Default, n);
                float error = 0f;
                for (int p = -2 * Old.WeaponContactPath.Level; p <= 2 * Old.WeaponContactPath.Level; ++p)
                {
                    float pitch = p * (.5f * Old.WeaponContactPath.PitchStep);
                    var frame = new Old.SwingFrame(eye, 37f, pitch);
                    var rotation = quaternion.EulerZXY(math.radians(new float3(pitch, 37f, 0)));
                    for (int i = 0; i <= n; ++i)
                    for (int hand = 0; hand < blades; ++hand)
                    {
                        warning.SegmentAt(frame, i, out var a, out var b, hand == 1);
                        CombatTrace.Edge(ref data, i*blades+hand, pitch, out var grip, out var edge);
                        error = math.max(error, math.distance((float3)(a-eye), math.rotate(rotation, grip)));
                        error = math.max(error, math.distance((float3)(b-eye), math.rotate(rotation, edge)));
                    }
                }
                check(n > 0 && (n+1)*blades == data.Path.Length && data.Radius == warning.SweepRadius && error < .0001f,
                    $"{weapon.name} {pattern.name} contact radius {data.Radius}/{warning.SweepRadius}, error {error:R} m");
            }
        }

        private void Update<T>() where T : unmanaged, ISystem
        {
            if (!systems.TryGetValue(typeof(T), out var handle))
                systems.Add(typeof(T), handle = world.GetOrCreateSystem<T>());
            handle.Update(world.Unmanaged);
        }

        private void TimeAt(int tick)
        {
            now = tick;
            Em.SetComponentData(room, new NetworkTime { ServerTick = new NetworkTick((uint)tick), ServerTickFraction = 1 });
        }

        private void Command(bool press = false, bool release = false, bool reload = false)
        {
            var command = new PlayerCommand();
            if (press) command.Attack.Set();
            if (release) command.Release.Set();
            if (reload) command.Reload.Set();
            Em.SetComponentData(actor, command);
            Update<ActionIntentSystem>();
            Update<ActionGateSystem>();
            Update<WeaponActionSystem>();
        }

        // Old authority uses its own authored timings, sweep samples and hit-zone selection.
        private (int offset, DamageInfo hit, int duration) Strike(WeaponData weapon, int step,
            EffectiveStatsSnapshot stats, Vector3 eye, Vector3 offset)
        {
            var pattern = weapon.swingPatterns[weapon.HasComboChain ? weapon.comboSteps[step].patternIndex : step];
            var authored = weapon.ComboTiming(step, pattern);
            var timing = ActionSpeedRules.Resolve(authored.Windup, authored.Active, authored.Recovery,
                authored.WallRecoil, weapon.cooldown, stats.ActionSpeedFactor, 0);
            var frame = new Old.SwingFrame(eye, Quaternion.identity);
            var intent = new Old.AttackIntent(Source, EntityKind.LocalPlayer, weapon, 1, eye, Vector3.forward, 3, step, 0);
            int n = Old.SwingGeometry.SampleCount(pattern, weapon, CombatFlowTuning.Default.swingTurnCeilingDegPerSec, timing.Active);
            var warning = Old.BladeWarning.Describe(pattern,weapon,eye,0,0,CombatFlowTuning.Default,n);
            int window = Mathf.CeilToInt(n * Mathf.Clamp01(pattern.contactWindow / authored.Active));
            int close = -1;
            float best = -1;
            DamageInfo hit = default;
            int blades = warning.Paired ? 2 : 1;
            for (int j = 0; j <= n && (close < 0 || j <= close); ++j)
            for (int hand = 0; hand < blades; ++hand)
            {
                warning.SegmentAt(frame,j,out var a,out var b,hand == 1);
                foreach (var shape in shapes)
                {
                    float depth = Old.SwingGeometry.SweepDepth(a,b,shape.A+offset,shape.B+offset,
                        shape.Radius,warning.SweepRadius,out var point);
                    if (depth < 0 || (best >= 0 && !(depth > best + 1e-4f ||
                        (Mathf.Abs(depth-best) <= 1e-4f && (int)shape.Location < (int)hit.Location)))) continue;
                    if (close < 0) close = Mathf.Min(j + window, n);
                    best = depth;
                    var contact = new Old.HitCandidate(200 + victim, point, shape.Location == HitLocation.Head);
                    float ratio = Vector3.Distance(point,a) / Vector3.Distance(b,a);
                    hit = Old.DamageResolver.ResolveSwing(weapon,pattern,intent,contact,shape.Location,
                        HitLocationTable.Default.Multiplier(shape.Location), null, stats.GetOutgoingDamageMultiplier(weapon), stats.GetFlatWeaponDamageBonus(weapon),
                        weapon.HasComboChain ? weapon.comboSteps[step].damageMultiplier : 1f, weapon.ImpactMultiplier(ratio));
                }
            }
            return (close < 0 ? -1 : Ticks(timing.Windup + timing.Active * close / n), hit, Ticks(timing.Total));
        }

        private (int offset, DamageInfo hit) Shot(WeaponData weapon, EffectiveStatsSnapshot stats, Vector3 eye, Vector3 offset)
        {
            var intent = new Old.AttackIntent(Source, EntityKind.LocalPlayer, weapon, 1, eye, Vector3.forward, weapon.rangedRange, 0, 0);
            var flight = new BallisticState(eye.x, eye.y, eye.z, 0, 0, weapon.projectileSpeed);
            for (int j = 0; j < Ticks(weapon.projectileMaxFlightTime); ++j)
            {
                var a = new Vector3(flight.PX, flight.PY, flight.PZ);
                flight = ProjectileBallistics.Advance(in flight, weapon.projectileGravity, Dt);
                var b = new Vector3(flight.PX, flight.PY, flight.PZ);
                float best = -1;
                DamageInfo hit = default;
                foreach (var shape in shapes)
                {
                    float depth = Old.SwingGeometry.SweepDepth(a,b,shape.A+offset,shape.B+offset,
                        shape.Radius,weapon.projectileRadius,out var point);
                    if (depth < 0 || (best >= 0 && !(depth > best + 1e-4f ||
                        (Mathf.Abs(depth-best) <= 1e-4f && (int)shape.Location < (int)hit.Location)))) continue;
                    best = depth;
                    var contact = new Old.HitCandidate(200 + victim, point, shape.Location == HitLocation.Head);
                    hit = Old.DamageResolver.Resolve(weapon, intent, contact, null, stats.GetOutgoingDamageMultiplier(weapon),
                        stats.GetFlatWeaponDamageBonus(weapon), rangedProjectile:true, projectileLocation:shape.Location,
                        projectileLocationMultiplier:HitLocationTable.Default.Multiplier(shape.Location),
                        airTimeFalloff:weapon.HasAirTimeFalloff ? weapon.AirTimeFalloffScale((j+1f)/Hz) : -1f);
                }
                if (best >= 0) return (j, hit);
            }
            throw new InvalidOperationException(weapon.name + " missed the firing lane");
        }

        // Keep collecting independent failures so a single mismatch never hides the other weapons.
        private void Compare(CombatKitRef kit, WeaponData weapon, EffectiveStatsSnapshot stats)
        {
            try { Weapon(kit, weapon, stats); }
            catch (InvalidOperationException failure) { check(false, weapon.name + " " + failure); }
        }

        private void Weapon(CombatKitRef kit, WeaponData weapon, EffectiveStatsSnapshot stats)
        {
            ref var k = ref kit.Value.Value;
            Em.SetComponentData(actor, kit);
            Em.SetComponentData(actor, k.Stats);
            Em.SetComponentData(actor, new Health { Value = k.Stats.MaxHealth, Max = k.Stats.MaxHealth });
            var times = new List<int>();
            var duration = new List<int>();
            int before = compared;
            bool lateral = !weapon.IsRanged && k.Preset == SliceLoadout.ClubAndBoneBow;
            // Keep the centre-line miss. The club's authored base travels from x=-1.19 to -1.15,
            // reaching -1.35 mid-swing. Its damage lane is to the left of the wielder.
            bool fists = !weapon.IsRanged && k.Preset == SliceLoadout.Fists;
            bool torch = !weapon.IsRanged && k.Preset == SliceLoadout.Torch;
            // The fixed-pose replay has no lunge. Keep the 1.30 m miss and test
            // lethality inside the actual reach of the two measured daggers.
            bool daggers = !weapon.IsRanged && k.Preset == SliceLoadout.Daggers;
            for (int row = lateral || fists || daggers ? -1 : 0; row < 50; ++row)
            {
                // Compact deterministic tape. Positions in centimetres, attack spacing in ticks.
                int count = row < 0 || row % 3 == 0 ? 1 : row % 3 == 1 ? 10 : 30;
                victim = row < 0 ? 0 : (row * 7) % count;
                float z = weapon.IsRanged ? 3f + (row * 37 % 440) * .01f :
                    (fists ? .65f : daggers ? .90f : torch ? .93f : 1.15f) + (row % 5) * (fists ? .02f : daggers ? .04f : .05f);
                float lane = lateral ? -1.30f : 0;
                var offset = row < 0 && daggers ? new Vector3(-.025f, 0, 1.30f) :
                    row < 0 ? new Vector3(-.075f, 0, 1.15f) :
                    new Vector3(lane + (row * 3 % 7 - 3) * .025f, 0, z);
                // The miss marker is not a timing sample. Reproduce the original
                // daggers row, including its three-tick gap after recovery.
                int sample = row >= 0 ? row : daggers ? 3 : 0;
                int hp = 70 + sample % 9 * 5, gap = sample % 4;
                var physics = new PhysicsWorld(count, 0, 0);
                try
                {
                    var bodies = physics.Bodies;
                    for (int i = 0; i < count; ++i)
                    {
                        float3 point = i == victim ? (float3)offset : new float3(3 + i % 6, 0, 1 + i / 6);
                        bodies[i] = new Body { Entity = enemies[i], WorldFromBody = new RigidTransform(quaternion.identity, point),
                            Collider = collider.Value, Scale = 1 };
                        Em.SetComponentData(enemies[i], LocalTransform.FromPosition(point));
                    }
                    physics.CollisionWorld.BuildBroadphase(ref physics, Dt, float3.zero);
                    Em.SetComponentData(room, new PhysicsWorldSingleton { PhysicsWorld = physics });
                    Fight(kit, weapon, stats, offset, hp, gap, row, count);
                    if (row < 0) continue;
                    times.Add(expected[^1].tick - expected[0].tick);
                    duration.Add(expected[^1].tick - 100);
                }
                finally
                {
                    Em.SetComponentData(room, default(PhysicsWorldSingleton));
                    physics.Dispose();
                }
            }
            ++weapons;
            times.Sort();
            duration.Sort();
            Debug.Log($"[CombatReplay] {weapon.name} pairs=50 exact={compared-before} " +
                $"ttk={times[0]}/{(times[24]+times[25])*.5f}/{times[49]} " +
                $"duration={duration[0]}/{(duration[24]+duration[25])*.5f}/{duration[49]} ticks");
        }

        private void Fight(CombatKitRef kit, WeaponData weapon, EffectiveStatsSnapshot stats,
            Vector3 offset, int hp, int gap, int row, int count)
        {
            ref var k = ref kit.Value.Value;
            var target = enemies[victim];
            bool bow = weapon.IsRanged;
            var eye = Vector3.up * k.Eye;
            string prefix = FormattableString.Invariant($"{weapon.name},{row},{count},{offset.x:R},{offset.z:R},{hp},");
            health.Configure(hp, 0, 0);
            status.ClearStatuses();
            expected.Clear();
            Em.GetBuffer<CombatLedger>(room).Clear();
            Em.GetBuffer<StatusEffect>(target).Clear();
            Em.GetBuffer<ApplyStatus>(target).Clear();
            Em.GetBuffer<ReactionRequest>(target).Clear();
            Em.GetBuffer<CueEvent>(target).Clear();
            Em.GetBuffer<CueEvent>(actor).Clear();
            Em.SetComponentEnabled<Dead>(target, false);
            Em.SetComponentData(target, new StatBlock { MaxHealth = hp });
            Em.SetComponentData(target, new Health { Max = hp, Value = hp });
            Em.SetComponentData(actor, new WeaponState { Weapon = bow ? k.Bow : k.Sword, Unshielded = !k.HasShield });
            Em.SetComponentData(actor, default(ComboState));
            Em.SetComponentData(actor, default(DrawState));
            Em.SetComponentData(actor, new AmmoState { Loaded = k.Magazine, Reserve = k.Reserve });
            Em.GetBuffer<ProjectileState>(actor).Clear();
            Em.GetBuffer<ProjectileHit>(actor).Clear();
            int next = 100, attack = 0, step = 0, end = 0, contact = -1;
            int release = -1, flightEnd = -1, loaded = weapon.magazineSize;
            int length = weapon.HasComboChain ? weapon.ComboLength : weapon.swingPatterns.Length;
            DamageInfo hit = default;
            int checkedRows = 0;
            bool dot = weapon.hitDotDamage > 0;
            for (int t = 100; t < 4500 && !health.IsDead; ++t)
            {
                if (row < 0 && t > 100 && t == next && (k.Preset != SliceLoadout.Daggers || step == 0)) break;
                bool swing = !bow && t >= next;
                bool fire = bow && t == next;
                bool inFlight = bow && t >= release && t <= flightEnd;
                bool active = !bow && t >= end && t < next;
                if (!dot && !swing && !fire && !active && !inFlight && t != contact) continue;
                TimeAt(t);
                if (swing)
                {
                    log.Append(prefix).Append(t).AppendLine(",press,,,,,,");
                    var legacy = Strike(weapon, step, stats, eye, offset);
                    contact = legacy.offset < 0 ? -1 : t + legacy.offset;
                    hit = legacy.hit;
                    Command(press:true);
                    var current = Em.GetComponentData<WeaponState>(actor);
                    if (current.Step != step || current.Phase != AttackPhase.Windup)
                        throw new InvalidOperationException($"{weapon.name} row={row} tick={t} expected step {step}, got {current.Step}/{current.Phase}");
                    end = t + k.Steps[step].Windup;
                    next = t + legacy.duration + gap;
                    step = step + 1 < length && legacy.duration + gap < k.Steps[step].ChainEnd ? step + 1 : 0;
                }
                if (active && t <= next)
                {
                    Command();
                    Update<MeleeSweepSystem>();
                }
                if (fire)
                {
                    bool reload = weapon.magazineSize > 0 && loaded == 0;
                    log.Append(prefix).Append(t).AppendLine(reload ? ",reload,,,,,," : ",press,,,,,,");
                    Command(press:!reload, reload:reload);
                    Update<ReloadSystem>();
                    Update<RangedActionSystem>();
                    if (reload)
                    {
                        loaded = weapon.magazineSize;
                        next = t + Ticks(ActionSpeedRules.ReloadDuration(weapon.reloadTime, stats.ActionSpeedFactor));
                    }
                    else
                    {
                        ++attack;
                        --loaded;
                        release = t + Ticks(ActionSpeedRules.DrawDuration(weapon.drawTime, stats.ActionSpeedFactor));
                        var legacy = Shot(weapon, stats, eye, offset);
                        hit = legacy.hit;
                        contact = release + legacy.offset;
                        flightEnd = contact + 1;
                        next = release + Mathf.Max(legacy.offset + 2, Ticks(Mathf.Max(weapon.cooldown,weapon.releaseRecoverySeconds))) + gap;
                    }
                }
                if (t == release)
                {
                    log.Append(prefix).Append(t).AppendLine(",release,,,,,,");
                    Command(release:true);
                    Update<RangedActionSystem>();
                    Update<ProjectileSpawnSystem>();
                }
                if (inFlight) Update<ProjectileMoveSystem>();
                if (!Em.GetBuffer<HitCandidate>(actor).IsEmpty) Update<HitResolveSystem>();
                if (inFlight) Update<ProjectileEndSystem>();
                if (t == contact)
                {
                    health.ApplyDamage(hit);
                    if (dot && !health.IsDead) status.ApplyStatus(weapon.HitDotSpec, Source);
                }
                if (dot && !health.IsDead) status.Tick(Dt);
                if (dot || t == contact) Update<StatusTickSystem>();
                if (!Em.GetBuffer<DamageEvent>(target).IsEmpty || t == contact || expected.Count > checkedRows)
                {
                    Update<DamageApplySystem>();
                    Update<DeathSystem>();
                }
                var actual = Em.GetBuffer<CombatLedger>(room);
                if (actual.Length != expected.Count)
                    throw new InvalidOperationException($"{weapon.name} row={row} t={t} legacy={expected.Count} ECS={actual.Length} planned={contact}");
                while (checkedRows < expected.Count)
                {
                    var before = expected[checkedRows];
                    var after = actual[checkedRows++];
                    if (after.Tick != new NetworkTick((uint)before.tick) || after.Target != 200 + victim ||
                        after.Source != before.info.SourceCombatId || after.Zone != before.info.Location ||
                        after.Amount != before.info.Amount || after.Blocked)
                        throw new InvalidOperationException($"{weapon.name} row={row} t={t} " +
                            $"old={before.info.SourceCombatId}/{before.info.Location}/{before.info.Amount:R} " +
                            $"ecs={after.Source}/{after.Zone}/{after.Amount:R}");
                    log.Append(prefix).AppendLine(FormattableString.Invariant(
                        $"{t},hit,{after.Source},{after.Target},{after.Zone},{before.info.Amount:R},{after.Amount:R},{health.IsDead}"));
                    if (t != contact) ++pulses;
                    ++compared;
                }
                if (health.IsDead != Em.IsComponentEnabled<Dead>(target))
                    throw new InvalidOperationException($"{weapon.name} death diverged at {t}");
            }
            if (row < 0)
            {
                check(checkedRows == 0 && health.CurrentHealth == hp && Em.GetComponentData<Health>(target).Value == hp,
                    weapon.name + " should miss at the reference position");
                return;
            }
            if (!health.IsDead || checkedRows == 0)
                throw new InvalidOperationException($"{weapon.name} row {row} no kill, hits={checkedRows} shots={attack}");
            ++fights;
        }

        private void Lifecycle(CombatKitRef kit)
        {
            ref var k = ref kit.Value.Value;
            TimeAt(5100);
            Em.SetComponentData(actor, kit);
            Em.SetComponentData(actor, k.Stats);
            Em.SetComponentData(actor, new Mana { Value = k.Stats.MaxMana });
            Em.SetComponentData(actor, new Health { Value = 50, Max = k.Stats.MaxHealth, Hurt = new NetworkTick(5100) });
            Em.GetBuffer<SpendMana>(actor).Add(new SpendMana { Value = 10 });
            Update<VitalsRegenSystem>();
            check(Em.GetComponentData<Mana>(actor).Value == k.Stats.MaxMana - 10 &&
                Em.GetBuffer<DamageEvent>(actor).IsEmpty, "Recovery delay");
            TimeAt(5100 + math.max(k.ManaDelay, k.RegenDelay));
            Update<VitalsRegenSystem>();
            check(Em.GetComponentData<Mana>(actor).Value > k.Stats.MaxMana - 10 &&
                Em.GetComponentData<Health>(actor).Value == 50, "Mana regen and health writer");
            Update<DamageApplySystem>();
            check(Em.GetComponentData<Health>(actor).Value > 50, "Health regen");
            TimeAt(6000);
            Em.GetBuffer<ParryEvent>(actor).Add(new ParryEvent { Tick = new NetworkTick(6000) });
            Update<RiposteSystem>();
            TimeAt(6001);
            Em.GetBuffer<DamageEvent>(actor).Add(new DamageEvent { Tick = new NetworkTick(6001), Amount = 2 });
            Update<DamageApplySystem>();
            Update<RiposteSystem>();
            check(!Em.GetComponentData<RiposteWindow>(actor).Until.IsValid, "Damage must cancel the counter");
            TimeAt(6100);
            Em.SetComponentData(actor, new WeaponState { Weapon = k.Sword, Unshielded = true });
            Em.GetBuffer<ParryEvent>(actor).Add(new ParryEvent { Tick = new NetworkTick(6100) });
            Update<RiposteSystem>();
            TimeAt(6101);
            Command(press:true);
            Update<RiposteSystem>();
            check(Em.GetComponentData<WeaponState>(actor).Step == k.Riposte &&
                !Em.GetComponentData<RiposteWindow>(actor).Until.IsValid, "Riposte must consume parry");
            Debug.Log("[CombatReplay] regen, spend, riposte and death OK");
        }
    }
}
#endif
