using Unity.Burst;
using Emberdelve.Components;
using Emberdelve.Core;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

namespace Emberdelve.Simulation.Player
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(DamageStage), OrderFirst = true)]
    [BurstCompile]
    public partial struct VitalsRegenSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var now = SystemAPI.GetSingleton<NetworkTime>().ServerTick;
            foreach (var (health, mana, kit, stats, spend, damage) in SystemAPI.Query<RefRO<Health>, RefRW<Mana>,
                         RefRO<CombatKitRef>, RefRO<StatBlock>, DynamicBuffer<SpendMana>, DynamicBuffer<DamageEvent>>())
            {
                ref var k = ref kit.ValueRO.Value.Value;
                ref var m = ref mana.ValueRW;
                if (!m.Spent.IsValid && m.Value == m.Max) m.Value = stats.ValueRO.MaxMana;
                m.Max = stats.ValueRO.MaxMana;
                foreach (var cost in spend) { m.Value -= cost.Value; m.Spent = now; }
                spend.Clear();
                m.Value = math.clamp(m.Value, 0, m.Max);
                ref readonly var hp = ref health.ValueRO;
                if (hp.Value <= 0) continue;
                if (!m.Spent.IsValid || now.TicksSince(m.Spent) >= k.ManaDelay)
                    m.Value = math.min(m.Max, m.Value + math.max(0, k.ManaRegen + stats.ValueRO.BonusRegen) / SliceRoom.Hz);
                if (hp.Value < hp.Max && k.Regen > 0 && damage.IsEmpty &&
                    (!hp.Hurt.IsValid || now.TicksSince(hp.Hurt) >= k.RegenDelay))
                    damage.Add(new DamageEvent { Tick = now, Healing = true, Amount = k.Regen / SliceRoom.Hz });
            }
        }
    }
}
