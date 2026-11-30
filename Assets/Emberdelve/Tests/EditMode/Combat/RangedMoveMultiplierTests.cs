using Emberdelve.Combat;
using Emberdelve.Data;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Combat.Tests
{
    /// <summary>A ranged weapon slows its wielder while drawn and while reloading, by its own data; the shipped bow follows the reference.</summary>
    public sealed class RangedMoveMultiplierTests
    {
        [Test]
        public void DrawAndReloadSlowTheWielderByTheWeaponsData()
        {
            var bow = ScriptableObject.CreateInstance<WeaponData>();
            try
            {
                bow.kind = WeaponKind.Ranged;
                bow.drawMoveMultiplier = 0.65f;
                bow.reloadMoveMultiplier = 0.5f;
                Assert.AreEqual(0.65f, RangedCombat.MoveMultiplier(bow, true, false), 1e-6f);
                Assert.AreEqual(0.5f, RangedCombat.MoveMultiplier(bow, false, true), 1e-6f);
                Assert.AreEqual(1f, RangedCombat.MoveMultiplier(bow, false, false), 1e-6f);
                bow.reloadMoveMultiplier = float.NaN;
                Assert.AreEqual(1f, RangedCombat.MoveMultiplier(bow, false, true), "bad data never stops the wielder");
                Assert.AreEqual(1f, RangedCombat.MoveMultiplier(null, true, true));
            }
            finally { Object.DestroyImmediate(bow); }
        }

        [Test]
        public void ShippedBowAndCrossbowUseTheReferenceModifiers()
        {
            var bow = UnityEditor.AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_HollowBow.asset");
            var crossbow = UnityEditor.AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_EmberCrossbow.asset");
            Assert.NotNull(bow); Assert.NotNull(crossbow);
            Assert.AreEqual(0.65f, bow.drawMoveMultiplier, 1e-6f);
            Assert.AreEqual(0.5f, bow.reloadMoveMultiplier, 1e-6f);
            Assert.AreEqual(0.97f, bow.releaseRecoverySeconds, 1e-6f);
            Assert.AreEqual(0.5f, crossbow.reloadMoveMultiplier, 1e-6f);
        }
    }
}
