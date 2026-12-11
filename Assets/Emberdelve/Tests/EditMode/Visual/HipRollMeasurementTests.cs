using Emberdelve.Data;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Tests.Visual
{
    public sealed class HipRollMeasurementTests
    {
        [TestCase(0, -62f)]
        [TestCase(0, 62f)]
        [TestCase(1, -62f)]
        [TestCase(1, 62f)]
        public void TracksThighRotationIndependentlyOfFootYawThroughKneeExtension(int side, float excessiveRoll)
        {
            var data = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Warrior.asset");
            Assert.That(data?.characterVisual, Is.Not.Null);
            GameObject model = Object.Instantiate(data.characterVisual);
            try
            {
                var body = HumanJointRanges.Body.From(model.GetComponentInChildren<Animator>());
                Assert.That(body, Is.Not.Null);
                Assert.That(body.HasLeg(side), Is.True);
                Transform upper = body.UpperLeg[side], lower = body.LowerLeg[side], foot = body.Foot[side];
                var readings = new float[HumanJointRanges.MotionCount * 2];
                float Roll()
                {
                    HumanJointRanges.Measure(body, readings);
                    return readings[HumanJointRanges.Slot(HumanJointRanges.Motion.HipRoll, side)];
                }

                Quaternion pelvis = body.PelvisFrame;
                Vector3 down = pelvis * Vector3.down;
                Vector3 knee = upper.position + down * body.ThighLength[side];
                Vector3 ankle = knee + down * body.ShinLength[side];
                upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, down) * upper.rotation;
                lower.position = knee;
                foot.position = ankle;
                float neutral = Roll();
                Assert.That(float.IsNaN(neutral), Is.False);

                Quaternion independentFoot = Quaternion.AngleAxis(75f * Mathf.Sign(excessiveRoll), pelvis * Vector3.up) * foot.rotation;
                foot.rotation = independentFoot;
                Assert.That(Roll(), Is.EqualTo(neutral).Within(.05f), "foot heading does not drive thigh roll");

                float delta = Mathf.DeltaAngle(neutral, excessiveRoll);
                upper.rotation = Quaternion.AngleAxis(side == 0 ? delta : -delta, down) * upper.rotation;
                lower.position = knee;
                foot.SetPositionAndRotation(ankle, independentFoot);
                float straight = Roll();
                Assert.That(straight, Is.EqualTo(excessiveRoll).Within(.1f));
                Assert.That(HumanJointRanges.For(HumanJointRanges.Motion.HipRoll).Beyond(straight), Is.GreaterThan(15f));
                Assert.That(Vector3.Distance(ankle, foot.position), Is.LessThan(.0001f));
                Assert.That(Quaternion.Angle(independentFoot, foot.rotation), Is.LessThan(.05f));

                // Put the shin on a different but stable hinge. The positional reading takes over as the knee bends.
                Vector3 kneeHinge = pelvis * Vector3.right;
                float hingeRoll = 20f * Mathf.Sign(excessiveRoll);
                Vector3 hinge = Quaternion.AngleAxis(side == 0 ? hingeRoll : -hingeRoll, down) * kneeHinge;
                void Bend(float angle) => foot.SetPositionAndRotation(knee + Quaternion.AngleAxis(angle, hinge) * down * body.ShinLength[side], independentFoot);
                Bend(19.88f);
                float below = Roll();
                Bend(20.12f);
                float above = Roll();
                Assert.That(above, Is.EqualTo(hingeRoll).Within(.1f));
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(below, above)), Is.LessThan(.2f), "no switch at twenty degrees");
            }
            finally { Object.DestroyImmediate(model); }
        }
    }
}
