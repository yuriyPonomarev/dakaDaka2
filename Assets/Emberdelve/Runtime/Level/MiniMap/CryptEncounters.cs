using System.Collections.Generic;

namespace DakaDaka.CryptDemo
{
    // One deterministic plan for both the authority's posts and every peer's loot.
    public sealed class CryptEncounters
    {
        public enum Kind { None, Archer, Mage, Widow, Axeman, Bell }
        readonly int _entry, _vault, _refuge, _ambush, _heavy;
        readonly int[] _roll;
        public int Refuge => _refuge;
        public int Ambush => _ambush;
        public CryptEncounters(MiniMapPlan plan, MiniMapModuleData[] rooms)
        {
            _entry = plan.startCell;
            _vault = plan.exitCell;
            var order = new List<int>();
            var rng = new System.Random(plan.seed ^ 0x6C51);
            _roll = new int[rooms.Length];
            for (int i = 0; i < rooms.Length; i++)
            {
                _roll[i] = rng.Next(6);
                if (i != _entry && i != _vault) order.Add(i);
            }
            for (int i = order.Count - 1; i > 0; i--)
            { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            _refuge = order[0];
            order.RemoveAt(0);
            int corner = order.FindIndex(i => rooms[i].moduleId == "Prison" || rooms[i].moduleId == "Library" || rooms[i].moduleId == "Torture");
            _ambush = order[System.Math.Max(0, corner)];
            order.Remove(_ambush);
            _heavy = order[0];
        }

        public bool IsGuarded(int c) => c == _vault || c == _ambush || c == _heavy;
        public int ChestLimit(int c) => c == _vault ? 4 : c == _entry || c == _refuge ? 2 : 3;
        public int TreasureBonus(int c) => c == _vault ? 300 : IsGuarded(c) ? 70 : c == _refuge || c == _entry ? -200 : 0;

        public Kind Post(int c, int ordinal)
        {
            if (c == _refuge || c == _entry) return Kind.None;
            if (c == _vault) return ordinal == 1 ? Kind.Axeman : Kind.None;
            if (ordinal == 3) return Kind.Bell;
            if (ordinal == 1)
            {
                if (c == _heavy) return Kind.Axeman;
                return c == _ambush || _roll[c] == 0 ? Kind.Widow : Kind.None;
            }
            if (ordinal != 2) return Kind.None;
            return _roll[c] % 2 == 0 ? Kind.Archer : Kind.Mage;
        }
    }
}
