using Emberdelve.Player;
using NUnit.Framework;
using UnityEngine;

namespace Emberdelve.Combat.Tests
{
    public sealed class WeaponClearanceTests
    {
        [Test]
        public void GripBroadPhaseNeverSkipsContactWithTheLeatherOrShelf()
        {
            int skipped = 0;
            for (int height = -75; height <= 75; height++)
            for (int angle = 0; angle < 360; angle += 9)
            for (int radius = 16; radius <= 40; radius++)
            {
                float a = angle * Mathf.Deg2Rad;
                Vector3 p = .001f * new Vector3(radius * Mathf.Cos(a), height, radius * Mathf.Sin(a));
                float room = BowHandFit.Grip.Margin;
                if (!BowRiserGeometry.OutsideGrip(p, room)) continue;
                skipped++;
                if (BowRiserGeometry.Clearance(p) < room)
                    Assert.Fail($"Rejected a finger in contact with the grip at {p:F6}");
            }
            Assert.That(skipped, Is.GreaterThan(0));
        }

        [Test]
        public void FastRejectionRequiresBothEndsOutsideTheSamePlane()
        {
            var reach = new float[RemoteWeaponPresentation.HeadVolume.Directions.Length];
            for (int i = 0; i < reach.Length; i++) reach[i] = .15f;
            var head = new RemoteWeaponPresentation.HeadVolume { Reach = reach };
            const float room = RemoteWeaponPresentation.BladeHeadRoom;
            Vector3 left = Vector3.left * .4f, right = -left;
            Assert.False(head.ClearsSegment(left, right, room), "blade crosses the helmet");
            Assert.False(head.ClearsSegment(right, Vector3.zero, room), "one endpoint inside");
            Vector3 tangent = Vector3.up * (.15f + room);
            Assert.False(head.ClearsSegment(left + tangent, right + tangent, room));
            Assert.False(head.ClearsSegment(tangent, tangent, room), "outline point at the margin");
            Vector3 clear = tangent + Vector3.up * .001f;
            Assert.True(head.ClearsSegment(left + clear, right + clear, room));
            Assert.True(head.ClearsSegment(clear, clear, room));
        }
    }
}
