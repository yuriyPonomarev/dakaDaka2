using Emberdelve.Components;
using Emberdelve.Stats;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Physics;
using Unity.Transforms;

namespace Emberdelve.Simulation.Player
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [BurstCompile, UpdateInGroup(typeof(MovementStage), OrderFirst = true)]
    public partial struct StatRecalcSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (state.WorldUnmanaged.IsServer())
            {
                foreach (var (kit, output, mods, dirty, statuses, entity) in SystemAPI.Query<RefRO<CombatKitRef>, RefRW<StatBlock>,
                             DynamicBuffer<StatModifier>, DynamicBuffer<StatsDirty>, DynamicBuffer<StatusEffect>>().WithAll<Simulate>().WithEntityAccess())
                {
                    if (dirty.IsEmpty) continue;
                    ref var profile = ref kit.ValueRO.Value.Value;
                    var value = profile.Stats;
                    var movement = profile.DefaultMovement;
                    var gear = default(MovementBonuses);
                    foreach (var m in mods)
                    {
                        value.MaxHealth += m.Health;
                        value.MaxMana += m.Mana;
                        value.Armor += m.Armor;
                        value.Melee += m.Melee;
                        value.Ranged += m.Ranged;
                        value.Flat += m.Flat;
                        value.ArrowFlat += m.ArrowFlat;
                        value.GearPenalty += m.GearPenalty;
                        value.Dexterity += m.Dexterity;
                        value.BlockRecoilReduction += m.BlockRecoilReduction;
                        if (m.Source == StatModifier.PassiveSource) movement = m.Movement;
                        else gear.Add(m.Movement);
                        value.BonusRegen += m.Regen;
                        value.SearchSpeed += m.SearchSpeed;
                    }
                    value.BlockRecoilReduction = math.saturate(value.BlockRecoilReduction);
                    if (value.Dexterity > 0 && value.Dexterity < profile.SpeedsByDexterity.Length)
                    {
                        movement.Add(gear);
                        value.SpeedBonus = movement.Delta(profile.SpeedsByDexterity[value.Dexterity], profile.Ground);
                    }
                    foreach (var effect in statuses)
                    {
                        if (effect.Kind == 1) value.Movement *= effect.Value;
                        if (effect.Kind == 2) { value.Melee *= effect.Value; value.Ranged *= effect.Value; }
                    }
                    value.Movement = math.max(.1f, value.Movement);
                    value.MaxHealth = math.max(1, value.MaxHealth);
                    value.MaxMana = math.max(0, value.MaxMana);
                    if (SystemAPI.HasComponent<BotBrain>(entity) && !mods.IsEmpty)
                    {
                        ref var bot = ref SystemAPI.GetComponentRW<BotBrain>(entity).ValueRW;
                        if (bot.Rival && !bot.Outfitted)
                        {
                            bot.Outfitted = true;
                            // Initial gear belongs to spawn. Resolve its health before any
                            // pending hits, through the same writer as all other healing.
                            var hp = SystemAPI.GetComponent<Health>(entity);
                            if (!hp.Hurt.IsValid && hp.Value > 0)
                                SystemAPI.GetBuffer<DamageEvent>(entity).Insert(0, new DamageEvent {
                                    Healing = true, Amount = value.MaxHealth,
                                    Tick = SystemAPI.GetSingleton<NetworkTime>().ServerTick });
                        }
                    }
                    output.ValueRW = value;
                    dirty.Clear();
                }
            }
            foreach (var (tuning, stats, block) in SystemAPI.Query<RefRO<CharacterTuning>, RefRW<MovementStats>, RefRO<StatBlock>>().WithAll<Simulate>())
            {
                ref var cls = ref tuning.ValueRO.Class.Value;
                var bonus = block.ValueRO.SpeedBonus;
                stats.ValueRW = new MovementStats { Walk = bonus.x == 0 ? cls.moveSpeed : AttributeRules.ClampMoveSpeed(cls.moveSpeed+bonus.x),
                    Sprint = cls.sprintSpeed+bonus.y, Crouch = cls.crouchSpeed+bonus.z };
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [BurstCompile, UpdateInGroup(typeof(MovementStage)), UpdateAfter(typeof(StatRecalcSystem))]
    public partial struct MoveParamsSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var world = SystemAPI.GetSingleton<PhysicsWorldSingleton>();
            foreach (var (cmd, stats, tuning, motion, pose, output, entity) in
                SystemAPI.Query<RefRO<PlayerCommand>, RefRO<MovementStats>, RefRO<CharacterTuning>, RefRO<MoveState>,
                    RefRO<LocalTransform>, RefRW<MoveParams>>().WithAll<Simulate>().WithEntityAccess())
            {
                var input = cmd.ValueRO;
                ref var cls = ref tuning.ValueRO.Class.Value;
                bool low = motion.ValueRO.Crouched;
                if (input.Crouch.IsSet)
                {
                    float3 feet = pose.ValueRO.Position;
                    if (!low || !world.CheckCapsule(feet + math.up() * (cls.crouchHeight - .3f),
                            feet + math.up() * (cls.standHeight - .32f), .31f,
                            new CollisionFilter { BelongsTo = (uint)CollisionLayers.Body, CollidesWith = (uint)CollisionLayers.World }))
                        low = !low;
                }
                var weapon = SystemAPI.GetComponent<WeaponState>(entity);
                var block = SystemAPI.GetComponent<StatBlock>(entity);
                float factor = block.Movement;
                if (weapon.Weapon != 0)
                {
                    ref var kit = ref SystemAPI.GetComponent<CombatKitRef>(entity).Value.Value;
                    float held = weapon.Weapon == kit.Bow ? kit.BowMove : weapon.Unshielded ? kit.UnshieldedMove : kit.SwordMove;
                    factor *= math.clamp(held-block.GearPenalty,.5f,1f);
                    var reaction = SystemAPI.GetComponent<HitReaction>(entity);
                    if (reaction.Kind == 1) factor *= kit.BlockMove;
                    if (reaction.Kind == 2) factor *= kit.DeflectMove;
                    if (SystemAPI.GetComponent<GuardState>(entity).Raised.IsValid) factor *= kit.GuardMove;
                    else if (SystemAPI.GetComponent<DrawState>(entity).Start.IsValid) factor *= kit.DrawMove;
                    else if (SystemAPI.GetComponent<AmmoState>(entity).ReloadEnd.IsValid) factor *= kit.ReloadMove;
                    if (weapon.Phase != AttackPhase.Idle)
                    {
                        var scale = kit.Steps[weapon.Step].Movement;
                        factor *= weapon.Phase == AttackPhase.Windup ? scale.x : weapon.Phase == AttackPhase.Active ? scale.y : scale.z;
                    }
                }
                if (SystemAPI.GetComponent<Health>(entity).Value <= 0 ||
                    SystemAPI.GetComponent<HitReaction>(entity).Kind >= 3) { factor = 0; input.Jump = default; }
                float2 axes = input.Move;
                float speed = low ? stats.ValueRO.Crouch : input.Sprint ? stats.ValueRO.Sprint : stats.ValueRO.Walk;
                float3 local = math.lengthsq(axes) > .01f ? math.normalizesafe(new float3(axes.x, 0, axes.y)) : default;
                output.ValueRW = new MoveParams
                {
                    Speed = speed * factor * MovementModifierRules.BackwardFactor(axes.x, axes.y),
                    Direction = math.rotate(quaternion.RotateY(math.radians(input.Aim.x)), local),
                    Jump = input.Jump.IsSet && !low, Crouch = low
                };
            }
            foreach (var (steer, stats, block, reaction, output) in SystemAPI.Query<RefRO<Steering>, RefRO<MovementStats>, RefRO<StatBlock>, RefRO<HitReaction>, RefRW<MoveParams>>()
                         .WithAll<Simulate>())
                output.ValueRW = new MoveParams { Direction = steer.ValueRO.Direction, PassTarget = steer.ValueRO.PassTarget, Speed = reaction.ValueRO.Kind == 3 ? 0 : (steer.ValueRO.Speed > 0 ? steer.ValueRO.Speed : stats.ValueRO.Walk) * block.ValueRO.Movement };

            // Select a baked shape before the physics world is built. Include interpolated ghosts:
            // a dead remote actor must also be passable to the locally predicted motor.
            foreach (var (tuning, shape, motion, move, dead, simulated) in
                SystemAPI.Query<RefRO<CharacterTuning>, RefRW<PhysicsCollider>, RefRO<MoveState>, RefRW<MoveParams>,
                    EnabledRefRO<Dead>, EnabledRefRO<Simulate>>().WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
            {
                if (dead.ValueRO) move.ValueRW = default;
                bool low = simulated.ValueRO ? move.ValueRO.Crouch : motion.ValueRO.Crouched;
                shape.ValueRW.Value = dead.ValueRO ? tuning.ValueRO.Fallen :
                    low ? tuning.ValueRO.Crouching : tuning.ValueRO.Standing;
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation | WorldSystemFilterFlags.ClientSimulation)]
    [BurstCompile, UpdateInGroup(typeof(AimStage))]
    public partial struct LookSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            foreach (var (cmd, angles, pose) in SystemAPI.Query<RefRO<PlayerCommand>, RefRW<LookAngles>, RefRW<LocalTransform>>()
                         .WithAll<Simulate>())
            {
                angles.ValueRW.Degrees = cmd.ValueRO.Aim;
                pose.ValueRW.Rotation = quaternion.RotateY(math.radians(cmd.ValueRO.Aim.x));
            }
        }
    }
}
