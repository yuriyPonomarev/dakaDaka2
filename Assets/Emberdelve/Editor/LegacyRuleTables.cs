#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Emberdelve.Components;
using Emberdelve.Data;

namespace Emberdelve.EditorTools
{
    internal sealed partial class LegacyTableImporter
    {
        private static T[] EnumValues<T>() where T : Enum => (T[])Enum.GetValues(typeof(T));

        private void Status(ref StatusRuleBlob d, StatusKind s)
        {
            Value(ref d.Kind, (int)s);
            Value(ref d.DamageOverTime, StatusKinds.IsDamageOverTime(s));
        }

        private void Slot(ref EquipmentRuleBlob d, EquipmentSlot s)
        {
            Value(ref d.Slot, (int)s);
            Value(ref d.Set, EquipmentSlots.SetOf(s));
            Value(ref d.Main, EquipmentSlots.IsMainHand(s));
            Value(ref d.Offhand, EquipmentSlots.IsOffHand(s));
            Value(ref d.Ring, EquipmentSlots.IsRing(s));
            Rows(ref d.Candidates, EquipmentSlots.CandidatesFor(s).Select(x => (int)x).ToArray(), Scalar);
        }

        private void Route(ref AffixRouteBlob d, AffixStatKey s)
        {
            if (!AffixStatKeys.TryGetRoute(s, out var route) ||
                !AffixStatKeys.TryPrototypeBand(s, out float min, out float max, out float step))
                throw new InvalidDataException("Unknown affix " + s);
            Value(ref d.Key, (int)s);
            Value(ref d.Kind, (int)route.Kind);
            Value(ref d.Attribute, (int)route.Attribute);
            Value(ref d.Stat, (int)route.SkillStat);
            Value(ref d.Channel, (int)route.WeaponDamageChannel);
            Value(ref d.Integral, AffixStatKeys.IsIntegralKey(s));
            StringValue(ref d.Name, AffixStatKeys.Key(s));
            Value(ref d.Min, min);
            Value(ref d.Max, max);
            Value(ref d.Step, step);
        }

        private void Rarity(ref RarityRuleBlob d, AffixRarity s)
        {
            if (!AffixRarities.TryExpectedAffixCount(s, out int count))
                throw new InvalidDataException("Unknown rarity " + s);
            Value(ref d.Rarity, (int)s);
            Value(ref d.Ordinal, AffixRarities.Ordinal(s));
            Value(ref d.AffixCount, count);
            Value(ref d.Rolls, AffixRarities.RollsAffixes(s));
            StringValue(ref d.Name, AffixRarities.Name(s));
        }
    }
}
#endif
