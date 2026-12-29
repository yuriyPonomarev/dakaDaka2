using System;
using System.Collections.Generic;
using Emberdelve.BladeDefense;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Items;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Combat.Tests
{
    /// <summary>
    /// U5B proof against the shipped assets: the arming sword and the two-handed sword exist as weapon data, catalog items and loot, their hands,
    /// riposte flags and patterns follow the design, the two-handed one fills both hands through the real Equipment rules, and its guard resists
    /// more than the one-handed sword's while its strikes do not break a one-handed sword guard. Numbers are compared with the sibling weapons'
    /// DATA (never typed in).
    /// </summary>
    public sealed class SwordFamilyTests
    {
        private WeaponData _short;
        private WeaponData _maul;
        private WeaponData _arming;
        private WeaponData _great;
        private ItemCatalog _catalog;
        private GameObject _host;
        private Equipment _gear;

        private static WeaponData Weapon(string id)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:WeaponData"))
            {
                WeaponData w = AssetDatabase.LoadAssetAtPath<WeaponData>(AssetDatabase.GUIDToAssetPath(guid));
                if (w != null && w.weaponId == id) return w;
            }

            Assert.Fail("weapon asset missing: " + id);
            return null;
        }

        [OneTimeSetUp]
        public void Load()
        {
            _short = Weapon("ashen_short_sword");
            _maul = Weapon("warden_maul");
            _arming = Weapon("arming_sword");
            _great = Weapon("two_handed_sword");
            _catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>("Assets/Emberdelve/Data/EmberdelveItemCatalog.asset");
            Assert.That(_catalog, Is.Not.Null);
        }

        [SetUp]
        public void MakeGear()
        {
            _host = new GameObject("SwordFamilyTests");
            _gear = _host.AddComponent<Equipment>();
        }

        [TearDown]
        public void Cleanup()
        {
            if (_host != null) UnityEngine.Object.DestroyImmediate(_host);
        }

        private ItemData ItemFor(WeaponData weapon)
        {
            foreach (ItemData item in _catalog.Items) if (item != null && item.grantedWeapon == weapon) return item;
            Assert.Fail("no catalog item grants " + weapon.weaponId);
            return null;
        }

        [Test]
        public void Hands_AreOneAndTwo()
        {
            Assert.That(_arming.Hands, Is.EqualTo(HandUse.OneHanded));
            Assert.That(_great.Hands, Is.EqualTo(HandUse.TwoHanded));
            Assert.That(_great.twoHanded, Is.True);
            Assert.That(_arming.twoHanded, Is.False);
        }

        [Test]
        public void RiposteFlags_FollowTheDesign()
        {
            Assert.That(_arming.canRiposte, Is.True, "the arming sword ripostes from its own guard");
            Assert.That(_great.canRiposte, Is.True);
            foreach (WeaponData w in new[] { _arming, _great })
            {
                Assert.That(w.RiposteStrikeCount, Is.GreaterThanOrEqualTo(1), w.weaponId);
                for (int i = 0; i < w.RiposteStrikeCount; i++)
                    Assert.That(w.TryResolveRiposteStrike(i, out _, out SwingPatternData p) && p != null, Is.True, w.weaponId + " riposte " + i);
                Assert.That(w.CanBlock, Is.True, w.weaponId + " guards");
            }
        }

        [Test]
        public void Patterns_AreTheAuthoredCombos_AndAllValid()
        {
            Assert.That(_arming.swingPatterns.Length, Is.EqualTo(5), "right-left, left-right, overhead, thrust, riposte cut");
            Assert.That(_great.swingPatterns.Length, Is.EqualTo(6), "left-right, spare right-left, overhead, thrust, riposte cut, directed third cut");
            Assert.That(_arming.swingPatterns[_arming.riposteSwingPatterns[0]].patternId, Is.EqualTo("arming_riposte"), "the riposte opens with the high diagonal cut");
            Assert.That(_great.swingPatterns[_great.riposteSwingPatterns[0]].patternId, Is.EqualTo("great_riposte_cut"));
            Assert.That(_short.swingPatterns[_short.riposteSwingPatterns[0]].patternId, Is.EqualTo("short_riposte_1"));
            foreach (WeaponData w in new[] { _arming, _great })
            {
                Assert.That(w.UsesSweptMelee, Is.True, w.weaponId);
                Assert.That(w.comboSteps.Length, Is.GreaterThanOrEqualTo(3), w.weaponId + " has a combo");
                foreach (SwingPatternData p in w.swingPatterns)
                {
                    Assert.That(p, Is.Not.Null, w.weaponId);
                    Assert.That(p.Validate(out string problem), Is.True, w.weaponId + ": " + problem);
                }

                foreach (ComboStep step in w.comboSteps)
                    Assert.That(step.patternIndex, Is.InRange(0, w.swingPatterns.Length - 1), w.weaponId + " combo step points at a pattern it owns");
            }

            // Reference directions: each sword swings its own directed cuts (arming -60 / 230, short -122 / 375), so nothing is shared.
            Assert.That(_arming.swingPatterns[0], Is.Not.SameAs(_short.swingPatterns[0]), "the arming sword has its own opening cut");
            Assert.That(_arming.swingPatterns[1], Is.Not.SameAs(_short.swingPatterns[1]));
            Assert.That(_arming.swingPatterns[0].patternId, Is.EqualTo("arming_cut_1"));
            Assert.That(_short.swingPatterns[0].patternId, Is.EqualTo("short_cut_1"));
        }

        [Test]
        public void TwoHanded_ChainAndReplyKeepTheirWindowsAndCrossTheAimInOrder()
        {
            Assert.That(_great.comboSteps.Length, Is.EqualTo(3));
            Assert.That(_great.RiposteStrikeCount, Is.EqualTo(1));
            Assert.That(_great.TryResolveRiposteStrike(0, out int replyIndex, out var reply), Is.True);
            Assert.That(replyIndex, Is.EqualTo(4));
            Assert.That(reply.patternId, Is.EqualTo("great_riposte_cut"));
            Assert.That(reply.impactPowerScale, Is.EqualTo(1.2f));
            Assert.That(_great.riposteDamageMultiplier, Is.EqualTo(1.5f));
            CheckTiming(reply.Timing, .333f, .500f, .833f);
            CheckCut(reply, SwingKind.HorizontalLeftToRight, .40f, 2.68f, .493f, 1.498f, .130f);

            var thrust = Step(0, 3, "great_thrust", 1f, .733f);
            CheckTiming(_great.ComboTiming(0, thrust), .932f, 1.161f, 1.444f);
            Assert.That(thrust.kind, Is.EqualTo(SwingKind.Thrust));
            Assert.That(thrust.ActivePose(1f).Base.z, Is.GreaterThan(thrust.ActivePose(0f).Base.z));
            var second = Step(1, 0, "great_slash_lr", 1.05f, .392f);
            CheckTiming(_great.ComboTiming(1, second), .679f, .913f, .967f);
            CheckCut(second, SwingKind.HorizontalLeftToRight, .25f, 2.76f, .401f, 1.478f, .136f);
            var third = Step(2, 5, "great_cut_3", 1.10f, 0f);
            CheckTiming(_great.ComboTiming(2, third), .757f, .990f, 1.717f);
            CheckCut(third, SwingKind.HorizontalRightToLeft, .625f, 2.76f, .629f, 1.778f, .156f);

            SwingPatternData Step(int step, int index, string id, float multiplier, float window)
            {
                bool ok = _great.TryResolveComboStep(step, index, out var data, out var pattern, out var reason);
                Assert.That(ok, Is.True, reason);
                Assert.That(pattern.patternId, Is.EqualTo(id));
                Assert.That(data.damageMultiplier, Is.EqualTo(multiplier));
                Assert.That(data.comboWindow, Is.EqualTo(window));
                return pattern;
            }

            void CheckTiming(SwingTiming timing, float start, float end, float total)
            {
                Assert.That(timing.Windup, Is.EqualTo(start).Within(.0001f));
                Assert.That(timing.ActiveEnd, Is.EqualTo(end).Within(.0001f));
                Assert.That(timing.Total, Is.EqualTo(total).Within(.0001f));
            }

            void CheckCut(SwingPatternData cut, SwingKind kind, float crossing, float reach,
                float bodyCrossing, float bodyReach, float bodyHeight)
            {
                Assert.That(cut.kind, Is.EqualTo(kind));
                Assert.That(BladeTrajectories.ClassifyKeys(cut), Is.EqualTo(BladeTrajectories.Of(kind)));
                int count = SwingGeometry.SampleCount(cut, _great);
                var warning = BladeWarning.Describe(cut, _great, Vector3.zero, 0f, 0f, null, count);
                warning.SegmentAt(0, out _, out var start);
                warning.SegmentAt(count, out _, out var end);
                float side = kind == SwingKind.HorizontalLeftToRight ? 1f : -1f;
                Assert.That(start.x * side, Is.Negative, cut.patternId);
                Assert.That(end.x * side, Is.Positive, cut.patternId);
                Assert.That(end.y, Is.LessThan(start.y), cut.patternId);
                // Check the authored fallback independently of the fitted humanoid
                // blade used by BladeWarning and the imported combat grid.
                var frame = new SwingFrame(Vector3.zero, Quaternion.identity);
                float length = cut.BladeLength(_great);
                SwingGeometry.PathSegment(frame, cut, length, 0f, out _, out var rawStart);
                SwingGeometry.PathSegment(frame, cut, length, 1f, out _, out var rawEnd);
                Assert.That(rawStart.x * side, Is.Negative, cut.patternId);
                Assert.That(rawEnd.x * side, Is.Positive, cut.patternId);
                Assert.That(rawEnd.y, Is.LessThan(rawStart.y), cut.patternId);
                SwingGeometry.PathSegment(frame, cut, length, crossing, out var origin, out var tip);
                Assert.That(Mathf.Abs(tip.x), Is.LessThan(.12f), cut.patternId);
                Assert.That(tip.z, Is.EqualTo(reach).Within(.04f), cut.patternId);
                Vector3 target = Vector3.forward * 2f;
                Assert.That(SwingGeometry.SweepDepth(origin, tip, target, target, .1f, cut.sweepRadius, out _),
                    Is.GreaterThan(0f), cut.patternId);

                // BladeWarning uses the measured mesh path in WeaponContactPaths.
                // Pin the separate, level-aim crossing and prove actual contact there.
                Assert.That(WeaponContactPath.Find(_great, cut), Is.Not.Null, cut.patternId);
                warning.SegmentAt(Mathf.RoundToInt(count * bodyCrossing), out origin, out tip);
                Assert.That(Mathf.Abs(tip.x), Is.LessThan(.12f), cut.patternId);
                Assert.That(tip.z, Is.EqualTo(bodyReach).Within(.04f), cut.patternId);
                Assert.That(tip.y, Is.EqualTo(bodyHeight).Within(.04f), cut.patternId);
                target = new Vector3(0f, bodyHeight, bodyReach);
                Assert.That(SwingGeometry.SweepDepth(origin, tip, target, target, .1f, warning.SweepRadius, out _),
                    Is.GreaterThan(0f), cut.patternId);
            }
        }

        [Test]
        public void Balance_SitsBetweenTheShortSwordAndTheMaul()
        {
            Assert.That(_arming.reach, Is.GreaterThan(_short.reach), "slightly longer reach");
            Assert.That(_great.reach, Is.GreaterThan(_arming.reach), "longer still");
            Assert.That(_arming.baseDamage, Is.GreaterThan(_short.baseDamage));
            Assert.That(_great.baseDamage, Is.GreaterThan(_arming.baseDamage));
            Assert.That(_great.windupTime, Is.GreaterThan(_arming.windupTime), "slower");
            Assert.That(_great.recoveryTime, Is.GreaterThan(_arming.recoveryTime));
            Assert.That(_great.cooldown, Is.GreaterThan(_arming.cooldown));
            Assert.That(_arming.windupTime, Is.LessThanOrEqualTo(_short.windupTime), "reference: the arming sword opens no slower than the short sword (0.399 vs 0.513 s)");
        }

        [Test]
        public void Impact_TheTwoHandedSwordDoesNotBreakAOneHandedSwordGuard_ButItsOwnGuardResistsMore()
        {
            Assert.That(_great.impactResist, Is.GreaterThan(_arming.impactResist), "its guard resists more than the one-handed sword's");
            Assert.That(_great.impactResist, Is.GreaterThan(_short.impactResist));
            foreach (SwingPatternData p in _great.swingPatterns)
            {
                float power = _great.impactPower * p.impactPowerScale;
                Assert.That(power, Is.LessThan(_arming.impactResist), p.name + " does not break an arming sword guard");
                Assert.That(power, Is.LessThan(_short.impactResist), p.name + " does not break a short sword guard");
            }

            Assert.That(_great.impactPower, Is.GreaterThan(_arming.impactPower), "but it chips more than the one-handed sword");
            Assert.That(_great.impactPower, Is.LessThan(_maul.impactPower));
        }

        [Test]
        public void Catalog_HasBothItems_ThatGrantTheWeapon_InTheWeaponSlot()
        {
            foreach (WeaponData w in new[] { _arming, _great })
            {
                ItemData item = ItemFor(w);
                Assert.That(item.itemId, Is.EqualTo(w.weaponId), "the catalog id is the weapon id");
                Assert.That(item.equipSlot, Is.EqualTo(EquipmentSlot.Weapon));
                Assert.That(item.value, Is.GreaterThan(0));
                Assert.That(item.maxStack, Is.EqualTo(1));
                Assert.That(_catalog.TryResolveItem(item.itemId, out ItemData resolved, out string reason), Is.True, reason);
                Assert.That(resolved, Is.SameAs(item));
            }

            Assert.That(ItemFor(_arming).value, Is.GreaterThan(ItemFor(_short).value), "value follows the numbers");
            Assert.That(ItemFor(_great).value, Is.GreaterThan(ItemFor(_arming).value));
        }

        [Test]
        public void Loot_CanDropBothSwords()
        {
            var found = new HashSet<WeaponData>();
            foreach (string guid in AssetDatabase.FindAssets("t:LootTable"))
            {
                LootTable table = AssetDatabase.LoadAssetAtPath<LootTable>(AssetDatabase.GUIDToAssetPath(guid));
                if (table == null || table.entries == null) continue;
                foreach (LootEntry e in table.entries)
                    if (e != null && e.item != null && e.item.grantedWeapon != null && e.weight > 0) found.Add(e.item.grantedWeapon);
            }

            Assert.That(found, Does.Contain(_arming), "a chest table can drop the arming sword");
            Assert.That(found, Does.Contain(_great), "a chest table can drop the two-handed sword");
        }

        [Test]
        public void TwoHanded_FillsBothHands_ThroughTheEquipmentRules()
        {
            ItemData great = ItemFor(_great);
            ItemData arming = ItemFor(_arming);
            ItemData shield = ItemFor(Weapon("emberbulwark_shield"));

            Assert.That(_gear.TryCheckHandRules(great, EquipmentSlot.Weapon, out int displace, out string reason), Is.True, reason);
            Assert.That(displace, Is.EqualTo(-1), "an empty off hand displaces nothing");
            Assert.That(_gear.TryCheckHandRules(great, EquipmentSlot.OffHand, out _, out _), Is.False, "never in the off hand");
            Assert.That(_gear.TryCheckHandRules(arming, EquipmentSlot.OffHand, out _, out _), Is.False, "no dual wielding");
            Assert.That(_gear.TryCheckHandRules(shield, EquipmentSlot.OffHand, out _, out reason), Is.True, reason);

            // the same hand rule as the Equipment slot check, seen from the guard: a shield never contributes next to the two-handed sword,
            // and next to the arming sword it does
            CharacterClassData warrior = null;
            foreach (string guid in AssetDatabase.FindAssets("t:CharacterClassData"))
            {
                CharacterClassData c = AssetDatabase.LoadAssetAtPath<CharacterClassData>(AssetDatabase.GUIDToAssetPath(guid));
                if (c != null && c.offhandShield != null && c.primaryWeapon != null) { warrior = c; break; }
            }

            Assert.That(warrior, Is.Not.Null);
            DefenseProfile twoHandedWithShield = DefenseProfile.Resolve(warrior, _great, warrior.offhandShield, 0f);
            DefenseProfile oneHandedWithShield = DefenseProfile.Resolve(warrior, _arming, warrior.offhandShield, 0f);
            Assert.That(twoHandedWithShield.CanBlock, Is.EqualTo(_great.CanBlock), "the two-handed sword fills both hands: the shield adds no block");
            Assert.That(twoHandedWithShield.ImpactResist, Is.EqualTo(_great.impactResist), "its own guard resist");
            Assert.That(oneHandedWithShield.HasShield, Is.True, "the arming sword leaves the off hand to the shield");
        }
    }
}
