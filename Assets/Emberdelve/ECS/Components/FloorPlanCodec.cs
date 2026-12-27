using Emberdelve.Rules;
using Unity.Collections;
using Unity.Entities;

namespace Emberdelve.Components
{
    public static class FloorPlanCodec
    {
        public static uint Mix(uint hash, uint word) => unchecked((hash ^ word) * 16777619u);

        public static uint Fingerprint(in FloorPlanMessage message)
        {
            uint h = Mix(message.Layout,message.Content);
            h = Mix(h,(uint)message.Floor);
            h = Mix(h,(uint)message.Passage);
            h = Mix(h,(uint)message.SeamCount);
            h = Mix(Mix(h,(uint)message.Fill0),(uint)(message.Fill0 >> 32));
            h = Mix(Mix(h,(uint)message.Fill1),(uint)(message.Fill1 >> 32));
            return Mix(Mix(h,(uint)message.Fill2),(uint)(message.Fill2 >> 32));
        }

        public static bool Matches(in FloorPlanMessage plan, in FloorReadyRequest ack) =>
            ack.Version == SliceRoom.Protocol && ack.Floor == plan.Floor && ack.Seed == plan.Seed &&
            ack.Fingerprint == Fingerprint(plan);

        private static ModuleRule[] Read(ref FloorSpec floor)
        {
            var rules = new ModuleRule[floor.Modules.Length];
            for (int i = 0; i < rules.Length; ++i) rules[i] = floor.Modules[i];
            return rules;
        }

        public static bool Create(ref FloorDefinitions definitions, in FloorSeed seed, out BlobAssetReference<FloorPlan> result)
        {
            result = default;
            if (seed.Floor < 1 || seed.Floor > definitions.Floors.Length || (uint)seed.Mode > 3) return false;
            ref var floor = ref definitions.Floors[seed.Floor-1];
            var rules = Read(ref floor);
            if (!FloorLayoutRules.TryPlan(seed.Seed,rules,floor.Mini,out var layout) ||
                !FloorLayoutRules.ValidCells(rules,floor.Mini,layout.Cells)) return false;
            var cells = layout.Cells;
            var message = new FloorPlanMessage
            {
                Version = SliceRoom.Protocol, Floor = seed.Floor, Seed = seed.Seed, Mode = seed.Mode,
                Catalog = floor.CatalogHash, Content = floor.ContentHash, Passage = layout.Passage,
                Layout = FloorLayoutRules.LayoutHash(seed.Seed,floor.CatalogHash,seed.Mode,cells),
                SeamCount = layout.Seams.Count,
                C0 = cells[0].Pack(), C1 = cells[1].Pack(), C2 = cells[2].Pack(),
                C3 = cells[3].Pack(), C4 = cells[4].Pack(), C5 = cells[5].Pack(),
                C6 = cells[6].Pack(), C7 = cells[7].Pack(), C8 = cells[8].Pack()
            };
            for (int i = 0; i < layout.Seams.Count; ++i)
            {
                ulong value = (ulong)layout.Seams[i].Fill << (2*(i%32));
                if (i < 32) message.Fill0 |= value;
                else if (i < 64) message.Fill1 |= value;
                else message.Fill2 |= value;
            }
            result = Build(message,layout);
            return true;
        }

        private static bool Padding(ulong value, int count) =>
            count <= 0 ? value == 0 : count >= 32 || (value >> (count*2)) == 0;

        public static bool Decode(ref FloorDefinitions definitions, in FloorPlanMessage message, out BlobAssetReference<FloorPlan> result)
        {
            result = default;
            if (message.Version != SliceRoom.Protocol || message.Floor < 1 || message.Floor > definitions.Floors.Length ||
                (uint)message.Mode > 3 || (uint)message.SeamCount > 72 ||
                !Padding(message.Fill0,message.SeamCount) || !Padding(message.Fill1,message.SeamCount-32) ||
                !Padding(message.Fill2,message.SeamCount-64)) return false;
            ref var floor = ref definitions.Floors[message.Floor-1];
            if (message.Catalog != floor.CatalogHash || message.Content != floor.ContentHash) return false;
            var modules = Read(ref floor);
            var layout = new FloorLayout { Passage = message.Passage };
            var packed = new[] { message.C0,message.C1,message.C2,message.C3,message.C4,message.C5,message.C6,message.C7,message.C8 };
            for (int c = 0; c < 9; c++) layout.Cells[c] = FloorCell.Unpack(packed[c]);
            if (FloorLayoutRules.LayoutHash(message.Seed,message.Catalog,message.Mode,layout.Cells) != message.Layout ||
                !FloorLayoutRules.ValidCells(modules,floor.Mini,layout.Cells)) return false;
            if (floor.Mini)
            {
                var fills = new SeamFill[message.SeamCount];
                for (int i = 0; i < fills.Length; ++i)
                {
                    ulong bits = i < 32 ? message.Fill0 : i < 64 ? message.Fill1 : message.Fill2;
                    fills[i] = (SeamFill)((bits >> (2*(i%32))) & 3);
                }
                if (!FloorLayoutRules.RestoreSeams(modules,layout,fills)) return false;
            }
            else if (message.SeamCount != 0 || message.Passage != -1) return false;
            result = Build(message,layout);
            return true;
        }

        private static BlobAssetReference<FloorPlan> Build(in FloorPlanMessage message, FloorLayout layout)
        {
            using var builder = new BlobBuilder(Allocator.Temp);
            ref var plan = ref builder.ConstructRoot<FloorPlan>();
            plan.Message = message;
            var cells = builder.Allocate(ref plan.Cells,layout.Cells.Length);
            for (int i = 0; i < cells.Length; ++i) cells[i] = layout.Cells[i];
            var seams = builder.Allocate(ref plan.Seams,layout.Seams.Count);
            for (int i = 0; i < seams.Length; ++i) seams[i] = layout.Seams[i];
            return builder.CreateBlobAssetReference<FloorPlan>(Allocator.Persistent);
        }
    }
}
