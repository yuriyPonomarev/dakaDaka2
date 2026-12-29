using Unity.Burst;
using Emberdelve.Components;
using Emberdelve.Core;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using Emberdelve.Rules;
using Unity.Physics;

namespace Emberdelve.Simulation.Combat
{
    internal static class CombatClock
    {
        public static NetworkTick After(NetworkTick tick, int duration)
        {
            tick.Add((uint)math.max(0, duration));
            return tick;
        }
        public static bool Waiting(NetworkTick now, NetworkTick end) => end.IsValid && end.IsNewerThan(now);
        public static quaternion Rotation(float2 aim) => quaternion.EulerZXY(math.radians(new float3(aim.y, aim.x, 0)));
        public static bool Fresh(in NetworkTime time, bool server) => server || time.IsFirstTimeFullyPredictingTick;
        public static CueEvent Cue(CueKind kind, NetworkTick tick, int id, float3 point) =>
            new CueEvent { Type = kind, Tick = tick, Source = id, Point = point, Strength = .8f, Pitch = 1 };
    }

    // Blob pointers are local, while the actual weapon and set are restored by NetCode.
    // Rebind after each rollback, including interpolated players for the presentation pass.
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(CommandStage), OrderFirst = true)]
    [BurstCompile]
    public partial struct EquippedProfileSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            foreach (var (weapon, gear, kit, options) in SystemAPI.Query<RefRO<WeaponState>, RefRO<ActiveWeapon>,
                         RefRW<CombatKitRef>, DynamicBuffer<EquippableKit>>())
            {
                if (!gear.ValueRO.Equipped) continue;
                if (EquippableKit.TryFind(options, weapon.ValueRO.Weapon, out var match) && kit.ValueRO.Value != match.Value)
                    kit.ValueRW.Value = match.Value;
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(StrikeStage), OrderFirst = true)]
    [BurstCompile]
    public partial struct ActionIntentSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.GetSingleton<NetworkTime>().IsPartialTick) return;
            foreach (var (cmd, queue, actor) in SystemAPI.Query<RefRO<PlayerCommand>, DynamicBuffer<ActionIntent>>().WithAll<Simulate>().WithEntityAccess())
            {
                ref readonly var input = ref cmd.ValueRO;
                queue.Clear();
                if (input.BeltWeapon != 0)
                {
                    // A missing or stowed torch must never fire the bow still in the active set.
                    // Only the server knows which physical instance is equipped.
                    bool ready = state.WorldUnmanaged.IsServer()
                        ? SystemAPI.HasComponent<EquipmentRevision>(actor) &&
                          SystemAPI.GetComponent<EquipmentRevision>(actor).BeltWeapon == input.BeltWeapon
                        : SystemAPI.HasComponent<CombatKitRef>(actor) &&
                          SystemAPI.GetComponent<CombatKitRef>(actor).Value.Value.VisualPreset == SliceLoadout.Torch;
                    queue.Add(ready ? new ActionIntent { Press = input.Attack.IsSet, Held = input.AttackHeld,
                        Release = input.Release.IsSet, Skill = input.FirstSkill.IsSet ? 1 : input.SecondSkill.IsSet ? 2 : 0 } : default);
                    continue;
                }
                bool swap = input.Swap.IsSet;
                if ((input.WeaponOne.IsSet || input.WeaponTwo.IsSet) && SystemAPI.HasComponent<WeaponState>(actor))
                {
                    // Resolve the requested slot on the simulation tick, never against a lagging HUD.
                    ref var kit = ref SystemAPI.GetComponent<CombatKitRef>(actor).Value.Value;
                    var hands = SystemAPI.GetComponent<WeaponState>(actor);
                    bool equipped = SystemAPI.HasComponent<ActiveWeapon>(actor) && SystemAPI.GetComponent<ActiveWeapon>(actor).Equipped;
                    swap = input.WeaponOne.IsSet != (equipped ? hands.Set == 0 : kit.IsPrimary(hands.Weapon));
                }
                queue.Add(new ActionIntent { Press = input.Attack.IsSet, Held = input.AttackHeld && !input.Guard, Release = input.Release.IsSet,
                    Block = input.Guard, Reload = input.Reload.IsSet, Swap = swap, CancelDraw = input.CancelDraw,
                    Offhand = input.Offhand.IsSet, Skill = input.FirstSkill.IsSet ? 1 : input.SecondSkill.IsSet ? 2 : 0 });
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(StrikeStage)), UpdateAfter(typeof(ActionIntentSystem))]
    [BurstCompile]
    public partial struct ActionGateSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick) return;
            foreach (var (requests, hp, reaction, entity) in SystemAPI.Query<DynamicBuffer<ActionIntent>, RefRO<Health>,
                         RefRO<HitReaction>>().WithAll<Simulate>().WithEntityAccess())
            {
                if (requests.IsEmpty) continue;
                if (hp.ValueRO.Value <= 0 || (reaction.ValueRO.Kind > 1 &&
                    CombatClock.Waiting(time.ServerTick, reaction.ValueRO.Until)))
                {
                    requests.Clear();
                    continue;
                }
                ref var input = ref requests.ElementAt(0);
                if (SystemAPI.HasComponent<UtilityAppearance>(entity))
                {
                    var use = SystemAPI.GetComponent<UtilityAppearance>(entity);
                    if (use.Start.IsValid)
                    {
                        // Only changing hands can interrupt a bandage here.
                        input = new ActionIntent { CancelDraw = true, Swap = use.Interruptible && input.Swap,
                            Offhand = use.Interruptible && input.Offhand };
                    }
                }
                if (SystemAPI.HasComponent<WeaponState>(entity))
                {
                    var weapon = SystemAPI.GetComponent<WeaponState>(entity);
                    bool occupied = weapon.Phase != AttackPhase.Idle;
                    var draw = SystemAPI.GetComponent<DrawState>(entity);
                    if (draw.PreparedSkill != 0 && (input.Swap || input.Offhand || input.Reload))
                        input.CancelDraw = true;
                    if (occupied || (draw.Start.IsValid && !input.CancelDraw) ||
                        SystemAPI.GetComponent<AmmoState>(entity).ReloadEnd.IsValid)
                    {
                        input.Swap = input.Offhand = false;
                        input.Skill = 0;
                    }
                    if (occupied || SystemAPI.GetComponent<AmmoState>(entity).ReloadEnd.IsValid) input.Block = false;
                    var riposte = SystemAPI.GetComponent<RiposteWindow>(entity);
                    bool canCounter = !occupied && CombatClock.Waiting(time.ServerTick, riposte.Until) &&
                        (!hp.ValueRO.Hurt.IsValid || riposte.Granted.IsNewerThan(hp.ValueRO.Hurt));
                    if (canCounter)
                    {
                        ref var k = ref SystemAPI.GetComponent<CombatKitRef>(entity).Value.Value;
                        canCounter = k.Riposte >= 0 && weapon.Weapon == k.Sword && (!k.HasShield || weapon.Unshielded);
                    }
                    if (reaction.ValueRO.Kind == 1 && CombatClock.Waiting(time.ServerTick, reaction.ValueRO.Until)
                        && !canCounter) input.Press = input.Held = false;
                    // A fresh right press or a left press while guarding answers the
                    // parry. Merely keeping the guard raised never starts an attack.
                    if (input.Block && canCounter && (input.Press || !SystemAPI.GetComponent<GuardState>(entity).Raised.IsValid))
                    {
                        input.Block = false;
                        input.Press = true;
                    }
                }
                if (input.Block) input.Press = input.Held = input.Reload = input.Swap = input.Offhand = false;
                if (input.Swap || input.Offhand || input.Block) input.Skill = 0;
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(StrikeStage)), UpdateAfter(typeof(ActionGateSystem))]
    [BurstCompile]
    public partial struct WeaponActionSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick) return;
            bool server = state.WorldUnmanaged.IsServer();
            var now = time.ServerTick;
            foreach (var (input, weapon, combo, kit, stops, cues, entity) in SystemAPI.Query<DynamicBuffer<ActionIntent>,
                         RefRW<WeaponState>, RefRW<ComboState>, RefRW<CombatKitRef>, DynamicBuffer<StrikeStop>,
                         DynamicBuffer<CueEvent>>().WithAll<Simulate>().WithEntityAccess())
            {
                ref var w = ref weapon.ValueRW;
                if (!server && time.IsFirstTimeFullyPredictingTick)
                {
                    ref var window = ref SystemAPI.GetComponentRW<SwingWindow>(entity).ValueRW;
                    if (window.Observe(in w))
                    {
                        // A loopback host can send the start faster than the owner's next
                        // full prediction. Discard the previous hit list once. The snapshot
                        // already contains the swing cue, so there is no local echo here.
                        SystemAPI.GetBuffer<MeleeContact>(entity).Clear();
                        ref var received = ref SystemAPI.GetSingletonRW<SliceMetrics>().ValueRW;
                        received.Swings++;
                        received.SnapshotSwings++;
                    }
                }
                ref var chain = ref combo.ValueRW;
                ref var k = ref kit.ValueRO.Value.Value;
                if (!stops.IsEmpty)
                {
                    if (w.Started.IsValid && !stops[0].Tick.IsNewerThan(now) && !w.Started.IsNewerThan(stops[0].Tick))
                        w.Stopped = stops[0].Tick;
                    stops.Clear();
                }
                if (input.IsEmpty || w.Weapon == 0)
                {
                    w.Phase = AttackPhase.Idle;
                    chain = default;
                    continue;
                }
                var cmd = input[0];
                if (cmd.Swap || cmd.Offhand)
                {
                    var gear = SystemAPI.HasComponent<ActiveWeapon>(entity) ? SystemAPI.GetComponent<ActiveWeapon>(entity) : default;
                    if (cmd.Swap && gear.Equipped)
                    {
                        int target = w.Set == 0 ? 1 : 0;
                        uint id = gear.WeaponAt(target);
                        if (id == 0 || !SystemAPI.HasBuffer<EquippableKit>(entity) ||
                            !EquippableKit.TryFind(SystemAPI.GetBufferLookup<EquippableKit>(true)[entity], id, out var selected)) continue;
                        w.Set = target;
                        w.Weapon = id;
                        w.Step = 0;
                        w.Stopped = default;
                        w.Unshielded = !gear.ShieldAt(target);
                        kit.ValueRW.Value = selected.Value;
                    }
                    else if (cmd.Swap) w.Weapon = w.Weapon == k.Bow ? k.Sword : k.Bow;
                    else if (k.HasShield && (!gear.Equipped || gear.ShieldAt(w.Set))) w.Unshielded = !w.Unshielded;
                    chain = default;
                    SystemAPI.SetComponent(entity, default(RiposteWindow));
                    input.ElementAt(0) = default;
                    continue;
                }
                if (w.Weapon != k.Sword) continue;
                var hurt = SystemAPI.GetComponent<Health>(entity).Hurt;
                bool follow = k.Riposte >= 0 && chain.Next > k.Riposte;
                if (follow && hurt.IsValid && !w.Started.IsNewerThan(hurt))
                {
                    follow = false;
                    chain = default;
                }
                if (w.Phase != AttackPhase.Idle)
                {
                    ref var step = ref k.Steps[w.Step];
                    int age = now.TicksSince(w.Started);
                    if (w.Stopped.IsValid)
                    {
                        w.Phase = now.TicksSince(w.Stopped) < step.Recoil ? AttackPhase.Recoil : AttackPhase.Idle;
                        follow = false;
                        chain = default;
                    }
                    else
                    {
                        int end = step.End + (follow ? k.RiposteGap : 0);
                        w.Phase = age < step.Windup ? AttackPhase.Windup : age <= step.ActiveEnd ? AttackPhase.Active :
                            age < end ? AttackPhase.Recovery : AttackPhase.Idle;
                        if (cmd.Press && age >= step.End - SliceRoom.Hz / 5 && chain.Next > 0) chain.Queued = now;
                    }
                }
                if (w.Phase != AttackPhase.Idle) continue;
                if (!follow && (cmd.Block || !CombatClock.Waiting(now, chain.Until))) chain = default;
                // The authored second riposte strike follows the first after its gap.
                // Ordinary combos still need held input or a queued press.
                if (!follow && !cmd.Press && !cmd.Held && !chain.Queued.IsValid) continue;
                var grant = SystemAPI.GetComponent<RiposteWindow>(entity);
                bool counter = cmd.Press && k.Riposte >= 0 && (!k.HasShield || w.Unshielded) && CombatClock.Waiting(now, grant.Until)
                    && (!hurt.IsValid || grant.Granted.IsNewerThan(hurt));
                w.Step = counter ? k.Riposte : chain.Next;
                w.Phase = AttackPhase.Windup;
                w.Started = now;
                w.Stopped = default;
                w.Swings++;
                int last = w.Step >= k.ComboLength ? k.Steps.Length : k.ComboLength;
                chain = w.Step + 1 < last ? new ComboState
                    { Next = w.Step + 1, Until = CombatClock.After(now, k.Steps[w.Step].ChainEnd) } : default;
                ref var metrics = ref SystemAPI.GetSingletonRW<SliceMetrics>().ValueRW;
                if (!CombatClock.Fresh(time, server)) { metrics.Replayed++; continue; }
                if (!server)
                    SystemAPI.SetComponent(entity, new SwingWindow { Open = true, Ordinal = w.Swings });
                SystemAPI.GetBuffer<MeleeContact>(entity).Clear();
                metrics.Swings++;
                cues.Add(CombatClock.Cue(CueKind.Swing, now, SystemAPI.GetComponent<PlayerIdentity>(entity).Value,
                    SystemAPI.GetComponent<LocalTransform>(entity).Position + math.up()));
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(StrikeStage)), UpdateAfter(typeof(WeaponActionSystem))]
    [BurstCompile]
    public partial struct GuardSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var time = SystemAPI.GetSingleton<NetworkTime>();
            if (time.IsPartialTick) return;
            bool server = state.WorldUnmanaged.IsServer();
            foreach (var (intents, guard, history, pose, entity) in SystemAPI.Query<DynamicBuffer<ActionIntent>, RefRW<GuardState>,
                         DynamicBuffer<GuardHistory>, RefRO<LocalTransform>>().WithAll<Simulate>().WithEntityAccess())
            {
                ref var g = ref guard.ValueRW;
                bool raised = !intents.IsEmpty && intents[0].Block;
                if (SystemAPI.HasComponent<WeaponState>(entity))
                {
                    var w = SystemAPI.GetComponent<WeaponState>(entity);
                    ref var k = ref SystemAPI.GetComponent<CombatKitRef>(entity).Value.Value;
                    g.Bow = w.Weapon == k.Bow;
                    g.Shield = k.HasShield && !g.Bow && !w.Unshielded;
                    raised &= g.Bow ? k.RangedGuard : g.Shield || k.BladeGuard;
                    g.Aim = SystemAPI.GetComponent<LookAngles>(entity).Degrees;
                    raised &= w.Phase == AttackPhase.Idle;
                }
                else
                {
                    var f = pose.ValueRO.Forward();
                    g.Aim = new float2(math.degrees(math.atan2(f.x, f.z)), 0);
                    intents.Clear();
                }
                if (!raised) g.Raised = default;
                else if (!g.Raised.IsValid) g.Raised = time.ServerTick;
                if (!server) continue;
                if (history.Length != SliceRoom.History) history.Resize(SliceRoom.History, NativeArrayOptions.ClearMemory);
                int slot = (int)(time.ServerTick.TickIndexForValidTick % SliceRoom.History);
                history.ElementAt(slot) = new GuardHistory
                {
                    Tick = time.ServerTick, State = g,
                    Crouched = SystemAPI.HasComponent<MoveState>(entity) && SystemAPI.GetComponent<MoveState>(entity).Crouched
                };
            }
        }
    }

    [UpdateInGroup(typeof(ContactStage)), UpdateAfter(typeof(HitResolveSystem))]
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [BurstCompile]
    public partial struct RiposteSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var now = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            foreach (var (window, parries, kit, entity) in SystemAPI.Query<RefRW<RiposteWindow>, DynamicBuffer<ParryEvent>,
                         RefRO<CombatKitRef>>().WithAll<Simulate>().WithEntityAccess())
            {
                if (!CombatClock.Waiting(now, window.ValueRO.Until) ||
                    (SystemAPI.HasComponent<WeaponState>(entity) && SystemAPI.GetComponent<WeaponState>(entity).Started == now))
                    window.ValueRW = default;
                foreach (var evt in parries)
                    window.ValueRW = evt.Cancel ? default : new RiposteWindow { Granted = evt.Tick,
                        Until = CombatClock.After(evt.Tick, kit.ValueRO.Value.Value.RiposteTicks) };
                var hurt = SystemAPI.GetComponent<Health>(entity).Hurt;
                if (hurt.IsValid && window.ValueRO.Granted.IsValid && !window.ValueRO.Granted.IsNewerThan(hurt))
                    window.ValueRW = default;
                parries.Clear();
            }
        }
    }
}
