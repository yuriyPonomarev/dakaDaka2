using System.IO;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Tests
{
    public class WeaponContactTests
    {
        [Test]
        public void ActiveSegmentsFollowSharedBody()
        {
            var measured = WeaponContactBake.MeasureAll();
            File.WriteAllText("Logs/WeaponContactPaths.json", JsonUtility.ToJson(measured));
            var installed = Resources.Load<TextAsset>("Emberdelve/WeaponContactPaths");
            Assert.That(installed, Is.Not.Null);
            var library = JsonUtility.FromJson<WeaponContactPath.Library>(installed.text);
            Assert.That(library.paths.Length, Is.EqualTo(measured.paths.Length));
            var weapon = ScriptableObject.CreateInstance<WeaponData>();
            var pattern = ScriptableObject.CreateInstance<SwingPatternData>();
            try
            {
                foreach (var path in measured.paths)
                {
                    weapon.weaponId = path.weapon;
                    pattern.patternId = path.pattern;
                    var warning = BladeWarning.Describe(pattern, weapon, Vector3.zero, 0, 0, null, 32, path.axeBody);
                    Assert.That(warning.Paired, Is.EqualTo(path.Paired), path.pattern);
                    Assert.That(warning.SweepRadius, Is.EqualTo(path.radius).Within(.0001f));
                    for (int i = 0; i < path.tips.Length; i++)
                    {
                        float pitch = path.fixedAim ? 0f : (i / 33 - WeaponContactPath.Level) * WeaponContactPath.PitchStep;
                        var frame = new SwingFrame(new Vector3(3, 1, -7), 67f, pitch);
                        for (int hand = 0; hand < (path.Paired ? 2 : 1); hand++)
                        {
                            warning.SegmentAt(frame, i % 33, out var a, out var b, hand == 1);
                            var start = frame.Eye + frame.Rotation * (hand == 0 ? path.bases[i] : path.leftBases[i]);
                            var end = frame.Eye + frame.Rotation * (hand == 0 ? path.tips[i] : path.leftTips[i]);
                            Assert.That(Vector3.Distance(a, start), Is.LessThan(.003f), path.pattern);
                            Assert.That(Vector3.Distance(b, end), Is.LessThan(.003f), path.pattern);
                        }
                    }
                    Assert.That(warning.Touches(Vector3.zero, Vector3.forward*4, Vector3.forward*4, .15f), Is.False);
                    int middle = path.tips.Length / 2;
                    Assert.That(warning.Touches(Vector3.zero, path.tips[middle], path.tips[middle], 0), Is.True, path.pattern);
                    if (path.Paired)
                        Assert.That(warning.Touches(Vector3.zero, path.leftTips[middle], path.leftTips[middle], 0), Is.True, path.pattern);
                }
            }
            finally
            {
                Object.DestroyImmediate(weapon);
                Object.DestroyImmediate(pattern);
            }
        }
    }
}
