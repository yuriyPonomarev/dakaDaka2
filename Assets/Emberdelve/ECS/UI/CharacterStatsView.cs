#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using Emberdelve.Components;

namespace Emberdelve.UI
{
    /// <summary>Reads the current actor in the authored scene previews.</summary>
    public sealed class CharacterStatsView : CharacterStatRows
    {
        public CharacterStatsView(Transform parent, float width) : base(parent, width) { }

        private IInspectionStats _rig;

        /// <summary>Re-points the pane at the rig the run is playing. Reads only; touches no item or pool state.</summary>
        public void Configure(IInspectionStats rig)
        {
            _rig = rig;
        }

        public void Build()
        {
            _building = true;
            _sectionCursor = 0;
            _rowCursor = 0;
            _y = 0f;
            Populate();
            _building = false;
        }

        /// <summary>Re-labels the lines that already exist from the live rig. Safe to call every frame.</summary>
        public void Refresh()
        {
            if (RowCount == 0 && SectionLineCount == 0)
            {
                Build();
                return;
            }

            _building = false;
            _sectionCursor = 0;
            _rowCursor = 0;
            _y = 0f;
            Populate();
        }

        /// <summary>
        /// The one line sequence. Build and Refresh run the same calls in the same order, which is what
        /// keeps a reopened or re-refreshed pane from ever holding two lines for the same number.
        /// </summary>
        private void Populate()
        {
            var stats = _rig is Object owner && !owner ? default : _rig?.ReadStats() ?? default;
            Scores(stats.Attributes, stats.Ready);
            Details(stats.HasHealth ? Pool(stats.Health, stats.MaxHealth, stats.HealthRegen) : "-",
                stats.HasMana ? Pool(stats.Mana, stats.MaxMana, stats.ManaRegen) : "-",
                stats.Ready ? DescribeGuard(stats) : "nothing held", stats.Ready ? DescribeArmor(stats.Armor) : "-",
                stats.HasSpeed ? stats.Speed.ToString("0.00") + " m/s" : "-",
                stats.Ready ? DescribeWeapon(stats) : "-", stats.Ready ? DescribeSkillPower(stats.Power) : "-",
                stats.Ready ? stats.Interaction.ToString("0.##") + "x" : "-");
        }

        private static string DescribeWeapon(in InspectionStats stats)
        {
            if (stats.Weapon == null) return "nothing in hand";
            float reference = stats.Damage * Mathf.Max(0f, stats.Outgoing);
            return $"{ShortName(stats.Weapon)}\n{stats.Damage:0.#} -> {reference:0.#} before armour";
        }

        private static string DescribeGuard(in InspectionStats stats)
        {
            if (!stats.CanBlock) return "no block with the kit in hand";
            string text = "blocks " + Mathf.RoundToInt(stats.Reduction * 100f) + "% within "
                          + Mathf.RoundToInt(stats.Arc) + " degrees";
            return stats.Shield ? text + "   shield" : text;
        }
    }
}
#endif
