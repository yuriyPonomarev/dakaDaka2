using System.Linq;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Tests.Visual
{
    /// <summary>
    /// A body's bow or crossbow stays in its bow hand through the guard and every block (owner, 6 Dec 2026: "ПОЧЕМУ РУКИ НЕ НА
    /// ОРУЖИИ?"): the weapon sits where the ready stance holds it in the left hand's own frame. Before the fix the guard and the
    /// blocks put it at the reference's unkeyed weapon-bone offset, 12 cm (bow) and 5.5 cm (crossbow) off the wrist.
    /// </summary>
    public sealed class RangedHoldTests
    {
        private const float Dt = 1f / 30f;

        private static WeaponData Find(bool crossbow) => AssetDatabase.FindAssets("t:WeaponData")
            .Select(g => AssetDatabase.LoadAssetAtPath<WeaponData>(AssetDatabase.GUIDToAssetPath(g)))
            .FirstOrDefault(w => crossbow ? BodyRangedMotion.IsCrossbow(w) : BodyRangedMotion.IsBow(w));

        private static Vector3 InHand(in BodyRangedMotion.Pose p) =>
            Quaternion.Inverse(Quaternion.LookRotation(p.LeftFingers, p.LeftPalm)) * (p.Weapon - p.LeftHand);

        [TestCase(false)]
        [TestCase(true)]
        public void WeaponStaysInTheBowHandThroughGuardAndBlocks(bool crossbow)
        {
            WeaponData weapon = Find(crossbow);
            Assert.That(weapon, Is.Not.Null, crossbow ? "crossbow" : "bow");
            var tracker = new BodyRangedMotion.Tracker();
            BodyRangedMotion.Pose ready = default;
            for (int f = 0; f < 30; f++) ready = BodyRangedMotion.Step(tracker, weapon, false, 0f, false, 0f, crossbow, false, default, Dt);
            Vector3 hold = InHand(ready);
            float worst = 0f; string at = "";
            void Check(in BodyRangedMotion.Pose p, string where)
            {
                float off = (InHand(p) - hold).magnitude;
                if (off > worst) { worst = off; at = where; }
            }
            for (int f = 0; f < 45; f++) Check(BodyRangedMotion.Step(tracker, weapon, false, 0f, false, 0f, crossbow, true, default, Dt), "guard " + f);
            var tuning = new CombatFlowTuning();
            foreach (CombatReactionKind kind in new[] { CombatReactionKind.BlockWeak, CombatReactionKind.BlockMid, CombatReactionKind.BlockHeavy })
            {
                float length = CombatReactionRules.BlockSeconds(kind, tuning);
                for (float t = 0f; t < length; t += Dt)
                    Check(BodyRangedMotion.Step(tracker, weapon, false, 0f, false, 0f, crossbow, true, new CombatReactionState(kind, length - t, length), Dt), kind + " " + t.ToString("0.00"));
            }
            for (int f = 0; f < 20; f++) Check(BodyRangedMotion.Step(tracker, weapon, false, 0f, false, 0f, crossbow, false, default, Dt), "lower " + f);
            Assert.That(worst, Is.LessThan(.005f), "weapon off its ready hold by " + (worst * 100f).ToString("0.0") + " cm at " + at);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FullDrawOnlyPlaysReleaseForAConfirmedShotWhenSimulationSuppliesTheOutcome(bool shot)
        {
            var bow = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Emberdelve/Data/Weapon_HollowBow.asset");
            Assert.That(bow, Is.Not.Null);
            var tracker = new BodyRangedMotion.Tracker();
            for (int i = 0; i < 30; i++)
                BodyRangedMotion.Step(tracker, bow, true, 1f, false, 0f, false, false, default, Dt, bowShot: false);
            Assert.That(tracker.State, Is.EqualTo("draw"));

            // Opening a menu can end the draw on the very frame that pauses the clock.
            for (int i = 0; i <= 30; i++)
            {
                float elapsed = Mathf.Max(0, i - 1) * Dt;
                BodyRangedMotion.Step(tracker, bow, false, 0f, false, 0f, false, false, default, i == 0 ? 0f : Dt,
                    bowShot: shot && elapsed < bow.releaseRecoverySeconds);
                bool releasing = shot && elapsed < BodyRangedMotion.BowReleaseSeconds;
                Assert.That(tracker.State, Is.EqualTo(releasing ? "release" : "ready"), $"frame {i}");
            }
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void ReleasedStringWristStaysBelowTheEyesAsItPassesTheFace(int hz)
        {
            WeaponData bow = Find(false);
            Assert.That(bow, Is.Not.Null);
            var tracker = new BodyRangedMotion.Tracker();
            float dt = 1f / hz;
            for (int i = 0; i < hz; i++)
                BodyRangedMotion.Step(tracker, bow, true, 1f, false, 0f, false, false, default, dt);
            for (int i = 0; i < hz / 10; i++)
            {
                var pose = BodyRangedMotion.Step(tracker, bow, false, 0f, false, 0f, false, false, default, dt);
                Assert.That(tracker.State, Is.EqualTo("release"));
                // Before arm IK, rotate about the arrow line as the shared presenter does.
                // Keep room for the knuckles above the wrist during the first tenth of a second.
                var turn = Quaternion.LookRotation(pose.Ahead, pose.Up);
                var axis = pose.Weapon + turn * new Vector3(.024f, .015f, 0f);
                var cant = Quaternion.AngleAxis(RemoteWeaponPresentation.AimBowCant * BodyRangedMotion.BowRaised(pose), pose.Ahead);
                var wrist = axis + cant * (pose.RightHand - axis);
                Assert.That(wrist.y, Is.LessThan(-.09f), $"release sample {i} at {hz} Hz");
            }
        }

        private static Vector3 InWeapon(in BodyRangedMotion.Pose p, Vector3 point) =>
            Quaternion.Inverse(Quaternion.LookRotation(p.Ahead, p.Up)) * (point - p.Weapon);

        /// <summary>
        /// Through a crossbow reload (owner, 6 Dec 2026: "ПОЧЕМУ РУКИ НЕ НА ОРУЖИИ?": both hands off the crossbow at 1.2-2.0 s) the
        /// left hand keeps one hold on the stock and, from the regrip to the raise, one under the prod; while the string is drawn the
        /// right fist stays on the goat's-foot lever's handle, whose claw rides the string.
        /// </summary>
        [Test]
        public void CrossbowReloadKeepsBothHandsOnTheCrossbowAndItsLever()
        {
            WeaponData weapon = Find(true);
            Assert.That(weapon, Is.Not.Null, "crossbow");
            var tracker = new BodyRangedMotion.Tracker();
            for (int f = 0; f < 30; f++) BodyRangedMotion.Step(tracker, weapon, false, 0f, false, 0f, true, false, default, Dt);
            Vector3? stock = null, prod = null;
            float stockOff = 0f, prodOff = 0f, worstLever = 0f; string stockAt = "", prodAt = "", leverAt = "";
            int lever = 0;
            void Check(in BodyRangedMotion.Pose p, float t)
            {
                Vector3 left = InWeapon(p, p.LeftHand);
                if (t >= .2f && t < 1.0f)
                {
                    stock ??= left;
                    float off = (left - stock.Value).magnitude;
                    if (off > stockOff) { stockOff = off; stockAt = t.ToString("0.00"); }
                }
                else if (t >= 1.23f && t < 3.15f)
                {
                    prod ??= left;
                    float off = (left - prod.Value).magnitude;
                    if (off > prodOff) { prodOff = off; prodAt = t.ToString("0.00"); }
                }
                if (t >= 1.25f && t < 2.35f)
                {
                    lever++;
                    Vector3 palm = InWeapon(p, p.RightHand + p.RightFingers.normalized * .08f);
                    float off = Mathf.Abs((palm - CrossbowGoatsFoot.Claw(BodyRangedMotion.CrossbowReloadPull(t))).magnitude - CrossbowGoatsFoot.Length);
                    if (off > worstLever) { worstLever = off; leverAt = t.ToString("0.00"); }
                }
            }
            float length = BodyRangedMotion.CrossbowReloadEvent;
            for (float s = 0f; s < length; s += Dt)
            {
                var p = BodyRangedMotion.Step(tracker, weapon, false, 0f, true, s / length, false, false, default, Dt);
                Check(p, tracker.CrossbowReloadSeconds);
            }
            for (float s = 0f; s < BodyRangedMotion.CrossbowReloadTailSeconds; s += Dt)
            {
                var p = BodyRangedMotion.Step(tracker, weapon, false, 0f, false, 0f, true, false, default, Dt);
                Check(p, tracker.CrossbowReloadSeconds);
            }
            Assert.That(stock.HasValue && prod.HasValue && lever > 20, "reload clock not reported");
            Assert.That(stockOff, Is.LessThan(.01f), "left hand slid " + (stockOff * 100f).ToString("0.0") + " cm along the stock at " + stockAt);
            Assert.That(prodOff, Is.LessThan(.01f), "left hand slid " + (prodOff * 100f).ToString("0.0") + " cm under the prod at " + prodAt);
            Assert.That(Mathf.Abs(prod.Value.z), Is.LessThan(.03f), "left hand " + (prod.Value.z * 100f).ToString("0.0") + " cm from the prod along the crossbow");
            Assert.That(worstLever, Is.LessThan(CrossbowGoatsFoot.GripHalf), "right fist off the lever's handle by " + (worstLever * 100f).ToString("0.0") + " cm at " + leverAt);
        }
    }
}
