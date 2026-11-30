using System.Collections.Generic;
using UnityEngine;
using Emberdelve.BladeDefense;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Stats;

namespace Emberdelve.Combat
{
    /// <summary>Turns an accepted intent + validated hit into the damage that is actually applied.</summary>
    public static class DamageResolver
    {
        public const float HeadshotMultiplier = 1.8f;

        /// <summary>
        /// Ordinary weapon damage. <paramref name="weaponBaseDamageBonus"/> is the authority-read flat bonus
        /// on the weapon's OWN base (U2B7 rolled melee_damage / projectile_damage): it enters through
        /// <see cref="WeaponData.DamageAtRange(float, float)"/> before falloff, so charge, the instigator
        /// multiplier and headshot all still multiply the already-boosted base exactly as they multiplied the
        /// authored one. 0 - every entity that is not a flat-bonus provider, and every weapon with no matching
        /// affix - resolves bit-for-bit to the previous number.
        /// </summary>
        public static DamageInfo Resolve(WeaponData weapon, in AttackIntent intent, in HitCandidate hit,
            ICombatEntity target, float instigatorMultiplier = 1f, float weaponBaseDamageBonus = 0f,
            CombatFlowTuning tuning = null, bool rangedProjectile = false, bool guardBladeContact = false,
            HitLocation projectileLocation = HitLocation.Unspecified, float projectileLocationMultiplier = 1f,
            float airTimeFalloff = -1f, bool guardShieldContact = false, bool guardWeaponContact = false)
        {
            // D2: a projectile that carries an air-time falloff scale (>= 0) is NOT range-attenuated here; its
            // falloff multiplies the finished hit below, after location and the defender's guard/armor. A negative
            // value (every other caller, and flights with no table or with ballistics off) keeps the legacy range falloff.
            bool airTimeScaled = rangedProjectile && airTimeFalloff >= 0f;
            float distance = Vector3.Distance(intent.Origin, hit.HitPoint);
            float amount = airTimeScaled
                ? weapon.BoostedBaseDamage(weaponBaseDamageBonus)
                : weapon.DamageAtRange(distance, weaponBaseDamageBonus);

            if (weapon.IsRanged)
            {
                amount *= Mathf.Lerp(weapon.minChargeDamageScale, 1f, intent.Charge);
            }

            amount *= Mathf.Max(0f, instigatorMultiplier);

            // D1c3: an authority-resolved projectile takes the hit-location table multiplier (the SAME table melee
            // uses) from the volume it touched; the old binary head-collider x1.8 only remains for non-projectile
            // legacy hits. A flagged candidate is never trusted on the projectile path: Headshot is derived from
            // the location.
            if (rangedProjectile) amount *= Mathf.Max(0f, projectileLocationMultiplier);
            else if (hit.Headshot) amount *= HeadshotMultiplier;

            DamageInfo resolved = Finalize(amount, weapon, intent.Direction, intent.Origin, intent.InstigatorCombatId,
                intent.InstigatorKind, hit, target, null, rangedProjectile ? projectileLocation : HitLocation.Unspecified,
                weapon != null ? weapon.impactPower : 0f, tuning, rangedProjectile, guardBladeContact,
                locationAuthoritative: rangedProjectile, guardShieldContact: guardShieldContact, guardWeaponContact: guardWeaponContact);
            return airTimeScaled ? ApplyProjectileFalloff(resolved, airTimeFalloff) : resolved;
        }

        /// <summary>
        /// D2: multiplies a finished projectile hit by its air-time falloff scale. This is the last factor of the
        /// weapon formula (base x charge x power, x hit location, x the defender's guard reduction and armor, x falloff),
        /// matching Docs/Design/DND_PARITY.md. Every earlier step is a multiplication, so the order only matters for the
        /// 1.0 damage floor, which is applied once more here so a heavily attenuated hit never rounds below 1. The hit
        /// keeps its point, direction, source, type, block flags, location and impact power. A NaN or infinite amount is
        /// returned untouched (an invalid hit still fails <see cref="DamageInfo.IsValid"/> in the authority).
        /// </summary>
        public static DamageInfo ApplyProjectileFalloff(in DamageInfo info, float scale)
        {
            if (float.IsNaN(info.Amount) || float.IsInfinity(info.Amount)) return info;
            if (info.Amount <= 0f) return info;   // FIX2: a held block stays at 0
            float s = float.IsNaN(scale) || scale < 0f ? 0f : scale;
            return new DamageInfo(Mathf.Max(1f, info.Amount * s), info.Point, info.Direction, info.SourcePosition,
                info.SourceCombatId, info.SourceKind, info.Type, info.Blocked, info.Headshot, info.BlockReduction,
                info.Location, info.ImpactPower, info.GuardBroken, info.RangedProjectile, info.GuardBladeContact, info.AttackHeight, info.MeleeGuardChecked, info.GuardShieldContact, info.GuardWeaponContact);
        }

        /// <summary>
        /// D1a swept melee damage, in the reference order: (base x pattern x combo step x impact zone + flat gear bonus) x the
        /// instigator multiplier x the hit-location multiplier, then guard and armour in Finalize. The location multiplier
        /// comes from the authority's own location table and the volume the sweep touched; a melee hit has no range falloff.
        /// DamageInfo.Headshot is true exactly for Head.
        /// </summary>
        public static DamageInfo ResolveSwing(WeaponData weapon, SwingPatternData pattern, in AttackIntent intent,
            in HitCandidate hit, HitLocation location, float locationMultiplier, ICombatEntity target,
            float instigatorMultiplier = 1f, float weaponBaseDamageBonus = 0f,
            float stepMultiplier = 1f, float zoneMultiplier = 1f, CombatFlowTuning tuning = null,
            bool guardBladeContact = false, bool guardShieldContact = false, bool guardWeaponContact = false)
        {
            // Reference order: (base x combo x impact zone + gear damage) x (1 + power), then x hit location (DND_PARITY.md,
            // damage formula [V]). The flat gear bonus is added after the combo step and the zone, so a hilt hit or a
            // finisher does not scale it.
            float amount = weapon.DamageAtRange(0f);
            amount *= pattern != null ? Mathf.Max(0.05f, pattern.damageMultiplier) : 1f;
            amount *= Mathf.Max(0.05f, stepMultiplier);
            amount *= Mathf.Max(0f, zoneMultiplier);
            amount += WeaponData.SanitizeBaseDamageBonus(weaponBaseDamageBonus);
            amount *= Mathf.Max(0f, instigatorMultiplier);
            amount *= Mathf.Max(0f, locationMultiplier);

            float impact = weapon.impactPower * (pattern != null ? Mathf.Max(0.01f, pattern.impactPowerScale) : 1f);
            // U3C: the height band is the committed trajectory's, from the pattern data and the tuning table (never from an intent).
            BladeHeight height = pattern != null
                ? BladeTrajectories.HeightOf(pattern.kind, tuning ?? CombatFlowTuning.Default)
                : BladeHeight.Unspecified;
            return Finalize(amount, weapon, intent.Direction, intent.Origin, intent.InstigatorCombatId,
                intent.InstigatorKind, hit, target, null, location, impact, tuning, attackHeight: height,
                meleeGuardChecked: true, guardBladeContact: guardBladeContact, guardShieldContact: guardShieldContact, guardWeaponContact: guardWeaponContact);
        }

        /// <summary>
        /// Skill damage. A skill either brings its own number (flatDamage) or scales the weapon actually
        /// held, which is what keeps Multi-shot and Piercing Shot honest about the bow in the player's
        /// hands: range falloff, damage type and headshots all still come from the weapon asset.
        ///
        /// effectScale is the caster's per-activation ability scale (Docs/Design/ATTRIBUTES.md CHA rule).
        /// It is applied here and nowhere else in this path, once per accepted hit, on top of the weapon's
        /// own falloff and the instigator multiplier the authority read from the instigator - so the STR/DEX
        /// weapon factor, the passive/gear/status factors, charge and falloff each still count exactly once
        /// and a skill cannot be scaled by both its behavior and its resolver.
        ///
        /// weaponBaseDamageBonus is the same authority-read flat the ordinary attack path gets, and it is
        /// applied in the WEAPON branch only: a weapon-based skill scales the boosted base with its own
        /// damageMultiplier, while a skill that declares its own flat number (BattleCry) keeps that number
        /// untouched and gains nothing from the weapon in hand.
        /// </summary>
        public static DamageInfo ResolveSkill(in SkillIntent intent, in HitCandidate hit, ICombatEntity target,
            float instigatorMultiplier = 1f, float effectScale = 1f, float weaponBaseDamageBonus = 0f,
            bool rangedProjectile = false, bool guardBladeContact = false,
            HitLocation projectileLocation = HitLocation.Unspecified, float projectileLocationMultiplier = 1f,
            float airTimeFalloff = -1f, bool guardShieldContact = false, bool guardWeaponContact = false)
        {
            SkillData skill = intent.Skill;
            float distance = Vector3.Distance(intent.Origin, hit.HitPoint);
            float amount;
            bool airTimeScaled = false;

            if (skill == null) return DamageInfo.Invalid;

            if (skill.UsesFlatDamage)
            {
                amount = skill.flatDamage;
            }
            else
            {
                WeaponData weapon = intent.Weapon;
                if (weapon == null) return DamageInfo.Invalid;

                // D2: see Resolve. Only a weapon-based projectile skill takes the air-time falloff; a flat-number skill never had one.
                airTimeScaled = rangedProjectile && airTimeFalloff >= 0f;
                amount = airTimeScaled
                    ? weapon.BoostedBaseDamage(weaponBaseDamageBonus)
                    : weapon.DamageAtRange(distance, weaponBaseDamageBonus);
                // A skill shot always counts as fully charged (no charge scale applies).
                amount *= Mathf.Max(0.05f, skill.damageMultiplier);
            }

            amount *= Mathf.Max(0f, instigatorMultiplier);
            amount *= ClampEffectScale(effectScale);

            // D1c3: weapon-based projectile skills (MultiShot, PiercingShot) use the hit-location table; a skill
            // with its own flat number ignores location entirely. See Resolve for the legacy non-projectile rule.
            HitLocation location = HitLocation.Unspecified;
            if (rangedProjectile)
            {
                if (!skill.UsesFlatDamage)
                {
                    location = projectileLocation;
                    amount *= Mathf.Max(0f, projectileLocationMultiplier);
                }
            }
            else if (hit.Headshot) amount *= HeadshotMultiplier;

            WeaponData source = intent.Weapon;
            DamageType type = source != null ? source.damageType : skill.UsesFlatDamage ? DamageType.Holy : DamageType.Physical;

            DamageInfo resolved = Finalize(amount, source, intent.Direction, intent.Origin, intent.InstigatorCombatId,
                intent.InstigatorKind, hit, target, type, location: location, rangedProjectile: rangedProjectile,
                guardBladeContact: guardBladeContact, locationAuthoritative: rangedProjectile, guardShieldContact: guardShieldContact, guardWeaponContact: guardWeaponContact);
            return airTimeScaled ? ApplyProjectileFalloff(resolved, airTimeFalloff) : resolved;
        }

        /// <summary>
        /// Bounds a claimed ability effect scale to the band AttributeRules can actually produce
        /// (0.6..1.4). A claim outside it is corrected to the nearest legal value rather than obeyed, and a
        /// missing or nonsense claim means "no scale" (1), which is what an entity with no six-attribute
        /// state - an enemy, an intent built before this amendment - resolves to.
        /// </summary>
        public static float ClampEffectScale(float scale)
        {
            if (!(scale > 0f) || float.IsNaN(scale) || float.IsInfinity(scale)) return 1f;
            if (scale < AttributeRules.MinEffectScale) return AttributeRules.MinEffectScale;
            if (scale > AttributeRules.MaxEffectScale) return AttributeRules.MaxEffectScale;
            return scale;
        }

        private static DamageInfo Finalize(float amount, WeaponData source, Vector3 direction, Vector3 origin,
            int instigatorCombatId, EntityKind instigatorKind, in HitCandidate hit, ICombatEntity target,
            DamageType? overrideType = null, HitLocation location = HitLocation.Unspecified,
            float impactPower = 0f, CombatFlowTuning tuning = null, bool rangedProjectile = false,
            bool guardBladeContact = false, bool locationAuthoritative = false,
            BladeHeight attackHeight = BladeHeight.Unspecified, bool meleeGuardChecked = false, bool guardShieldContact = false, bool guardWeaponContact = false)
        {
            DamageType type = overrideType ?? (source != null ? source.damageType : DamageType.Physical);

            DamageInfo info = new DamageInfo(Mathf.Max(1f, amount), hit.HitPoint, direction, origin,
                instigatorCombatId, instigatorKind, type, false,
                locationAuthoritative ? location == HitLocation.Head : hit.Headshot, 0f, location, impactPower);
            if (rangedProjectile) info = info.WithProjectileGuardContact(guardBladeContact, guardShieldContact, guardWeaponContact);
            if (meleeGuardChecked) info = info.WithMeleeGuardContact(guardBladeContact, guardShieldContact, guardWeaponContact);
            if (attackHeight != BladeHeight.Unspecified) info = info.WithAttackHeight(attackHeight);

            // D1b: a defender whose guard can break answers with the reduction AND whether the hit's impact power
            // reached its impact resist (reduced mitigation). Other defenders keep the plain directional guard.
            if (target is IGuardBreakDefender breakable)
            {
                if (breakable.TryResolveGuard(info, tuning ?? CombatFlowTuning.Default, out GuardResult guard))
                {
                    info = info.WithReduction(guard.Reduction, out _, guard.Broken);
                }
            }
            else if (target is IDefenseProvider defender && defender.TryGetGuardReduction(info, out float reduction))
            {
                info = info.WithReduction(reduction, out _);
            }

            // U2B8: armor is a defender-side PHYSICAL mitigation, applied after the directional guard and
            // independently of it. It applies from every direction (a hit from behind still meets the
            // breastplate, it simply does not meet the shield arc), it touches DamageType.Physical only, and it
            // is NOT run through WithReduction, because that would flag the hit as blocked and rewrite
            // BlockReduction. A target that is not an armor provider - an enemy, anything wearing nothing - is
            // never asked and contributes a 0 rating, which is the exact no-op below.
            if (IsArmorMitigated(info.Type) && target is IArmorRatingProvider armorProvider)
            {
                info = ApplyArmorRating(info, armorProvider.GetArmorRating(), source != null ? source.armorPenetration : 0f);
            }

            return info;
        }

        /// <summary>
        /// The damage types armor mitigates: physical blows, cuts and thrusts alike. Pierce (arrows, bolts, the rapier) is physical
        /// damage delivered by a point; in the reference the slash / blunt / pierce split changes nothing about mitigation. Fire and
        /// holy are not stopped by armor.
        /// </summary>
        public static bool IsArmorMitigated(DamageType type) => type == DamageType.Physical || type == DamageType.Pierce;

        /// <summary>Highest physical damage reduction armor can give (decoded Id_Constant_Attribute_MaxPhysicalDamageReduction).</summary>
        public const float MaxPhysicalDamageReduction = 0.95f;

        // Armor rating -> physical damage reduction, reference scale. Breakpoints of the reference reduction curve (the wiki Stats page,
        // Magic Resistance -> Magical Damage Reduction table, which DND_PARITY records as the same curve shape for armor). Between two
        // breakpoints the reduction rises linearly. OUR CHOICE: below 10 armor the reference curve goes negative (an unarmored target takes
        // more damage); here it is 0, so wearing nothing stays an exact no-op (ARMOR_RULES.md).
        private static readonly float[] ArmorCurveRating = { 10f, 19f, 30f, 40f, 50f, 100f, 150f, 250f, 350f, 500f };
        private static readonly float[] ArmorCurveReduction = { 0f, 0.045f, 0.089f, 0.119f, 0.139f, 0.189f, 0.289f, 0.589f, 0.789f, 0.939f };

        /// <summary>
        /// Physical damage reduction of an armor rating (0..0.95): the reference curve above 10, 0 at or below it, and past 500 it keeps
        /// the last slope (0.1 % a point) up to the 95 % cap. NaN, infinite and negative ratings count as 0.
        /// </summary>
        public static float PhysicalDamageReduction(float rating)
        {
            float r = SanitizeArmorRating(rating);
            if (r <= ArmorCurveRating[0]) return 0f;
            int last = ArmorCurveRating.Length - 1;
            if (r >= ArmorCurveRating[last])
                return Mathf.Min(MaxPhysicalDamageReduction, ArmorCurveReduction[last] + 0.001f * (r - ArmorCurveRating[last]));
            for (int i = 1; i <= last; i++)
            {
                if (r > ArmorCurveRating[i]) continue;
                float k = (r - ArmorCurveRating[i - 1]) / (ArmorCurveRating[i] - ArmorCurveRating[i - 1]);
                return Mathf.Lerp(ArmorCurveReduction[i - 1], ArmorCurveReduction[i], k);
            }
            return ArmorCurveReduction[last];
        }

        /// <summary>
        /// Damage multiplier of armor against a hit (reference formula): 1 - reduction x (1 - penetration), with penetration clamped to
        /// 0..1, so penetration can only cancel the reduction, never add damage.
        /// </summary>
        public static double PhysicalDamageMultiplier(float rating, float penetration)
        {
            double reduction = PhysicalDamageReduction(rating);
            double pen = float.IsNaN(penetration) ? 0.0 : Mathf.Clamp01(penetration);
            return 1.0 - reduction * (1.0 - pen);
        }

        /// <summary>
        /// Maps a claimed armor rating to the rating this resolver is willing to use: NaN, plus or minus
        /// Infinity and a negative claim all become 0, which is the exact no-op. A legal claim is returned
        /// unchanged, so a huge finite rating stays huge and is handled by the ratio below instead of being
        /// clamped away.
        /// </summary>
        public static float SanitizeArmorRating(float claimedRating)
        {
            if (float.IsNaN(claimedRating) || float.IsInfinity(claimedRating) || claimedRating < 0f) return 0f;
            return claimedRating;
        }

        /// <summary>
        /// The armor rule (Docs/Design/ARMOR_RULES.md) applied to an already resolved, already guard-reduced hit:
        /// final = max(1, postGuardAmount * (1 - PhysicalDamageReduction(rating) * (1 - penetration))). A rating of 10 or less
        /// returns the same value untouched, so every zero-armor number this project balances is unchanged. The multiplier is
        /// never greater than 1, so the mitigated amount can never exceed the amount it started from. An amount that is already NaN or infinite is
        /// returned untouched rather than repaired into a valid hit: armor mitigates damage, it does not
        /// validate it, and an invalid hit still fails DamageInfo.IsValid in the authority exactly as before.
        /// Blocked, Headshot, BlockReduction, point, direction, source position, source combat id, source kind
        /// and type are carried through unchanged, and the returned Amount is the number the authority hands
        /// to IDamageable.ApplyDamage, so the reported damage and the health actually lost are one number.
        /// </summary>
        public static DamageInfo ApplyArmorRating(in DamageInfo info, float claimedRating, float penetration = 0f)
        {
            float rating = SanitizeArmorRating(claimedRating);
            if (rating <= 0f) return info;

            float amount = info.Amount;
            if (float.IsNaN(amount) || float.IsInfinity(amount)) return info;
            if (amount <= 0f) return info;   // FIX2: nothing left to mitigate; the 1.0 floor must not lift a held block

            double mitigated = (double)amount * PhysicalDamageMultiplier(rating, penetration);
            float final = mitigated >= 1.0 ? (float)mitigated : 1f;
            if (float.IsNaN(final) || float.IsInfinity(final)) final = 1f;

            return new DamageInfo(final, info.Point, info.Direction, info.SourcePosition, info.SourceCombatId,
                info.SourceKind, info.Type, info.Blocked, info.Headshot, info.BlockReduction, info.Location,
                info.ImpactPower, info.GuardBroken, info.RangedProjectile, info.GuardBladeContact, info.AttackHeight, info.MeleeGuardChecked, info.GuardShieldContact, info.GuardWeaponContact);
        }
    }

    /// <summary>Geometry queries used by ranged shots, area skills and line-of-sight checks. Melee no longer scans here: D1a swept melee lives in LocalCombatAuthority.</summary>
    public static class HitScanner
    {
        private const int MaxQueryResults = 24;
        private static readonly Collider[] _overlapBuffer = new Collider[MaxQueryResults];
        private static readonly RaycastHit[] _rayBuffer = new RaycastHit[MaxQueryResults];

        public static bool HasLineOfSight(Vector3 from, Vector3 to, LayerMask levelMask, float tolerance = 0.25f)
        {
            Vector3 delta = to - from;
            float distance = delta.magnitude;
            if (distance <= tolerance) return true;

            int hits = Physics.RaycastNonAlloc(from, delta / distance, _rayBuffer, distance - tolerance, levelMask, QueryTriggerInteraction.Ignore);
            return hits == 0;
        }

        // D1c3: the dead legacy HitScanner.CollectRangedHits (ray scan with the head-collider headshot rule) was removed:
        // nothing called it since R1b/ProjectileBlock; projectile hits and their hit location live in LocalCombatAuthority.Projectiles.

        /// <summary>Hostile entities inside a radius, nearest first, each listed once.</summary>
        public static int CollectRadialHits(Vector3 center, float radius, int instigatorId, int maxTargets,
            List<HitCandidate> output, LayerMask hitMask, LayerMask levelMask)
        {
            output.Clear();
            if (maxTargets <= 0) return 0;

            int count = Physics.OverlapSphereNonAlloc(center, Mathf.Max(0.5f, radius), _overlapBuffer, hitMask,
                QueryTriggerInteraction.Ignore);

            int accepted = 0;
            while (accepted < maxTargets)
            {
                ICombatEntity best = null;
                float bestDistance = float.MaxValue;
                Collider bestCollider = null;

                for (int i = 0; i < count; i++)
                {
                    Collider collider = _overlapBuffer[i];
                    if (collider == null) continue;

                    ICombatEntity entity = collider.GetComponentInParent<ICombatEntity>();
                    if (entity == null || entity.IsDead) continue;
                    if (entity.CombatId == instigatorId) continue;
                    if (Contains(output, entity.CombatId)) continue;

                    float distance = (entity.CombatCenter - center).magnitude;
                    if (distance > radius + 0.35f) continue;
                    if (distance >= bestDistance) continue;

                    bestDistance = distance;
                    best = entity;
                    bestCollider = collider;
                }

                if (best == null) break;

                bool headshot = best.HeadCollider != null && bestCollider == best.HeadCollider;
                output.Add(new HitCandidate(best.CombatId, bestCollider.ClosestPoint(center), headshot));
                accepted++;
            }

            return accepted;
        }

        private static bool Contains(List<HitCandidate> output, int combatId)
        {
            for (int i = 0; i < output.Count; i++)
            {
                if (output[i].TargetCombatId == combatId) return true;
            }
            return false;
        }
    }
}
