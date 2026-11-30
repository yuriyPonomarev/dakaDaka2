using Emberdelve.Core;
using Emberdelve.Data;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Combat.Tests
{
    /// <summary>
    /// Swept melee damage follows the reference order: (base x combo x impact zone + gear damage) x (1 + power), then x hit
    /// location. The flat gear bonus is not scaled by the combo step or the impact zone.
    /// </summary>
    public sealed class SwingDamageOrderTests
    {
        private static float Resolve(WeaponData weapon, float step, float zone, float flat, float power, float location)
        {
            var intent = new AttackIntent(1, EntityKind.LocalPlayer, weapon, 1f, Vector3.zero, Vector3.forward, 3f, 1, 0f);
            var hit = new HitCandidate(2, Vector3.forward, false);
            return DamageResolver.ResolveSwing(weapon, null, intent, hit, HitLocation.Body, location, null,
                power, flat, step, zone).Amount;
        }

        [Test]
        public void TheFlatBonusJoinsAfterTheComboStepAndTheZone()
        {
            var weapon = ScriptableObject.CreateInstance<WeaponData>();
            try
            {
                weapon.baseDamage = 20f;
                weapon.damageType = DamageType.Physical;
                // (20 x 1.1 x 0.7 + 10) x 1.2 x 1.0 = 30.48; scaling the bonus too would give 30 x 0.77 x 1.2 = 27.72.
                Assert.AreEqual(30.48f, Resolve(weapon, 1.1f, 0.7f, 10f, 1.2f, 1f), 1e-3f);
                // The power and the hit location still multiply the bonus: (20 + 10) x 1.2 x 0.6 = 21.6.
                Assert.AreEqual(21.6f, Resolve(weapon, 1f, 1f, 10f, 1.2f, 0.6f), 1e-3f);
                // A bad bonus claim is 0, as everywhere else.
                Assert.AreEqual(20f * 1.1f * 0.7f, Resolve(weapon, 1.1f, 0.7f, float.NaN, 1f, 1f), 1e-3f);
            }
            finally { Object.DestroyImmediate(weapon); }
        }
    }
}
