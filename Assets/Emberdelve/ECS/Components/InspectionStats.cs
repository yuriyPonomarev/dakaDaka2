using Emberdelve.Stats;

namespace Emberdelve.Components
{
    // One coherent panel refresh, including the temporary modifiers on the held weapon.
    public readonly struct InspectionStats
    {
        public readonly AttributeSnapshot Attributes;
        public readonly bool Ready, HasHealth, HasMana, HasSpeed, CanBlock, Shield;
        public readonly float Health, MaxHealth, HealthRegen, Mana, MaxMana, ManaRegen;
        public readonly float Armor, Speed, Reduction, Arc, Power, Interaction, Damage, Outgoing;
        public readonly string Weapon;

        public InspectionStats(AttributeSnapshot attributes, (float value, float max, float regen)? health,
            (float value, float max, float regen)? mana, float armor, float? speed,
            bool canBlock, bool shield, float reduction, float arc, float power, float interaction,
            string weapon, float damage, float outgoing)
        {
            Ready = true;
            Attributes = attributes;
            HasHealth = health.HasValue;
            (Health, MaxHealth, HealthRegen) = health.GetValueOrDefault();
            HasMana = mana.HasValue;
            (Mana, MaxMana, ManaRegen) = mana.GetValueOrDefault();
            Armor = armor;
            HasSpeed = speed.HasValue;
            Speed = speed.GetValueOrDefault();
            CanBlock = canBlock;
            Shield = shield;
            Reduction = reduction;
            Arc = arc;
            Power = power;
            Interaction = interaction;
            Weapon = weapon;
            Damage = damage;
            Outgoing = outgoing;
        }
    }

    public interface IInspectionStats
    {
        InspectionStats ReadStats();
    }
}
