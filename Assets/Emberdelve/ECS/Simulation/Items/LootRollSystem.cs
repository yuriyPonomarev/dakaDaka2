using Emberdelve.Components;
using Unity.Collections;
using Unity.Entities;

namespace Emberdelve.Simulation.Items
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(ItemStage), OrderFirst = true), UpdateBefore(typeof(ItemIdentitySystem))]
    public partial struct LootRollSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<ItemRecipes>();

        public void OnUpdate(ref SystemState state)
        {
            ref var book = ref SystemAPI.GetSingleton<ItemRecipes>().Book.Value;
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (roll, grants, entity) in SystemAPI.Query<RefRO<LootRoll>, DynamicBuffer<LootGrant>>().WithEntityAccess())
            {
                Roll(ref book, roll.ValueRO.Table, roll.ValueRO.Seed, grants);
                ecb.RemoveComponent<LootRoll>(entity);
            }
            if (!ecb.IsEmpty) ecb.Playback(state.EntityManager);
        }

        // Same independent SplitMix64 forks, bounded integer rejection and 53-bit tickets as DeterministicRng.
        private struct Stream
        {
            private const ulong Step = 0x9E3779B97F4A7C15UL;
            private ulong state;
            internal Stream(ulong seed, ulong channel) =>
                state = Mix(unchecked(Mix(seed ^ Step) + channel + Step));
            private static ulong Mix(ulong x)
            {
                unchecked
                {
                    x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
                    x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
                    return x ^ (x >> 31);
                }
            }
            private ulong Bits() => Mix(unchecked(state += Step));
            internal double Fraction() => (Bits() >> 11) * (1.0 / 9007199254740992.0);
            internal int Next(int count)
            {
                if (count <= 1) return 0;
                ulong bound = (uint)count, threshold = unchecked(0UL - bound) % bound;
                ulong bits;
                do { bits = Bits(); } while (bits < threshold);
                return (int)(bits % bound);
            }
        }

        public static void Roll(ref ItemBook book, int index, ulong seed, DynamicBuffer<LootGrant> output)
        {
            ref var table = ref book.Tables[index];
            var shape = new Stream(seed, 1);
            var affix = new Stream(seed, 2);
            var tier = new Stream(seed, 4);
            var copies = new NativeArray<int>(table.Entries.Length, Allocator.Temp);
            for (int roll = table.First ? -1 : 0; roll < table.Rolls; ++roll)
            {
                int pick = 0;
                if (roll >= 0)
                {
                    int total = 0;
                    for (int i = 0; i < copies.Length; i++)
                        if (copies[i] < table.Entries[i].Copies) total += table.Entries[i].Weight;
                    if (total == 0) break;
                    int ticket = shape.Next(total + table.Empty);
                    for (; pick < copies.Length; ++pick)
                        if (copies[pick] < table.Entries[pick].Copies && (ticket -= table.Entries[pick].Weight) < 0) break;
                    if (pick == copies.Length) continue;
                }
                copies[pick]++;
                ref var entry = ref table.Entries[pick];
                int left = entry.Min + shape.Next(entry.Max - entry.Min + 1);
                while (left > 0)
                {
                    var grant = new LootGrant { Stack = entry.Stack };
                    grant.Stack.Count = entry.Gear ? 1 : System.Math.Min(left, entry.Stack.Limit);
                    left -= grant.Stack.Count;
                    if (entry.Gear)
                    {
                        if (table.Weight > 0)
                        {
                            int ticket = tier.Next(table.Weight);
                            for (int r = 0; r < table.Ladder.Length; ++r)
                                if ((ticket -= table.Ladder[r]) < 0) { grant.Stack.Rarity = r; break; }
                        }
                        Properties(ref entry.Properties, table.Counts[grant.Stack.Rarity], ref affix, ref grant);
                    }
                    grant.Stack.SearchTicks = book.Search[grant.Stack.Rarity];
                    output.Add(grant);
                }
            }
            copies.Dispose();
        }

        private static void Properties(ref BlobArray<DropProperty> pool, int count, ref Stream stream, ref LootGrant grant)
        {
            ulong used = 0;
            for (int draw = 0; draw < count; ++draw)
            {
                double total = 0;
                for (int i = 0; i < pool.Length; ++i)
                    if ((used & (1UL << i)) == 0) total += pool[i].Weight;
                double ticket = stream.Fraction() * total, sum = 0;
                int pick = -1;
                for (int i = 0; i < pool.Length; ++i)
                {
                    if ((used & (1UL << i)) != 0) continue;
                    pick = i;
                    if ((sum += pool[i].Weight) > ticket) break;
                }
                used |= 1UL << pick;
                var prop = pool[pick];
                long point = prop.Points <= int.MaxValue ? stream.Next((int)prop.Points)
                    : System.Math.Min(prop.Points - 1, (long)(stream.Fraction() * prop.Points));
                grant.Properties.Add(new ItemAffix { Property = prop.Id, Stat = prop.Stat,
                    Value = (float)(prop.Min + point * prop.Step) });
            }
        }
    }
}
