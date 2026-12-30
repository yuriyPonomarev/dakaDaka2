using System.Collections.Generic;
using UnityEngine;

namespace Emberdelve.Data
{
    /// <summary>
    /// Skills any class may slot in the lobby kit screen, on top of the skills its own kit ships with. A skill that reuses an existing
    /// effect kind is just a SkillData asset listed here: nothing in the runtime knows about individual skills.
    /// </summary>
    [CreateAssetMenu(menuName = "Emberdelve/08 Skill Pool", fileName = "SkillPool")]
    public sealed class SkillPool : ScriptableObject
    {
        public const int ActiveSlots = SkillSockets.Active;
        public const int PassiveSlots = SkillSockets.Passive;
        public const string ResourcePath = "Emberdelve/SkillPool";

        public SkillData[] universalActives = new SkillData[0];
        public SkillData[] universalPassives = new SkillData[0];

        private static SkillPool _cached;

        /// <summary>Every skill of this slot type the class can pick: its own kit first, then the universal pool, without repeats.</summary>
        public static List<SkillData> Options(CharacterClassData cls, SkillSlot slot)
        {
            var result = new List<SkillData>();
            void Add(SkillData skill)
            {
                if (skill != null && skill.slot == slot && !result.Contains(skill)) result.Add(skill);
            }
            SkillData[] own = cls != null ? (slot == SkillSlot.Active ? cls.activeSkills : cls.passiveSkills) : null;
            if (own != null) for (int i = 0; i < own.Length; i++) Add(own[i]);
            SkillPool pool = Load();
            SkillData[] extra = pool != null ? (slot == SkillSlot.Active ? pool.universalActives : pool.universalPassives) : null;
            if (extra != null) for (int i = 0; i < extra.Length; i++) Add(extra[i]);
            return result;
        }

        public static SkillPool Load()
        {
            if (_cached == null) _cached = Resources.Load<SkillPool>(ResourcePath);
            return _cached;
        }
    }
}
