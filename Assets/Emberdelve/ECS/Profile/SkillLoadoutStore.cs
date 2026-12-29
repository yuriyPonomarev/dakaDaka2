using System.Collections.Generic;
using UnityEngine;
using Emberdelve.Data;
using Emberdelve.Items;

namespace Emberdelve.Skills
{
    /// <summary>
    /// The player's chosen skill kit per class: two active and two passive slots, remembered between sessions and applied to the class
    /// that goes into a raid. The pool a class may choose from is its own kit plus the universal options.
    /// A saved choice that no longer resolves (a skill was removed) falls back to the class default, slot by slot.
    /// </summary>
    public static class SkillLoadoutStore
    {
        public const int ActiveSlots = SkillSockets.Active;
        public const int PassiveSlots = SkillSockets.Passive;
        private const string KeyPrefix = "emberdelve.kit.";

        public static List<ISkillCard> Pool(IClassCard cls, SkillSlot slot) =>
            cls == null ? new List<ISkillCard>() : new List<ISkillCard>(cls.Options(slot));

        /// <summary>The chosen kit (saved, or the class default). Always returns exactly two actives and two passives when the class declares them.</summary>
        public static void Get(IProfileClass cls, out ISkillCard[] actives, out ISkillCard[] passives)
        {
            actives = Resolve(cls, SkillSlot.Active, ActiveSlots);
            passives = Resolve(cls, SkillSlot.Passive, PassiveSlots);
        }

        public static uint RaidKit(IProfileClass cls)
        {
            if (cls?.HasAmmoConfiguration != true) return 0;
            Get(cls,out var active,out var passive);
            var spells = Pool(cls,SkillSlot.Active);
            var perks = Pool(cls,SkillSlot.Passive);
            return Net.Rules.SkillNetLimits.PackKit(spells.IndexOf(active[0]),spells.IndexOf(active[1]),
                perks.IndexOf(passive[0]),perks.IndexOf(passive[1]));
        }

        public static void Save(IClassCard cls, ISkillCard[] actives, ISkillCard[] passives)
        {
            if (cls == null) return;
            try
            {
                PlayerPrefs.SetString(Key(cls, SkillSlot.Active), Join(actives));
                PlayerPrefs.SetString(Key(cls, SkillSlot.Passive), Join(passives));
                PlayerPrefs.Save();
            }
            catch (System.Exception e) { Debug.LogWarning("[Emberdelve][Kit] could not save the skill kit: " + e.Message); }
        }

        public static void Reset(IClassCard cls)
        {
            if (cls == null) return;
            try
            {
                PlayerPrefs.DeleteKey(Key(cls, SkillSlot.Active));
                PlayerPrefs.DeleteKey(Key(cls, SkillSlot.Passive));
            }
            catch (System.Exception) { }
        }

        /// <summary>
        /// The class to take into a raid: the asset itself when the chosen kit is the shipped one, otherwise a runtime copy of it whose kit
        /// is the chosen skills. The asset on disk is never touched. Everything downstream reads the kit from the class it is given.
        /// </summary>
        public static IProfileClass Apply(IProfileClass cls)
        {
            if (cls == null) return null;
            Get(cls, out ISkillCard[] actives, out ISkillCard[] passives);
            if (Same(actives, cls.activeSkills) && Same(passives, cls.passiveSkills)) return cls;
            return cls.WithSkills(actives, passives);
        }

        /// <summary>The kit as a short wire/save string: "active,active;passive,passive" (skill ids).</summary>
        public static string KitString(ISkillCard[] actives, ISkillCard[] passives) => Join(actives) + ";" + Join(passives);

        /// <summary>The kit a class currently carries, as a <see cref="KitString(ISkillCard[],ISkillCard[])"/>.</summary>
        public static string KitString(IProfileClass cls) => cls == null ? "" : KitString(cls.activeSkills, cls.passiveSkills);

        /// <summary>The kit this player saved for a class id (what the lobby screen chose), or empty when nothing was chosen. Used by the online connection.</summary>
        public static string SavedKitString(string classId)
        {
            if (string.IsNullOrEmpty(classId)) return "";
            try
            {
                string actives = PlayerPrefs.GetString(KeyPrefix + classId + ".active", string.Empty);
                string passives = PlayerPrefs.GetString(KeyPrefix + classId + ".passive", string.Empty);
                return actives.Length == 0 && passives.Length == 0 ? "" : actives + ";" + passives;
            }
            catch (System.Exception) { return ""; }
        }

        /// <summary>
        /// The class with a requested kit applied, validated against what this class may take (its own skills plus the universal pool). Ids that do not
        /// resolve, belong to the wrong slot type or repeat fall back to the class default for that slot. A runtime copy is returned only when the result
        /// differs from the shipped kit. Safe to call with an untrusted string: nothing in it is used except as an id lookup.
        /// </summary>
        public static IProfileClass ApplyKit(IProfileClass cls, string kit)
        {
            if (cls == null) return null;
            string[] halves = (kit ?? "").Split(';');
            ISkillCard[] actives = ResolveIds(cls, SkillSlot.Active, ActiveSlots, halves.Length > 0 ? halves[0] : "");
            ISkillCard[] passives = ResolveIds(cls, SkillSlot.Passive, PassiveSlots, halves.Length > 1 ? halves[1] : "");
            if (Same(actives, cls.activeSkills) && Same(passives, cls.passiveSkills)) return cls;
            return cls.WithSkills(actives, passives);
        }

        private static ISkillCard[] ResolveIds(IProfileClass cls, SkillSlot slot, int count, string idList)
        {
            ISkillCard[] defaults = slot == SkillSlot.Active ? cls?.activeSkills : cls?.passiveSkills;
            string[] ids = string.IsNullOrEmpty(idList) ? new string[0] : idList.Split(',');
            List<ISkillCard> pool = Pool(cls, slot);
            var result = new ISkillCard[count];
            for (int i = 0; i < count; i++)
            {
                ISkillCard pick = null;
                if (i < ids.Length && !string.IsNullOrEmpty(ids[i])) pick = pool.Find(s => s.skillId == ids[i]);
                if (pick == null && defaults != null && i < defaults.Length) pick = defaults[i];
                result[i] = pick;
            }
            for (int i = 0; i < count; i++)
                for (int j = i + 1; j < count; j++)
                    if (result[i] != null && result[i] == result[j])
                        result[j] = defaults != null && j < defaults.Length && defaults[j] != result[i] ? defaults[j] : null;
            return result;
        }

        private static ISkillCard[] Resolve(IProfileClass cls, SkillSlot slot, int count)
        {
            string saved = null;
            try { if (cls != null) saved = PlayerPrefs.GetString(Key(cls, slot), string.Empty); } catch (System.Exception) { }
            return ResolveIds(cls, slot, count, saved);
        }

        private static bool Same(ISkillCard[] a, ISkillCard[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static string Join(ISkillCard[] skills)
        {
            var ids = new string[skills != null ? skills.Length : 0];
            for (int i = 0; i < ids.Length; i++) ids[i] = skills[i] != null ? skills[i].skillId : string.Empty;
            return string.Join(",", ids);
        }

        private static string Key(IClassCard cls, SkillSlot slot) => KeyPrefix + cls.classId + (slot == SkillSlot.Active ? ".active" : ".passive");
    }
}
