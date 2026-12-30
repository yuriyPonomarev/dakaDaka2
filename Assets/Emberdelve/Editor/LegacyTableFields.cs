#if UNITY_EDITOR
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Level;
using Unity.Mathematics;

namespace Emberdelve.EditorTools
{
    internal sealed partial class LegacyTableImporter
    {
        private void Copy(ref MiniMapBlob d, DakaDaka.CryptDemo.MiniMapModuleData s)
        {
            Reference(ref d.ContentId, s);
            Reference(ref d.Module, s.GetComponent<DungeonModuleDefinition>());
            StringValue(ref d.moduleId, s.moduleId);
            Value(ref d.role, (int)s.role);
            Value(ref d.usableSockets, s.usableSockets);
            Value(ref d.wallHeight, s.wallHeight);
            Rows(ref d.lamps, s.lamps, Copy);
            Rows(ref d.pools, s.pools, Copy);
            Rows(ref d.shafts, s.shafts, Copy);
            Rows(ref d.posts, s.posts, Copy);
            Rows(ref d.chests, s.chests, Vector);
            Value(ref d.hasStart, s.hasStart);
            Vector(ref d.start, s.start);
            Value(ref d.hasExit, s.hasExit);
            Vector(ref d.exit, s.exit);
            Value(ref d.exitYaw, s.exitYaw);
        }

        private void Copy(ref LayoutBlob d, Emberdelve.Level.DungeonLayoutData s)
        {
            Reference(ref d.ContentId, s);
            StringValue(ref d.levelName, s.levelName);
            Value(ref d.gridWidth, s.gridWidth);
            Value(ref d.gridHeight, s.gridHeight);
            Value(ref d.cellSize, s.cellSize);
            Value(ref d.wallHeight, s.wallHeight);
            Value(ref d.wallThickness, s.wallThickness);
            Vector(ref d.origin, s.origin);
            Value(ref d.floorThickness, s.floorThickness);
            Value(ref d.ceilingThickness, s.ceilingThickness);
            Rows(ref d.rooms, s.rooms, Copy);
            Rows(ref d.corridors, s.corridors, Copy);
            Cell(ref d.playerStartCell, s.playerStartCell);
            Cell(ref d.extractionCell, s.extractionCell);
            Rows(ref d.playerSpawns, s.playerSpawns, Cell);
            Rows(ref d.lootSpawns, s.lootSpawns, Copy);
            Rows(ref d.enemySpawns, s.enemySpawns, Copy);
            Rows(ref d.torches, s.torches, Copy);
            Rows(ref d.chestSpawns, s.chestSpawns, Copy);
        }

        private void Copy(ref FloorBlob d, Emberdelve.Level.DungeonModuleCatalog s)
        {
            Reference(ref d.ContentId, s);
            Rows(ref d.modules, s.Modules, Reference);
        }

        private void Copy(ref ModuleBlob d, Emberdelve.Level.DungeonModuleDefinition s)
        {
            Reference(ref d.ContentId, s);
            CheckModule(s);
            StringValue(ref d.moduleId, s.ModuleId);
            Value(ref d.kind, (int)s.Kind);
            Value(ref d.availableSockets, (int)s.AvailableSockets);
            Value(ref d.widthCells, s.WidthCells);
            Value(ref d.heightCells, s.HeightCells);
            Anchor(ref d.northSocket, s.Socket(DungeonModuleSockets.North));
            Anchor(ref d.eastSocket, s.Socket(DungeonModuleSockets.East));
            Anchor(ref d.southSocket, s.Socket(DungeonModuleSockets.South));
            Anchor(ref d.westSocket, s.Socket(DungeonModuleSockets.West));
            Anchor(ref d.playerSpawnAnchor, s.PlayerSpawnAnchor);
        }

        private void Copy(ref ItemIndexBlob d, Emberdelve.Items.ItemCatalog s)
        {
            Reference(ref d.ContentId, s);
            Rows(ref d.items, s.Items, Reference);
            Rows(ref d.affixes, s.Affixes, Reference);
        }

        private void Copy(ref ItemVisualCatalogBlob d, Emberdelve.Items.ItemVisualCatalog s)
        {
            Reference(ref d.ContentId, s);
            Rows(ref d.entries, s.entries, Copy);
        }

        private void Copy(ref AffixDefinitionBlob d, Emberdelve.Data.AffixDefinition s)
        {
            Reference(ref d.ContentId, s);
            StringValue(ref d.id, s.id);
            StringValue(ref d.displayName, s.displayName);
            Value(ref d.statKey, (int)s.statKey);
            Value(ref d.minValue, s.minValue);
            Value(ref d.maxValue, s.maxValue);
            Value(ref d.step, s.step);
            Value(ref d.weight, s.weight);
            Value(ref d.allowedCategories, (int)s.allowedCategories);
        }

        private void Copy(ref AttributeCurveProfileBlob d, Emberdelve.Data.AttributeCurveProfile s)
        {
            Reference(ref d.ContentId, s);
            Rows(ref d.movement, s.movement, Copy);
            Rows(ref d.action, s.action, Copy);
            Rows(ref d.interaction, s.interaction, Copy);
            Rows(ref d.skillCooldown, s.skillCooldown, Copy);
            Rows(ref d.skillPower, s.skillPower, Copy);
        }

        private void Copy(ref CharacterClassBlob d, Emberdelve.Data.CharacterClassData s)
        {
            Reference(ref d.ContentId, s);
            StringValue(ref d.classId, s.classId);
            StringValue(ref d.displayName, s.displayName);
            StringValue(ref d.description, s.description);
            ColorValue(ref d.accentColor, s.accentColor);
            Reference(ref d.characterVisual, s.characterVisual);
            Value(ref d.strength, s.strength);
            Value(ref d.dexterity, s.dexterity);
            Value(ref d.constitution, s.constitution);
            Value(ref d.intelligence, s.intelligence);
            Value(ref d.wisdom, s.wisdom);
            Value(ref d.charisma, s.charisma);
            Value(ref d.maxHealth, s.maxHealth);
            Value(ref d.healthRegenPerSecond, s.healthRegenPerSecond);
            Value(ref d.regenDelay, s.regenDelay);
            Value(ref d.maxMana, s.maxMana);
            Value(ref d.manaRegenPerSecond, s.manaRegenPerSecond);
            Value(ref d.manaRegenDelay, s.manaRegenDelay);
            Reference(ref d.attributeCurveProfile, s.attributeCurveProfile);
            Value(ref d.moveSpeed, s.moveSpeed);
            Value(ref d.sprintSpeed, s.sprintSpeed);
            Value(ref d.crouchSpeed, s.crouchSpeed);
            Value(ref d.jumpHeight, s.jumpHeight);
            Value(ref d.standHeight, s.standHeight);
            Value(ref d.crouchHeight, s.crouchHeight);
            Value(ref d.standEyeHeight, s.standEyeHeight);
            Value(ref d.crouchEyeHeight, s.crouchEyeHeight);
            Reference(ref d.primaryWeapon, s.primaryWeapon);
            Reference(ref d.offhandShield, s.offhandShield);
            Reference(ref d.secondaryWeapon, s.secondaryWeapon);
            Rows(ref d.activeSkills, s.activeSkills, Reference);
            Rows(ref d.passiveSkills, s.passiveSkills, Reference);
            Rows(ref d.startingItems, s.startingItems, Reference);
            Rows(ref d.startingItemCounts, s.startingItemCounts, Scalar);
            Value(ref d.startingReserveAmmo, s.startingReserveAmmo);
            Value(ref d.maxReserveAmmo, s.maxReserveAmmo);
            Value(ref d.secondaryStartingReserveAmmo, s.secondaryStartingReserveAmmo);
            Value(ref d.secondaryMaxReserveAmmo, s.secondaryMaxReserveAmmo);
            Value(ref d.blockReduction, s.blockReduction);
            Value(ref d.blockArc, s.blockArc);
            Value(ref d.guardSpeedMultiplier, s.guardSpeedMultiplier);
        }

        private void Copy(ref CombatFlowTuningBlob d, Emberdelve.Data.CombatFlowTuning s)
        {
            Value(ref d.Present, s != null);
            if (s == null) return;
            Value(ref d.guardBreakReductionScale, s.guardBreakReductionScale);
            Value(ref d.guardStaggerSeconds, s.guardStaggerSeconds);
            Value(ref d.guardStaggerMoveMultiplier, s.guardStaggerMoveMultiplier);
            Value(ref d.guardReadySeconds, s.guardReadySeconds);
            Value(ref d.blockReactionWeakSeconds, s.blockReactionWeakSeconds);
            Value(ref d.blockReactionMidSeconds, s.blockReactionMidSeconds);
            Value(ref d.blockReactionHeavySeconds, s.blockReactionHeavySeconds);
            Value(ref d.blockReactionMidRatio, s.blockReactionMidRatio);
            Value(ref d.blockReactionHeavyRatio, s.blockReactionHeavyRatio);
            Value(ref d.blockReactionMoveMultiplier, s.blockReactionMoveMultiplier);
            Value(ref d.deflectedSeconds, s.deflectedSeconds);
            Value(ref d.deflectedTwoHandedSeconds, s.deflectedTwoHandedSeconds);
            Value(ref d.deflectedMoveMultiplier, s.deflectedMoveMultiplier);
            Value(ref d.swingTurnCeilingDegPerSec, s.swingTurnCeilingDegPerSec);
            Value(ref d.horizontalHeight, (int)s.horizontalHeight);
            Value(ref d.overheadHeight, (int)s.overheadHeight);
            Value(ref d.thrustHeight, (int)s.thrustHeight);
            Value(ref d.bladeHeightTolerance, s.bladeHeightTolerance);
            Value(ref d.shieldHeightTolerance, s.shieldHeightTolerance);
            Value(ref d.guardHighPitchDegrees, s.guardHighPitchDegrees);
            Value(ref d.guardLowPitchDegrees, s.guardLowPitchDegrees);
            Value(ref d.guardEnduranceMax, s.guardEnduranceMax);
            Value(ref d.guardEnduranceRegenPerSecond, s.guardEnduranceRegenPerSecond);
            Value(ref d.guardEnduranceRegenDelay, s.guardEnduranceRegenDelay);
            Value(ref d.guardBlockCostBase, s.guardBlockCostBase);
            Value(ref d.guardBlockCostPerImpact, s.guardBlockCostPerImpact);
            Value(ref d.commitSwingAim, s.commitSwingAim);
        }

        private void Copy(ref EnemyBlob d, Emberdelve.Data.EnemyData s)
        {
            Reference(ref d.ContentId, s);
            StringValue(ref d.enemyId, s.enemyId);
            StringValue(ref d.displayName, s.displayName);
            Value(ref d.isElite, s.isElite);
            Value(ref d.maxHealth, s.maxHealth);
            Reference(ref d.attackWeapon, s.attackWeapon);
            Value(ref d.attackRange, s.attackRange);
            Value(ref d.attackWindup, s.attackWindup);
            Value(ref d.attackCooldown, s.attackCooldown);
            Value(ref d.attackTelegraphHeight, s.attackTelegraphHeight);
            Value(ref d.attackTelegraphCone, s.attackTelegraphCone);
            ColorValue(ref d.telegraphColor, s.telegraphColor);
            Value(ref d.rangedMinDistance, s.rangedMinDistance);
            Value(ref d.rangedMaxDistance, s.rangedMaxDistance);
            Value(ref d.rangedFleeDistance, s.rangedFleeDistance);
            Value(ref d.castLaunchAngle, s.castLaunchAngle);
            Value(ref d.castRecoverySeconds, s.castRecoverySeconds);
            Value(ref d.castReleaseFraction, s.castReleaseFraction);
            Value(ref d.castUnderhandAngle, s.castUnderhandAngle);
            Value(ref d.castUnderhandReleaseFraction, s.castUnderhandReleaseFraction);
            Value(ref d.castUnderhandChance, s.castUnderhandChance);
            Value(ref d.ringsAlarm, s.ringsAlarm);
            Value(ref d.alarmInterval, s.alarmInterval);
            Value(ref d.alarmSafeDistance, s.alarmSafeDistance);
            Value(ref d.wakeDurationOverride, s.wakeDurationOverride);
            Value(ref d.meleeRetreatDistance, s.meleeRetreatDistance);
            Value(ref d.meleeRetreatSpeed, s.meleeRetreatSpeed);
            Value(ref d.patrolSpeed, s.patrolSpeed);
            Value(ref d.chaseSpeed, s.chaseSpeed);
            Value(ref d.patrolRadius, s.patrolRadius);
            Value(ref d.turnRate, s.turnRate);
            Value(ref d.sightRange, s.sightRange);
            Value(ref d.sightCone, s.sightCone);
            Value(ref d.hearingRange, s.hearingRange);
            Value(ref d.memoryDuration, s.memoryDuration);
            Value(ref d.investigateTime, s.investigateTime);
            Value(ref d.blockReduction, s.blockReduction);
            Value(ref d.blockArcDegrees, s.blockArcDegrees);
            Value(ref d.blockRange, s.blockRange);
            Value(ref d.staggerImpactResist, s.staggerImpactResist);
            Value(ref d.staggerSeconds, s.staggerSeconds);
            Value(ref d.staggerImmunitySeconds, s.staggerImmunitySeconds);
            Value(ref d.staggerEndurance, s.staggerEndurance);
            Value(ref d.staggerEnduranceRecoverSeconds, s.staggerEnduranceRecoverSeconds);
            Reference(ref d.dropTable, s.dropTable);
            Rows(ref d.lootTable, s.lootTable, Reference);
            Value(ref d.lootRolls, s.lootRolls);
            Value(ref d.lootDropChance, s.lootDropChance);
            Reference(ref d.bodyMaterial, s.bodyMaterial);
            ColorValue(ref d.eliteTint, s.eliteTint);
        }

        private void Copy(ref HitLocationTableBlob d, Emberdelve.Data.HitLocationTable s)
        {
            Reference(ref d.ContentId, s);
            Value(ref d.head, s.head);
            Value(ref d.body, s.body);
            Value(ref d.arms, s.arms);
            Value(ref d.hands, s.hands);
            Value(ref d.legs, s.legs);
            Value(ref d.feet, s.feet);
        }

        private void Copy(ref ItemBlob d, Emberdelve.Data.ItemData s)
        {
            Reference(ref d.ContentId, s);
            StringValue(ref d.itemId, s.itemId);
            StringValue(ref d.displayName, s.displayName);
            StringValue(ref d.description, s.description);
            Cell(ref d.gridFootprint, s.gridFootprint);
            Value(ref d.maxStack, s.maxStack);
            Value(ref d.equipSlot, (int)s.equipSlot);
            Reference(ref d.grantedWeapon, s.grantedWeapon);
            Rows(ref d.statModifiers, s.statModifiers, Copy);
            Rows(ref d.attributeBonuses, s.attributeBonuses, Copy);
            Value(ref d.kind, (int)s.kind);
            Value(ref d.value, s.value);
            Value(ref d.healAmount, s.healAmount);
            Value(ref d.ammoGrant, s.ammoGrant);
            StringValue(ref d.ammoWeaponId, s.ammoWeaponId);
            Value(ref d.moveSpeedPenalty, s.moveSpeedPenalty);
            Value(ref d.consumableUseKind, (int)s.consumableUseKind);
            Value(ref d.useChannelSeconds, s.useChannelSeconds);
            Value(ref d.healOverTimeSeconds, s.healOverTimeSeconds);
            ColorValue(ref d.iconColor, s.iconColor);
            Reference(ref d.worldMaterial, s.worldMaterial);
            Vector(ref d.worldSize, s.worldSize);
        }

        private void Copy(ref LootTableBlob d, Emberdelve.Data.LootTable s)
        {
            Reference(ref d.ContentId, s);
            StringValue(ref d.tableId, s.tableId);
            Rows(ref d.entries, s.entries, Copy);
            Rows(ref d.affixCatalog, s.affixCatalog, Reference);
            Rows(ref d.rarityLadder, s.rarityLadder, Copy);
            Value(ref d.maxRolls, s.maxRolls);
            Value(ref d.guaranteeFirstEntry, s.guaranteeFirstEntry);
            Value(ref d.nothingWeight, s.nothingWeight);
        }

        private void Copy(ref SkillBlob d, Emberdelve.Data.SkillData s)
        {
            Reference(ref d.ContentId, s);
            StringValue(ref d.skillId, s.skillId);
            StringValue(ref d.displayName, s.displayName);
            StringValue(ref d.description, s.description);
            ColorValue(ref d.iconColor, s.iconColor);
            Value(ref d.slot, (int)s.slot);
            Value(ref d.effect, (int)s.effect);
            Value(ref d.manaCost, s.manaCost);
            Value(ref d.cooldownSeconds, s.cooldownSeconds);
            Value(ref d.requiresRangedWeapon, s.requiresRangedWeapon);
            Value(ref d.requiresMeleeWeapon, s.requiresMeleeWeapon);
            Value(ref d.consumesAmmoPerProjectile, s.consumesAmmoPerProjectile);
            Value(ref d.radius, s.radius);
            Value(ref d.maxTargets, s.maxTargets);
            Value(ref d.dashDistance, s.dashDistance);
            Value(ref d.dashDuration, s.dashDuration);
            Value(ref d.projectileCount, s.projectileCount);
            Value(ref d.spreadDegrees, s.spreadDegrees);
            Value(ref d.projectileMaxTargets, s.projectileMaxTargets);
            Value(ref d.projectileSpeedMultiplier, s.projectileSpeedMultiplier);
            Value(ref d.projectileGravityMultiplier, s.projectileGravityMultiplier);
            Value(ref d.damageMultiplier, s.damageMultiplier);
            Value(ref d.flatDamage, s.flatDamage);
            Value(ref d.targetStatus, (int)s.targetStatus);
            Value(ref d.targetStatusDuration, s.targetStatusDuration);
            Value(ref d.targetStatusMagnitude, s.targetStatusMagnitude);
            Value(ref d.affectsSelf, s.affectsSelf);
            Value(ref d.selfStatus, (int)s.selfStatus);
            Value(ref d.selfStatusDuration, s.selfStatusDuration);
            Value(ref d.selfStatusMagnitude, s.selfStatusMagnitude);
            Rows(ref d.modifiers, s.modifiers, Copy);
        }

        private void Copy(ref SkillPoolBlob d, Emberdelve.Data.SkillPool s)
        {
            Reference(ref d.ContentId, s);
            Rows(ref d.universalActives, s.universalActives, Reference);
            Rows(ref d.universalPassives, s.universalPassives, Reference);
        }

        private void Copy(ref SwingPatternBlob d, Emberdelve.Data.SwingPatternData s)
        {
            Reference(ref d.ContentId, s);
            StringValue(ref d.patternId, s.patternId);
            Value(ref d.kind, (int)s.kind);
            Value(ref d.windupTime, s.windupTime);
            Value(ref d.activeTime, s.activeTime);
            Value(ref d.recoveryTime, s.recoveryTime);
            Value(ref d.wallRecoilTime, s.wallRecoilTime);
            Value(ref d.damageMultiplier, s.damageMultiplier);
            Value(ref d.impactPowerScale, s.impactPowerScale);
            Value(ref d.windupMoveMultiplier, s.windupMoveMultiplier);
            Value(ref d.activeMoveMultiplier, s.activeMoveMultiplier);
            Value(ref d.recoveryMoveMultiplier, s.recoveryMoveMultiplier);
            Value(ref d.maxTargets, s.maxTargets);
            Rows(ref d.strikeStarts, s.strikeStarts, Scalar);
            Value(ref d.enemyStartDistance, (float2)s.enemyStartDistance);
            Curve(ref d.enemyTravel, s.enemyTravel);
            Value(ref d.enemyTravelStop, s.enemyTravelStop);
            Value(ref d.enemyPassThrough, s.enemyPassThrough);
            Value(ref d.enemyFollowUp, s.enemyFollowUp);
            Value(ref d.enemyClipWindows, (float4)s.enemyClipWindows);
            Value(ref d.enemyChopLeadSeconds, s.enemyChopLeadSeconds);
            StringValue(ref d.enemyStateName, s.enemyStateName);
            Value(ref d.enemyClipSeconds, s.enemyClipSeconds);
            Value(ref d.reachScale, s.reachScale);
            Value(ref d.reachInset, s.reachInset);
            Value(ref d.sweepRadius, s.sweepRadius);
            Value(ref d.contactWindow, s.contactWindow);
            Reference(ref d.trailMaterial, s.trailMaterial);
            Value(ref d.offSideStart, s.offSideStart);
            Value(ref d.crossBodyCut, s.crossBodyCut);
            Vector(ref d.restBase, s.restBase);
            Value(ref d.restYaw, s.restYaw);
            Value(ref d.restPitch, s.restPitch);
            Value(ref d.restRoll, s.restRoll);
            Rows(ref d.keys, s.keys, Copy);
        }

        private void Copy(ref WeaponBlob d, Emberdelve.Data.WeaponData s)
        {
            Reference(ref d.ContentId, s);
            StringValue(ref d.weaponId, s.weaponId);
            StringValue(ref d.displayName, s.displayName);
            Value(ref d.kind, (int)s.kind);
            Value(ref d.baseDamage, s.baseDamage);
            Value(ref d.damageType, (int)s.damageType);
            Value(ref d.finesse, s.finesse);
            Value(ref d.windupTime, s.windupTime);
            Value(ref d.activeWindow, s.activeWindow);
            Value(ref d.recoveryTime, s.recoveryTime);
            Value(ref d.cooldown, s.cooldown);
            Value(ref d.reach, s.reach);
            Value(ref d.arcAngle, s.arcAngle);
            Value(ref d.hitSphereRadius, s.hitSphereRadius);
            Rows(ref d.swingPatterns, s.swingPatterns, Reference);
            Rows(ref d.comboSteps, s.comboSteps, Copy);
            Value(ref d.comboWindow, s.comboWindow);
            Value(ref d.comboFinisherRecovery, s.comboFinisherRecovery);
            Rows(ref d.impactZones, s.impactZones, Copy);
            Value(ref d.hitSlowMultiplier, s.hitSlowMultiplier);
            Value(ref d.hitSlowDuration, s.hitSlowDuration);
            Value(ref d.hitDotKind, (int)s.hitDotKind);
            Value(ref d.hitDotDamage, s.hitDotDamage);
            Value(ref d.hitDotDuration, s.hitDotDuration);
            Value(ref d.heldMoveSpeedPenalty, s.heldMoveSpeedPenalty);
            Value(ref d.impactPower, s.impactPower);
            Value(ref d.impactResist, s.impactResist);
            Value(ref d.guardMoveMultiplier, s.guardMoveMultiplier);
            Value(ref d.rangedGuardShape, (int)s.rangedGuardShape);
            Value(ref d.impactGuard, s.impactGuard);
            Value(ref d.impactGuardDuration, s.impactGuardDuration);
            Value(ref d.impactGuardResistance, s.impactGuardResistance);
            Value(ref d.impactGuardRearmDelay, s.impactGuardRearmDelay);
            Value(ref d.canRiposte, s.canRiposte);
            Value(ref d.riposteWindow, s.riposteWindow);
            Value(ref d.riposteDamageMultiplier, s.riposteDamageMultiplier);
            Value(ref d.parryBladeRegion, (float2)s.parryBladeRegion);
            Rows(ref d.riposteSwingPatterns, s.riposteSwingPatterns, Scalar);
            Value(ref d.riposteStrikeGap, s.riposteStrikeGap);
            Value(ref d.twoHanded, s.twoHanded);
            Value(ref d.isUnarmed, s.isUnarmed);
            StringValue(ref d.ammoDisplayName, s.ammoDisplayName);
            Value(ref d.rangedRange, s.rangedRange);
            Value(ref d.projectileSpeed, s.projectileSpeed);
            Value(ref d.projectileRadius, s.projectileRadius);
            Value(ref d.projectileLength, s.projectileLength);
            Reference(ref d.projectileTrailMaterial, s.projectileTrailMaterial);
            Reference(ref d.recoveredAmmo, s.recoveredAmmo);
            Value(ref d.armorPenetration, s.armorPenetration);
            Value(ref d.drawTime, s.drawTime);
            Value(ref d.drawMoveMultiplier, s.drawMoveMultiplier);
            Value(ref d.reloadMoveMultiplier, s.reloadMoveMultiplier);
            Value(ref d.releaseRecoverySeconds, s.releaseRecoverySeconds);
            Value(ref d.minChargeToFire, s.minChargeToFire);
            Value(ref d.minChargeDamageScale, s.minChargeDamageScale);
            Value(ref d.magazineSize, s.magazineSize);
            Value(ref d.reloadTime, s.reloadTime);
            Value(ref d.reloadWhileHeld, s.reloadWhileHeld);
            Value(ref d.falloffStartRange, s.falloffStartRange);
            Value(ref d.falloffEndRange, s.falloffEndRange);
            Value(ref d.falloffMinScale, s.falloffMinScale);
            Value(ref d.projectileGravity, s.projectileGravity);
            Value(ref d.projectileMaxFlightTime, s.projectileMaxFlightTime);
            Rows(ref d.projectileFalloff, s.projectileFalloff, Copy);
            Reference(ref d.projectilePrefab, s.projectilePrefab);
            Value(ref d.projectileSpeedMin, s.projectileSpeedMin);
            Value(ref d.projectileSplashRadius, s.projectileSplashRadius);
            Value(ref d.projectileSplashDamage, s.projectileSplashDamage);
            Value(ref d.defenseRole, (int)s.defenseRole);
            Value(ref d.capabilities, (int)s.capabilities);
            Value(ref d.blockReductionOverride, s.blockReductionOverride);
            Value(ref d.blockArcOverride, s.blockArcOverride);
            Reference(ref d.shaftMaterial, s.shaftMaterial);
            Reference(ref d.edgeMaterial, s.edgeMaterial);
            Reference(ref d.gripMaterial, s.gripMaterial);
        }

        private void Copy(ref NavBlob d, Emberdelve.Core.NavGridData s)
        {
            Reference(ref d.ContentId, s);
            Grid(ref d, s);
        }

        private void Grid(ref NavBlob d, NavGridData s)
        {
            Value(ref d.width, s.width);
            Value(ref d.height, s.height);
            Value(ref d.cellSize, s.cellSize);
            Vector(ref d.origin, s.origin);
            Value(ref d.navPlaneHeight, s.navPlaneHeight);
            StringValue(ref d.mask, s.mask);
            Rows(ref d.surfaceHeights, s.surfaceHeights, Scalar);
            Rows(ref d.surfaceLinks, s.surfaceLinks, Scalar);
        }

        private void Copy(ref ContactPathBlob d, Emberdelve.Combat.WeaponContactPath s)
        {
            Value(ref d.Present, s != null);
            if (s == null) return;
            StringValue(ref d.weapon, s.weapon);
            StringValue(ref d.pattern, s.pattern);
            Value(ref d.radius, s.radius);
            Rows(ref d.bases, s.bases, Vector);
            Rows(ref d.tips, s.tips, Vector);
            Rows(ref d.leftBases, s.leftBases, Vector);
            Rows(ref d.leftTips, s.leftTips, Vector);
            Value(ref d.fixedAim, s.fixedAim);
            Value(ref d.axeBody, s.axeBody);
        }
    }
}
#endif
