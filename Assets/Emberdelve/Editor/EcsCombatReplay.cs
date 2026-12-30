#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Rules;
using Emberdelve.Player;
using Emberdelve.Simulation.Combat;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;
using Old = Emberdelve.Combat;
using Dots = Unity.Physics;

namespace Emberdelve.EditorTools
{
    internal static class EcsCombatReplay
    {
        public static void Check(World server, Action<bool,string> check)
        {
            using var query = server.EntityManager.CreateEntityQuery(typeof(SliceRoom));
            var prefab = query.GetSingleton<SliceRoom>().Player;
            var kit = server.EntityManager.GetComponentData<CombatKitRef>(prefab);
            ref var k = ref kit.Value.Value;
            var volumes = server.EntityManager.GetBuffer<HitVolume>(prefab, true);
            var hero = AssetDatabase.LoadAssetAtPath<CharacterClassData>(EmberdelveEcsSliceBuilder.Warrior);
            var sword = hero.primaryWeapon;
            var target = new GameObject("Legacy fixed pose");
            var oldShapes = new List<Old.HitShape>();
            try { Old.HitVolumeLayout.Collect(Old.HitVolumeLayout.EnsureHumanoid(target), oldShapes); }
            finally { UnityEngine.Object.Destroy(target); }
            int matched = 0, contacts = 0;
            float totalOld = 0, totalNew = 0;
            int deathOld = -1, deathNew = -1, start = 0;
            for (int step = 0; step < k.Steps.Length; ++step)
            {
                ref var data = ref k.Steps[step];
                var pattern = sword.swingPatterns[data.Pattern];
                var origin = new Vector3(0,k.Eye,0);
                var frame = new Old.SwingFrame(origin, Quaternion.identity);
                var intent = new Old.AttackIntent(1, EntityKind.LocalPlayer, sword, 1, origin, Vector3.forward, 3, step, 0);
                foreach (float x in new[] { 0f, .22f, -.22f })
                {
                    var offset = new Vector3(x,0,1.65f);
                    var transform = new RigidTransform(quaternion.identity, offset);
                    int oldTick = -1, newTick = -1;
                    HitLocation legacyZone = default, ecsZone = default;
                    float oldAmount = 0, newAmount = 0;
                    var authored = step < sword.ComboLength ? sword.ComboTiming(step,pattern) : pattern.Timing;
                    int samples = Old.SwingGeometry.SampleCount(pattern,sword,CombatFlowTuning.Default.swingTurnCeilingDegPerSec,authored.Active);
                    var warning = Old.BladeWarning.Describe(pattern,sword,origin,0,0,CombatFlowTuning.Default,samples);
                    int window = Mathf.CeilToInt(pattern.contactWindow / (authored.Active / samples));
                    int close = -1, settle = -1;
                    float best = -1, deepest = -1;
                    for (int i = 0; i <= samples && (close < 0 || i <= close); ++i)
                    {
                        warning.SegmentAt(frame,i,out var a,out var b);
                        foreach (var shape in oldShapes)
                        {
                            float depth = Old.SwingGeometry.SweepDepth(a,b,shape.A+offset,shape.B+offset,
                                shape.Radius,warning.SweepRadius,out var point);
                            if (depth < 0 || (best >= 0 && !(depth > best + 1e-4f ||
                                (Mathf.Abs(depth-best) <= 1e-4f && (int)shape.Location < (int)legacyZone)))) continue;
                            if (close < 0) close = Mathf.Min(i + window, samples);
                            best = depth;
                            legacyZone = shape.Location;
                            oldTick = start + Mathf.CeilToInt((authored.Windup + authored.Active * close / samples) * SliceRoom.Hz - .0001f);
                            var hit = new Old.HitCandidate(2,point,legacyZone == HitLocation.Head);
                            float ratio = Vector3.Distance(point,a) / Vector3.Distance(b,a);
                            oldAmount = Old.DamageResolver.ResolveSwing(sword,pattern,intent,hit,legacyZone,
                                HitLocationTable.Default.Multiplier(legacyZone),null,k.Stats.Melee,k.Stats.Flat,
                                step < sword.ComboLength ? sword.comboSteps[step].damageMultiplier : sword.riposteDamageMultiplier,
                                sword.ImpactMultiplier(ratio)).Amount;
                        }
                    }
                    for (int i = 0; i < data.Path.Length && (settle < 0 || i <= settle); ++i)
                    {
                        float3 from = (float3)origin + data.Path[i].A, to = (float3)origin + data.Path[i].B;
                        if (!CombatTrace.Touch(transform,volumes,from,to,data.Radius,out var found,out var contact,out var depth)
                            || !CombatTrace.Better(depth,found,deepest,ecsZone)) continue;
                        if (settle < 0) settle = math.min(i + data.Window, data.Path.Length - 1);
                        deepest = depth;
                        ecsZone = found;
                        newTick = start + data.Path[settle].Tick;
                        newAmount = CombatMath.Swing(k.SwordDamage,data.PatternScale,data.ComboScale,
                            CombatTrace.ZoneScale(ref k,from,to,contact),k.Stats.Flat,k.Stats.Melee,k.Location[(int)ecsZone]);
                    }
                    if (oldTick >= 0) ++contacts;
                    bool equal = oldTick == newTick && legacyZone == ecsZone && oldAmount == newAmount;
                    if (equal) ++matched;
                    check(equal, $"step {step} x={x} old={oldTick}/{legacyZone}/{oldAmount:R} new={newTick}/{ecsZone}/{newAmount:R}");
                    if (x != 0 || step >= sword.ComboLength) continue;
                    totalOld += oldAmount;
                    totalNew += newAmount;
                    if (deathOld < 0 && totalOld >= 70f) deathOld = oldTick;
                    if (deathNew < 0 && totalNew >= 70f) deathNew = newTick;
                }
                start += data.End;
            }
            Debug.Log($"[CombatReplay] matched={matched} contacts={contacts} hp70={deathOld}/{deathNew} sum={totalOld:R}/{totalNew:R}");
            check(contacts >= sword.ComboLength && deathOld >= 0 && deathOld == deathNew, "Fixed pose lethality");
            foreach (float rating in new[] {0, 10, 30, 45, 122, 240, 351, 500, 600})
                check(math.abs(CombatMath.PhysicalReduction(rating) - Old.DamageResolver.PhysicalDamageReduction(rating)) < 1e-6,
                    "Armor " + rating);
            GuardMatrix(kit,check);
            var choices = server.EntityManager.GetBuffer<RoomLoadout>(query.GetSingletonEntity(), true);
            int compared = 0;
            foreach (var preset in new[] { SliceLoadout.Warrior, SliceLoadout.Archer, SliceLoadout.Greatsword })
            {
                var baked = server.EntityManager.GetComponentData<CombatKitRef>(choices[(int)preset].Prefab);
                compared += GuardEdges(baked,preset,check);
            }
            foreach (var preset in new[] { SliceLoadout.Warrior, SliceLoadout.Archer, SliceLoadout.ShortSword, SliceLoadout.Greatsword })
            {
                var baked = server.EntityManager.GetComponentData<CombatKitRef>(choices[(int)preset].Prefab);
                BladeInterception(baked,preset,false,check);
                if (preset == SliceLoadout.Warrior) BladeInterception(baked,preset,true,check);
            }
            NeutralContacts(check);
            Debug.Log($"[CombatReplay] guard geometry={compared} client neutral=2");
        }

        private static int GuardEdges(CombatKitRef kit, SliceLoadout preset, Action<bool,string> check)
        {
            ref var k = ref kit.Value.Value;
            var shield = GuardShieldPose.Resolve(Vector3.zero, Quaternion.identity);
            var blade = GuardBladePose.Resolve(Vector3.zero, Quaternion.identity, true, preset == SliceLoadout.Greatsword);
            var bow = BowGuardPose.Resolve(Vector3.zero, Quaternion.identity);
            var crossbow = CrossbowGuardPose.Resolve(Vector3.zero, Quaternion.identity);
            int count = 0;
            for (int shape = 0; shape < 3; ++shape)
            {
                if (shape == 0 && !k.HasShield) continue;
                if (shape == 2 && preset == SliceLoadout.Greatsword) continue;
                var guard = new GuardState { Shield = shape == 0, Bow = shape == 2 };
                int hits = 0, misses = 0;
                for (int x = -9; x <= 9; ++x)
                for (int y = -14; y <= 8; ++y)
                {
                    var start = new Vector3(x*.073f, y*.082f, 1.65f);
                    var end = new Vector3(start.x, start.y, -.3f);
                    const float radius = .042f;
                    var hit = new HitCandidate { Start = start, End = end, Radius = radius };
                    bool old = guard.Shield ? shield.TrySweep(start,end,radius,out _) :
                        !guard.Bow ? blade.TrySweep(start,end,radius,out _) :
                        preset == SliceLoadout.Warrior ? crossbow.TrySweep(start,end,radius,out _) :
                        bow.TrySweep(start,end,radius,out _);
                    bool current = CombatTrace.Covered(ref k,hit,guard,out _);
                    if (old != current) check(false, $"Guard {preset} shape={shape} start={start} legacy={old}");
                    if (old) hits++; else misses++;
                    count++;
                }
                check(hits > 0 && misses > 0, "Degenerate guard sample " + preset);
            }
            return count;
        }

        // The attacking tip reaches the raised weapon, well above the only hurt volume.
        private static void BladeInterception(CombatKitRef kit, SliceLoadout preset, bool shield, Action<bool,string> check)
        {
            using var world = new World("Blade interception", WorldFlags.GameServer);
            var em = world.EntityManager;
            var room = em.CreateEntity(typeof(SliceRoom), typeof(NetworkTime), typeof(SliceMetrics), typeof(Dots.PhysicsWorldSingleton));
            var attacker = em.CreateEntity(typeof(Simulate), typeof(LocalTransform), typeof(PlayerIdentity), typeof(CombatKitRef),
                typeof(MeleeContact), typeof(HitCandidate), typeof(WeaponState), typeof(LookAngles), typeof(MoveState),
                typeof(StatBlock), typeof(CueEvent), typeof(ReactionRequest), typeof(StrikeStop), typeof(CommandDataInterpolationDelay));
            var defender = em.CreateEntity(typeof(Simulate), typeof(LocalTransform), typeof(Health), typeof(PlayerIdentity),
                typeof(CombatKitRef), typeof(GuardState), typeof(StatBlock), typeof(DrawState), typeof(AmmoState), typeof(WeaponState),
                typeof(LookAngles), typeof(ComboState), typeof(PlayerCommand), typeof(HitReaction), typeof(RiposteWindow),
                typeof(ActionIntent), typeof(GuardHistory), typeof(HitVolume), typeof(MeleeContact), typeof(CueEvent),
                typeof(ReactionRequest), typeof(MoveImpulse), typeof(DamageEvent), typeof(ParryEvent), typeof(StrikeStop));
            ref var k = ref kit.Value.Value;
            var sample = k.Steps[0].Path[0];
            float3 center = shield ? k.ShieldCenter : k.BladeCenter;
            em.SetComponentData(attacker,kit);
            em.SetComponentData(attacker,LocalTransform.FromPosition(center - sample.B));
            em.SetComponentData(attacker,k.Stats);
            em.SetComponentData(defender,kit);
            em.SetComponentData(defender,LocalTransform.Identity);
            em.SetComponentData(defender,new Health { Value = 100, Max = 100 });
            em.SetComponentData(defender,new WeaponState { Weapon = k.Sword, Unshielded = !shield });
            em.GetBuffer<HitVolume>(defender).Add(new HitVolume { Zone = HitLocation.Feet, Radius = .1f });

            void Update<T>() where T : unmanaged, ISystem => world.GetOrCreateSystem<T>().Update(world.Unmanaged);
            void Input(int frame, bool guard, bool press = false)
            {
                em.SetComponentData(room,new NetworkTime { ServerTick = new NetworkTick((uint)frame), ServerTickFraction = 1 });
                var cmd = new PlayerCommand { Guard = guard };
                if (press) cmd.Attack.Set();
                em.SetComponentData(defender,cmd);
                Update<ActionIntentSystem>();
                Update<ActionGateSystem>();
                Update<WeaponActionSystem>();
                Update<GuardSystem>();
            }
            var collider = Dots.BoxCollider.Create(new Dots.BoxGeometry { Center = math.up(), Size = new float3(.6f,2,.6f),
                Orientation = quaternion.identity }, CollisionMatrix.For(CollisionLayers.Body));
            var physics = new Dots.PhysicsWorld(1,0,0);
            try
            {
                var bodies = physics.Bodies;
                bodies[0] = new Dots.RigidBody { Entity = defender, WorldFromBody = RigidTransform.identity, Collider = collider, Scale = 1 };
                physics.CollisionWorld.BuildBroadphase(ref physics,1f/SliceRoom.Hz,float3.zero);
                em.SetComponentData(room,new Dots.PhysicsWorldSingleton { PhysicsWorld = physics });
                int tick = 1000;
                Input(tick-k.GuardDelay-1,true);
                Input(tick,true);
                em.SetComponentData(attacker,new WeaponState { Weapon = k.Sword, Phase = AttackPhase.Active,
                    Started = new NetworkTick((uint)(tick-sample.Tick)) });
                Update<MeleeSweepSystem>();
                Update<HitResolveSystem>();
                Update<RiposteSystem>();
                Update<HitReactionSystem>();
                var damage = em.GetBuffer<DamageEvent>(defender);
                check(damage.Length == 1 && damage[0].Blocked && damage[0].Amount == 0 &&
                    !em.GetComponentData<WeaponState>(attacker).ConfirmedHit.IsValid, $"Intercept {preset} shield={shield}");
                check(em.GetComponentData<RiposteWindow>(defender).Until.IsValid == !shield, $"Window {preset} shield={shield}");
                if (shield) return;
                Input(++tick,true);
                check(em.GetComponentData<WeaponState>(defender).Swings == 0, $"Holding guard attacked {preset}");
                bool right = preset == SliceLoadout.Greatsword || preset == SliceLoadout.Archer;
                if (right) Input(++tick,false);
                Input(++tick,true,!right);
                Update<RiposteSystem>();
                var reply = em.GetComponentData<WeaponState>(defender);
                check(reply.Step == k.Riposte && reply.Phase == AttackPhase.Windup &&
                    !em.GetComponentData<RiposteWindow>(defender).Until.IsValid, $"Riposte {preset} right={right}");
                bool two = preset == SliceLoadout.Archer || preset == SliceLoadout.ShortSword;
                check(k.Riposte >= 0 && k.Steps.Length-k.Riposte == (two ? 2 : 1), $"Riposte count {preset}");
                if (!two || k.Riposte < 0) return;
                int due = tick+k.Steps[k.Riposte].End+k.RiposteGap;
                Input(due-1,false);
                check(em.GetComponentData<WeaponState>(defender).Swings == 1, $"Early second riposte {preset}");
                Input(due,false);
                reply = em.GetComponentData<WeaponState>(defender);
                check(reply.Swings == 2 && reply.Step == k.Riposte+1, $"Second riposte {preset}");
            }
            finally
            {
                em.SetComponentData(room,default(Dots.PhysicsWorldSingleton));
                physics.Dispose();
                collider.Dispose();
            }
        }

        private static void NeutralContacts(Action<bool,string> check)
        {
            using var world = new World("Attacker prediction",WorldFlags.GameClient);
            var em = world.EntityManager;
            var clock = em.CreateEntity(typeof(SliceRoom), typeof(SliceMetrics), typeof(NetworkTime));
            var tick = new NetworkTick(80);
            em.SetComponentData(clock,new NetworkTime { ServerTick = tick, ServerTickFraction = 1 });
            var actor = em.CreateEntity(typeof(Simulate), typeof(PlayerIdentity), typeof(LocalTransform));
            em.AddBuffer<HitCandidate>(actor);
            em.AddBuffer<CueEvent>(actor);
            // Both the human and the server bot arrive on the client without BotTag.
            for (int i = 0; i < 2; ++i)
            {
                var target = em.CreateEntity(typeof(Health), typeof(PlayerIdentity));
                em.SetComponentData(target, new Health { Value = 50 });
                em.AddBuffer<DamageEvent>(target);
                em.GetBuffer<HitCandidate>(actor).Add(new HitCandidate { Tick = tick, Target = target,
                    Payload = new DamagePayload { Damage = 25, Ranged = i == 1 } });
            }
            world.GetOrCreateSystem<HitResolveSystem>().Update(world.Unmanaged);
            var cues = em.GetBuffer<CueEvent>(actor);
            check(cues.Length == 2, "Two predicted contacts");
            foreach (var cue in cues) check(cue.Type == CueKind.ImpactFlash && cue.Flags == CueFlags.Local,
                "Client predicted blood or block before server acknowledgement");
        }

        // Real server systems, known contact segments. RTT is not an alias for the rewound tick.
        private static void GuardMatrix(CombatKitRef kit, Action<bool,string> check)
        {
            using var world = new World("Guard replay",WorldFlags.GameServer);
            var em = world.EntityManager;
            var tick = new NetworkTick(200);
            var room = em.CreateEntity(typeof(SliceRoom), typeof(SliceMetrics), typeof(NetworkTime));
            em.SetComponentData(room, new NetworkTime { ServerTick = tick, ServerTickFraction = 1 });
            em.AddBuffer<CombatLedger>(room);
            var source = em.CreateEntity(typeof(Simulate),typeof(PlayerIdentity),typeof(LocalTransform));
            em.SetComponentData(source,new PlayerIdentity { Value = 11 });
            em.AddBuffer<HitCandidate>(source);
            em.AddBuffer<CueEvent>(source);
            em.AddBuffer<ReactionRequest>(source);
            em.AddBuffer<ProjectileState>(source);
            var resolve = world.GetOrCreateSystem<HitResolveSystem>();
            var apply = world.GetOrCreateSystem<DamageApplySystem>();
            int cases = 0, blocks = 0;
            for (int kind = 0; kind < 3; ++kind)
            foreach (bool arrow in new[] {false,true})
            foreach (uint delay in new uint[] {0,14})
            {
                var target = em.CreateEntity(typeof(Health),typeof(PlayerIdentity),typeof(CombatKitRef),typeof(GuardState),typeof(StatBlock),typeof(HitReaction));
                if (kind == 1) em.AddComponent<EnemyTag>(target);
                if (kind == 2) em.AddComponent<BotTag>(target);
                em.SetComponentData(target,kit);
                em.SetComponentData(target,new Health { Value = 100, Max = 100 });
                em.SetComponentData(target,new StatBlock { MaxHealth = 100 });
                em.SetComponentData(target,new PlayerIdentity { Value = 20 + kind });
                em.AddBuffer<DamageEvent>(target);
                em.AddBuffer<CueEvent>(target);
                em.AddBuffer<ReactionRequest>(target);
                em.AddBuffer<ApplyStatus>(target);
                var history = em.AddBuffer<GuardHistory>(target);
                history.Resize(SliceRoom.History,NativeArrayOptions.ClearMemory);
                var seen = tick;
                seen.Subtract(delay);
                var onset = tick;
                onset.Subtract((uint)kit.Value.Value.GuardDelay + 9);
                var guard = new GuardState { Raised = onset, Shield = true };
                em.SetComponentData(target,guard);
                history[(int)(seen.TickIndexForValidTick % SliceRoom.History)] = new GuardHistory { Tick = seen, State = guard };
                em.GetBuffer<HitCandidate>(source).Add(new HitCandidate { Target = target, Tick = tick, BodyTick = seen,
                    Start = kit.Value.Value.ShieldCenter + math.forward(), End = kit.Value.Value.ShieldCenter - math.forward(),
                    Zone = HitLocation.Body, Radius = .05f, Payload = new DamagePayload { Damage = 17, Ranged = arrow, Power = kind * 15 } });
                resolve.Update(world.Unmanaged);
                apply.Update(world.Unmanaged);
                var row = em.GetBuffer<CombatLedger>(room)[cases++];
                bool expected = delay == 0 || kind == 0;
                if (row.Blocked)
                {
                    ++blocks;
                    var expectedKind = Old.CombatReactionRules.BlockKind(kind*15,kit.Value.Value.ShieldResist,CombatFlowTuning.Default);
                    var reaction = em.GetBuffer<ReactionRequest>(target)[0];
                    check(reaction.Strength == (byte)expectedKind, $"Block strength {expectedKind}");
                }
                check(row.Tick == tick && row.Target == 20 + kind && row.Zone == HitLocation.Body && row.Blocked == expected &&
                    row.Amount == (expected ? 0f : 17f) && em.GetComponentData<Health>(target).Value == 100 - row.Amount,
                    $"guard kind={kind} arrow={arrow} back={delay} got={row.Blocked}");
            }
            check(!CombatMath.Ready(9,kit.Value.Value.GuardDelay), "Guard raised before windup finished");
            Debug.Log($"[CombatReplay] guard cases={cases} blocks={blocks} delay=0/14 heldAfterReady=9");
        }
    }
}
#endif
