using System;
using Emberdelve.Data;
using Emberdelve.Stats;

namespace Emberdelve.Components
{
    public readonly struct CharacterDetails
    {
        public readonly AttributeScores Scores;
        public readonly float Health, MaxHealth, Mana, MaxMana, Armor;
        public readonly bool HasScores, HasMana;

        public CharacterDetails(AttributeScores scores, float health, float maxHealth, float mana,
            float maxMana, float armor, bool hasScores = true, bool hasMana = true)
        {
            Scores = scores;
            Health = health;
            MaxHealth = maxHealth;
            Mana = mana;
            MaxMana = maxMana;
            Armor = armor;
            HasScores = hasScores;
            HasMana = hasMana;
        }
    }

    /// <summary>Cosmetic identifiers only. No inventory, slot mutation or stat calculation.</summary>
    public interface IArmorSource
    {
        string WornItemId(EquipmentSlot slot);
    }

    public interface ICharacterPortrait : IDisposable
    {
        void SetVisible(bool visible);
        void SetAppearance(string head, string chest, string legs, string hands, string feet, string back);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        void Refresh(IArmorSource source);
#endif
    }
}
