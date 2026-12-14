using System.Collections.Generic;
using System.Reflection;
using Emberdelve.Data;
using Emberdelve.Net;
using Emberdelve.Net.Rules;
using NUnit.Framework;
using UnityEngine;
namespace Emberdelve.Tests
{
    public sealed class NetDrawCancellationTests
    {
        private const BindingFlags Fields=BindingFlags.Instance|BindingFlags.NonPublic;
        [TestCase(false)]
        [TestCase(true)]
        public void WaitingPressNeedsAnEdgeAndCannotSurviveReleaseOrCancellation(bool release)
        {
            var go = new GameObject("bow-owner");
            var weapon = ScriptableObject.CreateInstance<WeaponData>();
            try
            {
                var sender = go.AddComponent<NetCombatSender>();
                var type = typeof(NetCombatSender);
                var held = type.GetField("_heldBow", Fields);
                var input = type.GetMethod("BowInput", Fields);
                type.GetField("_bowReadyAt", Fields).SetValue(sender, Time.time + 1f);
                input.Invoke(sender, new object[] { weapon, false, true, false });
                Assert.That(held.GetValue(sender), Is.Null, "holding after a menu is not a press");
                input.Invoke(sender, new object[] { weapon, true, true, false });
                Assert.That(held.GetValue(sender), Is.SameAs(weapon));
                Assert.That(sender.CanOpenInventory, Is.True, "no draw sent while waiting");
                input.Invoke(sender, new object[] { weapon, true, false, true });
                Assert.That(held.GetValue(sender), Is.Null, "both edges ending up discard the pending press");
                input.Invoke(sender, new object[] { weapon, true, true, true });
                Assert.That(held.GetValue(sender), Is.SameAs(weapon), "both edges ending down keep one new press");
                if (release) input.Invoke(sender, new object[] { weapon, false, false, true });
                else type.GetMethod("CancelDrawInput", Fields).Invoke(sender, null);
                Assert.That(held.GetValue(sender), Is.Null);
                Assert.That(type.GetField("_drawCancelPending", Fields).GetValue(sender), Is.False);
                Assert.That(type.GetField("_queue", Fields).GetValue(sender), Is.Empty);
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(weapon); }
        }

        [TestCase(CombatRefusalCode.TooEarly)]
        [TestCase(CombatRefusalCode.NoAmmo)]
        [TestCase(CombatRefusalCode.Guarding)]
        public void OnlyCurrentPrematureStartCanRetryOnce(CombatRefusalCode reason)
        {
            var go = new GameObject("bow-refusal");
            var weapon = ScriptableObject.CreateInstance<WeaponData>();
            try
            {
                var sender = go.AddComponent<NetCombatSender>();
                var type = typeof(NetCombatSender);
                var held = type.GetField("_heldBow", Fields);
                var draw = type.GetField("_drawHeld", Fields);
                var result = type.GetMethod("OnResult", Fields);
                held.SetValue(sender, weapon);
                draw.SetValue(sender, true);
                type.GetField("_bowStartSequence", Fields).SetValue(sender, 9u);
                type.GetField("_bowConfirmedReadyAt", Fields).SetValue(sender, 42f);
                var refused = new CombatResultWire { Kind = (byte)CombatIntentKind.DrawStart, Sequence = 8,
                    Outcome = (byte)CombatOutcome.Refused, Reason = (byte)reason };
                result.Invoke(sender, new object[] { refused });
                Assert.That(sender.CanOpenInventory, Is.False, "stale rejection must not clear current press");
                refused.Sequence = 9;
                result.Invoke(sender, new object[] { refused });
                Assert.That(sender.CanOpenInventory, Is.True, "rejected start cannot release");
                if (reason == CombatRefusalCode.TooEarly)
                {
                    Assert.That(held.GetValue(sender), Is.SameAs(weapon));
                    Assert.That(type.GetField("_bowReadyAt", Fields).GetValue(sender), Is.EqualTo(42f));
                    draw.SetValue(sender, true);
                    type.GetField("_bowStartSequence", Fields).SetValue(sender, 10u);
                    refused.Sequence = 10;
                    result.Invoke(sender, new object[] { refused });
                }
                Assert.That(held.GetValue(sender), Is.Null, "no retry loop");
                Assert.That(type.GetField("_queue", Fields).GetValue(sender), Is.Empty);
            }
            finally { Object.DestroyImmediate(go); Object.DestroyImmediate(weapon); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SuppressionPurgesUnsentDrawAndReload_AndReservesCancellationOutsideFullQueue(bool queuedDraw)
        {
            var go=new GameObject("draw-cancel-test");
            try
            {
                var sender=go.AddComponent<NetCombatSender>();
                var type=typeof(NetCombatSender);
                var queue=(Queue<CombatIntentKind>)type.GetField("_queue",Fields).GetValue(sender);
                if(queuedDraw)
                {
                    queue.Enqueue(CombatIntentKind.DrawStart);
                    queue.Enqueue(CombatIntentKind.DrawRelease);
                    queue.Enqueue(CombatIntentKind.Reload);
                }
                while(queue.Count<CombatNetLimits.ClientQueueLimit) queue.Enqueue(CombatIntentKind.GuardUp);
                type.GetField("_drawHeld",Fields).SetValue(sender,true);
                type.GetMethod("CancelDrawInput",Fields).Invoke(sender,null);
                Assert.That(type.GetField("_drawHeld",Fields).GetValue(sender),Is.False);
                Assert.That(type.GetField("_drawCancelPending",Fields).GetValue(sender),Is.True);
                Assert.That(queue.Count,Is.EqualTo(CombatNetLimits.ClientQueueLimit-(queuedDraw?3:0)));
                foreach(var item in queue) Assert.That(item,Is.EqualTo(CombatIntentKind.GuardUp));
                type.GetMethod("CancelDrawInput",Fields).Invoke(sender,null);
                Assert.That(type.GetField("_drawCancelPending",Fields).GetValue(sender),Is.True,"not lost while waiting for send interval");
                type.GetField("_drawCancelPending",Fields).SetValue(sender,false);
                type.GetMethod("CancelDrawInput",Fields).Invoke(sender,null);
                Assert.That(type.GetField("_drawCancelPending",Fields).GetValue(sender),Is.False,"continued UI focus must not flood cancellations");
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
