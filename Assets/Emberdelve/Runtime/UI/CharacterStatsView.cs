#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Player;
using Emberdelve.Stats;

namespace Emberdelve.UI
{
    /// <summary>Reads the current actor in the authored scene previews.</summary>
    public sealed class CharacterStatsView : CharacterStatRows
    {
        public CharacterStatsView(Transform parent, float width) : base(parent, width) { }

        private PlayerRig _rig;

        /// <summary>Re-points the pane at the rig the run is playing. Reads only; touches no item or pool state.</summary>
        public void Configure(PlayerRig rig)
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
            EffectiveStatsSnapshot snapshot = _rig != null ? _rig.EffectiveStats : default;
            bool ready = snapshot.AttributesReady;
            Scores(snapshot.Attributes, ready);
            Details(ready ? Pool(_rig.Health) : "-", ready ? Pool(_rig.Mana) : "-",
                ready ? DescribeGuard(_rig.Defense) : "nothing held", ready ? DescribeArmor(_rig.GetArmorRating()) : "-",
                ready && _rig.Movement != null ? _rig.Movement.ResolveWalkSpeed().ToString("0.00") + " m/s" : "-",
                ready ? DescribeWeapon() : "-", ready ? DescribeSkillPower(snapshot.AbilityEffectScale) : "-",
                ready ? snapshot.InteractionSpeedFactor.ToString("0.##") + "x" : "-");
        }

        private string DescribeWeapon()
        {
            WeaponData weapon = _rig.Loadout != null ? _rig.Loadout.ActiveWeapon : null;
            if (weapon == null) return "nothing in hand";

            // The two numbers the authority combines before any target defence: the weapon asset's own
            // base damage, and the single outgoing multiplier it reads from this rig (attribute factor,
            // passive/gear factor and any temporary buff - each exactly once).
            float outgoing = Mathf.Max(0f, _rig.GetOutgoingDamageMultiplier(weapon));
            float reference = weapon.baseDamage * outgoing;

            return $"{ShortName(weapon.displayName)}\n{weapon.baseDamage:0.#} -> {reference:0.#} before armour";
        }

        private static string Pool(HealthComponent health)
        {
            return health == null ? "-" : Pool(health.CurrentHealth, health.MaxHealth, health.RegenPerSecond);
        }

        private static string Pool(ManaComponent mana)
        {
            return mana == null ? "-" : Pool(mana.CurrentMana, mana.MaxMana, mana.RegenPerSecond);
        }

        private static string DescribeGuard(DefenseProfile defense)
        {
            if (!defense.CanBlock) return "no block with the kit in hand";

            string text = "blocks " + Mathf.RoundToInt(defense.BlockReduction * 100f) + "% within "
                          + Mathf.RoundToInt(defense.BlockArcDegrees) + " degrees";

            return defense.HasShield ? text + "   shield" : text;
        }
    }
}
#endif
