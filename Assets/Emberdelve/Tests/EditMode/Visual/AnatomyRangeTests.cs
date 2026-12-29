using System.Collections.Generic;
using System.Linq;
using Emberdelve.Data;
using Emberdelve.EditorTools;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Tests.Visual
{
    /// <summary>
    /// The skeleton rules hold for the bodies the game poses itself (owner, 6 Dec 2026: joint ranges and no weapon or limb
    /// through the body apply to every animation): other players' and bots' bodies with each melee weapon through ready, guard,
    /// the combo, the riposte and the reactions, and the first-person arms through each weapon's patterns
    /// (<see cref="EmberdelveAnatomyAudit"/>, <see cref="HumanJointRanges"/>, <see cref="EmberdelveBodyContacts"/>).
    /// </summary>
    public sealed class AnatomyRangeTests
    {
        private static CharacterClassData Class(string name) => AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_" + name + ".asset");

        /// <summary>Most a hand may turn against its upper arm in 1/60 s (degrees): a fast cut or the reference's quickest grab stays under it.</summary>
        public const float HandTurnLimit = 60f;

        /// <summary>
        /// Most a hand's turning speed in the body's space may change from one 1/60 s to the next (degrees per 1/60 s, per 1/60 s).
        /// A cut speeds up over several frames; the riposte's whole arm jumping and coming back (owner, 6 Dec 2026) was over 150.
        /// </summary>
        public const float HandJerkLimit = 45f;

        /// <summary>
        /// No hand flips from one end of the forearm's turn to the other (owner, 6 Dec 2026: the Warrior's sword jerked at the end
        /// of the thrust; the hand turned 161 degrees in one frame at 0.90 s and back at 1.00 s), and no hand or arm jumps and
        /// comes back (the riposte's elbow at 0.60 s; the great sword's second hand rolling over its handle at 0.80 s of the
        /// second slash): each body with every melee, bow and crossbow weapon through the whole audit script.
        /// </summary>
        [Test]
        public void BodiesTurnTheirHandsWithoutFlips()
        {
            var faults = new List<string>();
            var report = new List<string>();
            foreach (string name in new[] { "Warrior", "Archer" })
            {
                CharacterClassData data = Class(name);
                Assert.That(data != null && data.characterVisual != null, name + " body");
                foreach (WeaponData weapon in EmberdelveAnatomyAudit.Melee().Concat(EmberdelveAnatomyAudit.Ranged()))
                {
                    EmberdelveAnatomyAudit.Subject s = EmberdelveAnatomyAudit.AuditBody(data.characterVisual, "Class_" + name, weapon, meshes: false);
                    Assert.That(s.Frames, Is.GreaterThan(100), s.Name + " was posed");
                    for (int side = 0; side < 2; side++)
                    {
                        string line = s.Name + (side == 0 ? ": right" : ": left") + " hand " + s.HandTurn[side].ToString("0") + " deg at " + s.HandTurnAt[side]
                            + ", speed change " + s.HandJerk[side].ToString("0") + " at " + s.HandJerkAt[side];
                        report.Add(line);
                        if (s.HandTurn[side] > HandTurnLimit || s.HandJerk[side] > HandJerkLimit) faults.Add(line);
                    }
                }
            }
            UnityEngine.Debug.Log("[HandTurn] fastest hand turn per 1/60 s and largest change of its speed:\n" + string.Join("\n", report));
            Assert.That(faults, Is.Empty, string.Join("\n", faults));
        }

        [Test]
        public void BodiesKeepEveryJointInRangeWithEveryMeleeWeapon()
        {
            var faults = new List<string>();
            foreach (string name in new[] { "Warrior", "Archer" })
            {
                CharacterClassData data = Class(name);
                Assert.That(data != null && data.characterVisual != null, name + " body");
                foreach (WeaponData weapon in EmberdelveAnatomyAudit.Melee())
                {
                    EmberdelveAnatomyAudit.Subject s = EmberdelveAnatomyAudit.AuditBody(data.characterVisual, "Class_" + name, weapon, meshes: false);
                    Assert.That(s.Frames, Is.GreaterThan(100), s.Name + " was posed");
                    faults.AddRange(EmberdelveAnatomyAudit.JointFaults(s).Select(f => s.Name + ": " + f));
                    if (s.StretchFrames > 0) faults.Add(s.Name + ": bones stretched by " + (s.Stretch * 100f).ToString("0.0") + " % at " + s.StretchAt);
                }
            }
            Assert.That(faults, Is.Empty, string.Join("\n", faults));
        }

        [Test]
        public void SwordBodyKeepsItsBladeAndLimbsOutOfItself()
        {
            WeaponData sword = EmberdelveAnatomyAudit.Melee().FirstOrDefault(w => w.weaponId == "arming_sword");
            Assert.That(sword, Is.Not.Null);
            EmberdelveAnatomyAudit.Subject s = EmberdelveAnatomyAudit.AuditBody(Class("Warrior").characterVisual, "Class_Warrior", sword);
            var faults = s.Contacts.Select(p => p.Key + ": " + (p.Value.Depth * 100f).ToString("0.0") + " cm at " + p.Value.At + ", " + p.Value.Frames + " frames").ToList();
            Assert.That(faults, Is.Empty, string.Join("\n", faults));
        }

        [TestCase(0f)]
        [TestCase(73f)]
        public void ShoulderContactDistinguishesFoldedEdgesFromCrossingFaces(float angle)
        {
            // Two adjacent triangles from the Warrior's left shoulder at -71 degrees of gaze.
            Quaternion turn = Quaternion.Euler(angle, angle * .5f, -angle);
            Vector3 At(float x, float y, float z) => turn * new Vector3(x, y, z) + new Vector3(4000f, 0f, 4000f);
            Vector3 a = At(0f, 0f, 0f), b = At(.056640625f, -.011631608f, .0087890625f);
            Vector3 c = At(.08227539f, -.007104516f, .04248047f), d = At(.04907227f, .005298734f, .02026367f);
            Assert.That(EmberdelveBodyContacts.TrianglesCross(a, b, c, a, c, d), Is.False, "shared skin edge");

            a = At(-1f, 0f, 0f); b = At(1f, 0f, 0f); c = At(0f, 1f, 0f);
            Vector3 low = At(0f, .25f, -.25f), high = At(0f, .25f, .25f);
            Assert.That(EmberdelveBodyContacts.TrianglesCross(a, b, c, low, high, At(0f, .75f, 0f)), Is.True, "interiors cross");
            Assert.That(EmberdelveBodyContacts.TrianglesCross(a, b, c, At(0f, 2f, -.25f), At(0f, 2f, .25f), c), Is.False, "touch at one point");
        }

        [Test]
        public void FirstPersonHandsStayInTheWristAndForearmRanges()
        {
            var faults = new List<string>();
            var melee = EmberdelveAnatomyAudit.Melee();
            Assert.That(melee, Is.Not.Empty);
            foreach (string name in new[] { "Warrior", "Archer" })
            foreach (WeaponData weapon in melee)
            {
                var s = EmberdelveAnatomyAudit.AuditFirstPerson(weapon, name, meshes: false);
                int activeFrames = weapon.swingPatterns.Where(p => p != null).Sum(p => Mathf.FloorToInt(p.Timing.Total * 60f));
                Assert.That(s.Frames, Is.GreaterThan(activeFrames), s.Name + " ready, guard and every swing from the eyes");
                Assert.That(s.StretchFrames, Is.Zero, s.Name + " bone length");
                faults.AddRange(EmberdelveAnatomyAudit.JointFaults(s).Where(f => f.StartsWith("Forearm") || f.StartsWith("Wrist") || f.StartsWith("Elbow")).Select(f => s.Name + ": " + f));
            }
            Assert.That(faults, Is.Empty, string.Join("\n", faults));
        }
    }
}
