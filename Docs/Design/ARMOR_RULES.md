# Prototype armor rating — manager implementation decision20Oct2026
ITEM_AFFIXES requires fixed and rolled armor points but specifies no mitigation equation. The following explicit prototype rule completes that numeric meaning; it is an implementation/balance decision, not a quotation from the user. Keep zero-rating old combat unchanged.

Armor is independent of directional guard. Rating = sum fixed SkillStat.Armor flat modifiers + rolled Armor affix points on worn instances. Nonfinite/negative effective rating becomes0. It mitigates Physical and Pierce damage (Pierce is physical damage from a point: arrows, bolts, the rapier; fixed 30 Nov 2026, it used to bypass armor), from every direction, after existing directional guard: final = max(1, postGuardDamage * 100/(100+rating)). Compute ratio safely for large finite ratings; no NaN/overflow may poison damage. Holy/fire/etc are unchanged. Rating0 is an exact no-op. Raw15 at6armor becomes15*100/106; rating100 halves physical damage. No new authored armor values are assigned to existing gear in this slice, preserving accepted existing balance.

Armor must not set a hit's Blocked flag or alter guard reduction/arc/parry semantics. It never grants parry, affects stamina or turns shields into parry weapons. Existing guard/blocked/headshot/source/type metadata retained. Only the existing actual defender provides rating; intent carries no armor claim. This local seam does not prove real networking.

The positive minimum-hit1 follows the existing DamageResolver minimum and applies to otherwise valid physical hits. Existing invalid/no-hit intents still reject; armor is not an authority-validation bypass. DamageInfo.Amount and health loss must reflect the same final amount. Further balance tuning needs measured gameplay and updated explicit design, not a silent fixture rewrite.

## Armor curve and penetration (30 Nov 2026, replaces 100/(100+rating))

Physical (and Pierce) damage after the guard is multiplied by `1 - PDR(rating) x (1 - penetration)`, floored at 1 damage; `DamageResolver.PhysicalDamageReduction` / `PhysicalDamageMultiplier`.

- `PDR(rating)` rises linearly between the breakpoints 10:0, 19:4.5 %, 30:8.9 %, 40:11.9 %, 50:13.9 %, 100:18.9 %, 150:28.9 %, 250:58.9 %, 350:78.9 %, 500:93.9 %, and past 500 by 0.1 % a point up to the 95 % cap.
- Sources: the cap 0.95 and floor -6.95 are decoded (`Data/Generated/V2/Constant/Constant/Id_Constant_Attribute_Max/MinPhysicalDamageReduction`). The breakpoints are the wiki Stats page's Magic Resistance -> Magical Damage Reduction table read verbatim; DND_PARITY records the armor curve as the same shape (the wiki's armor table itself could not be read verbatim). Penetration follows the wiki Damage page: `Damage Reduced = DR x (1 - Pen)`, penetration clamped to 0..1.
- Our choice: below 10 armor the reference curve goes negative (an unarmored target takes up to 10 % more); here it is 0, so wearing nothing stays an exact no-op.
- Item ratings are back on the reference scale (the old rule needed rating / 5): leather cap 14, kettle hat 18, barbute 22, cloth trousers 10, padded leggings 14, plate legs 30, gambeson 40, hauberk 51; our own cloak 10, gloves and mantle 5, Iron Constitution 15. Penetration is weapon data (`WeaponData.armorPenetration`), 0 on every shipped weapon until a source is authored.
- Not implemented: projectile damage reduction (no item or perk carries it yet), magic resistance (no magical damage type yet), true damage.
