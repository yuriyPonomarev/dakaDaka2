using Unity.Entities;

namespace Emberdelve.Components
{
    public struct EquipmentRuleBlob
    {
        public int Slot, Set;
        public bool Main, Offhand, Ring;
        public BlobArray<int> Candidates;
    }

    public struct StatusRuleBlob
    {
        public int Kind;
        public bool DamageOverTime;
    }

    public struct AffixRouteBlob
    {
        public int Key, Kind, Attribute, Stat, Channel;
        public BlobString Name;
        public float Min, Max, Step;
        public bool Integral;
    }

    public struct RarityRuleBlob
    {
        public int Rarity, Ordinal, AffixCount;
        public bool Rolls;
        public BlobString Name;
    }
}
