# Ember Keeper and Temple Widow in the game (1 Dec 2026, uncommitted)

Owner asked, in order: make the fireball burst a sphere (half under the floor on a floor hit), see-through, with flames instead of needles; add cloth to the mage and the rogue and bring both to Unity; "let the code move them, connect both skeletons in Unity and place them on our main map".

## Fireball burst

`Tools/Art/EmberKeeper/fireball.py`: the burst is a round fire ball centred on the contact (hot core inside a darker, thinner shell), 2.3 m across at most; the floor hides the lower half on a floor hit, a body hit shows all of it. Every burst material is see-through (alpha 0.26..0.80; Blender dithered, Unity URP Lit transparent through `materials.json` `alpha`). The 20 needle cones (up to 2.5 m long, 0.2 m wide) became broad S-curved tongues 0.95..1.35 m long with a side lick, leaving the ball in every direction and curling upward as they burn; the star of white needles became a soft halo. 6,664 triangles (was 2,996), 67 bones, FBX/GLB round trips pass. Review: [close-up video](../../Logs/acceptance/ember-keeper-animation/Fireball-Burst.mp4) (`Tools/Art/EmberKeeper/burst_video.py`), [sheet](../../Logs/acceptance/ember-keeper-animation/Fireball_Explode-Sheet.png), [keeper reel](../../Logs/acceptance/ember-keeper-animation/EmberKeeper-Animations.mp4).

## Temple Widow: travel taken out of the clips

`Tools/Art/TempleWidowMCP/root_travel.py` (after anim.py's bake, before export.py) removes the forward travel of the Hips from LeapStrike (2.90 m) and SpinSlash (3.44 m), monotonic so posture stays, and writes the per-frame curve to `SourceArt/Original/TempleWidowMCP/TempleWidowMCP-travel.json` for the enemy code. `export.py` now applies the FBX scale (Unity scale 1, metres). Unity import: `Tools/Art/TempleWidowMCP/unity_stage.py` + `import_unity.csx` (URP Lit with the aged cloth maps, holes by alpha clip; roughness maps not carried: URP keeps smoothness in a metallic alpha). Lowest point over all clips -14 mm (leap landing).

## Game integration

Reference (decoded, `D:/DarkAndDarker-decoded/pakchunk500-Windows/.../V2`): `Monster/MonsterEffect/Id_MonsterEffect_SkeletonMage` (MaxHealthAdd 50, MoveSpeedBase 100), `Id_MonsterEffect_SkeletonMage_Attack_Damage` (15 magical fire, impact 4), `..._Attack_Damage_Radius` (15 more round the impact), `ActorStatusMonster/StatusEffect/Id_ActorStatusEffect_SkeletonMage_Attack_Damage_Aoe` (fire floor, 30), `Projectile/Projectile/Id_Projectile_SkeletonMageFireball`; `Id_MonsterEffect_SkeletonRoyalGuard` (dagger skeleton, MoveSpeedBase 180, 118 HP). Not decoded: the splash radius, flight speed and arc, the fire floor's shape and duration.

- Runtime: `WeaponData.projectilePrefab / projectileSplashRadius / projectileSplashDamage`; `ProjectileVisual` flies the prefab and calls `IProjectileBurst.Burst` where the authority ends the flight; `LocalCombatAuthority.ApplyProjectileSplash`: hostile living bodies within the radius and in clear line take the splash (linear to half at the rim) and the weapon's burn; the body hit directly is skipped. `EmberKeeperFireball` implements `IProjectileBurst` (floor fire only when there is floor under the point).
- Data (`Assets/Emberdelve/Editor/EmberdelveCryptCasters.cs`, menu Emberdelve/Visual/Build Ember Keeper and Temple Widow): `Weapon_EmberKeeperFireball` (ranged, fire 15, impact 4, 13 m/s, gravity 9.81, splash 1.6 m / 15, burn 30 over 3 s: our stand-in for the fire floor), `Enemy_EmberKeeper` (50 HP, windup 1.8 s = the clip's release, cooldown 3.2 s, keeps 6..13 m, walk 0.45 / 0.6 m/s), `Enemy_TempleWidow` (60 HP, Servitor's swing for now, windup 0.45 s, 2.0 / 4.0 m/s).
- Visuals `Resources/Emberdelve/NetEnemyVisuals/EnemyVisual_EmberKeeper|TempleWidow.prefab` on the EnemyVisualDriver contract: the throw retimed onto the archer timeline (draw to 1.70 s, release 1.70..1.86 s), the uppercut onto the sword sweep window; brazier light from the Flame bone; cloth on the shared MobClothSimulation (keeper robe 12x9 grid, 54 points; widow mantle 12x5, 55 points). `EnemyData.VisualVariantFor` names both variants.
- Map: `MiniMapAssembler` places the keeper on the 2nd ordinary post of rooms 1, 5, 9 and the widow on the 1st post of rooms 3, 7; `CryptMiniMapBuilder` and `CryptMiniMap.unity` carry the assets.
- The Unity Cloth attempt of the same day was removed in favour of the project's mob cloth.

## Evidence

- Working Editor: compiles; both import scripts and the builder pass (logs above in `Logs/acceptance/ember-keeper-unity/unity-import.txt`, `Logs/acceptance/temple-widow-unity/unity-import.txt`).
- Mirror run `Logs/runs/20261201-133445-251`: EnemyArcherTests 14/14.
- Mirror run `Logs/runs/20261201-134411-224` (harness selected all 71 gates for the shared combat files; bounded to the projectile and combat rows of the verification matrix): ProjectileBallisticsTests 17/17, ProjectileSim 109/0, ProjectileBlock 210/0, RangedLocation 100/0, CombatAuthority 51/0, NetCombat 396/0; EnemySweep 225/2 fails on the Warden maul only, the same two failures as every run since `20261130-052027-941` (not this slice).
- Mirror Play, CryptMiniMap ([video](../../Logs/acceptance/crypt-casters-play/crypt-casters-play.mp4), [log](../../Logs/acceptance/crypt-casters-play/play-log.txt), review script `Tools/Art/CryptCastersPlayReview.cs`): 22 monsters, 2 keepers and 2 widows spawned with their visuals and cloth; a keeper woke at 8 m and threw 3 fireballs (no refusals; the first hit the player for 15 and burst on the body); a widow woke at 9 m, ran in and struck 3 times (22 each); both died on a lethal hit.

## Owner review 1 (same day): a caster, not an archer; no freeze; the widow's leap

- The keeper threw on the bow timeline (clip held at full draw, a 0.08 s release, the recovery at double speed: the freeze) and on the archer's flattest arc. Now a caster (`EnemyData.castLaunchAngle / castRecoverySeconds / castReleaseFraction`, `EnemyAgent.IsCaster`, `EnemyAttackPhase.CasterNormalizedTime`): the throw clip plays at its own pace (windup 1.8 s = the release at 1.80 of 3.10 s, recovery 1.22 s), the lob leaves at 24 degrees (the owner-approved overhand throw) with the speed solved for the target between 7 and 14 m/s (`WeaponData.projectileSpeedMin`, carried by the attack's charge; damage does not scale with it), its own release sound (SkillShot) and no aim strip.
- The widow fights with her own `Weapon_WidowDaggers`: `Pattern_WidowHook` (the uppercut) and `Pattern_WidowLeap` (the claw's overhead copy, windup 0.35 / active 0.20 / recovery 0.55 s, start band 2.8..4.4 m, `enemyTravel` 0..2.90 m from `TempleWidowMCP-travel.json` on the Overhead timeline, stop 0.7 m before the target). `EnemyAgent.ApplyAttackTravel` moves the root along it (walls and nav steps stop it); `ConsiderGapCloser` picks the leap three times in four when the target enters its band, so she leaps from range instead of running to arm's length. The SpinSlash is not in the game yet.
- Mirror Play (`Logs/acceptance/crypt-casters-play/`, `sheet.png`): the keeper's ball rose over the room and came down on the player (hit 15, burst); the widow leapt twice, carried 2.90 m each time, landing 1.2..1.3 m from the player, and struck.
- Known: the red attack line of a leap is drawn where the windup started and does not follow the body.

## Owner review 2: fireball sounds, the widow's trousers

- Sounds (original synthesis, `Tools/Audio/synthesize_fireball.py`, shared blocks of `sfx_dsp.py`; 3 variants each, 48 kHz mono, spectral centroid 1.7..2.1 kHz): `FireballCharge` (1.8 s: fire drawn into the hand, a swelling roar with quickening crackle, ending in the throw's whoosh; played by `EnemyVisualDriver` at the start of a caster's windup, the release adds nothing), `FireballFlight` (attached to the flying ball, stopped by the new `WorldAudio.StopAttached` when it bursts), `FireballBurst` (a low thump, a blooming roar, a thinning crackle in a stone room; heard to 48 m). In the Play recording the charge rises 1..2 s before each burst and the bursts are the loudest moments (-18 dB mean per second).
- Trousers: the mob cloth hangs a grid from one bone, and trousers fork into two legs that bend at the knee, so at first they stayed skinned. Now `export.py` cuts the legs below the knee (0.58 m, export only) into `TW_PantsLeg_L/R`, each simulated round its shin (`EmberdelveMobCloth.Spec.anchorPointsDown`: the grid is turned over so a bone that points down the cloth hangs it from its root; grid 10x7, 70 points, pinned at the knee, the cuff pulled back hardest). Above the knee the trousers stay on the skeleton.
- Checks: GameAudioTests 8/8 (`Logs/runs/20261201-145311-338`), MobClothTests 5/5 (`20261201-145700-415`), EnemyVisualQuaterniusTests: VariantFor passes with the widow counted among the original models; its 4 stride and 1 derived-mesh failures are the same as in every run since 30 Nov (`20261201-145805-450`). Enemy EditMode set and combat gates after the caster/leap code (`20261201-144520-124`): ProjectileSim, ProjectileBlock, RangedLocation, CombatAuthority, NetCombat pass; EnemySweep and 8 EditMode failures (maul, Quaternius strides and meshes, Warrior weapon) are the same as before this work; the ninth (VariantFor) was this slice's and is fixed.

## Owner review 3: the underhand throw, a higher parabola, the widow's spinning bullet

- The keeper throws overhand at 35 degrees (was 24) or underhand at 50 degrees, half and half (`EnemyData.castUnderhandAngle / castUnderhandReleaseFraction / castUnderhandChance`, `EnemyAgent.CastVariant`, state "AttackUnderhand"); at 8 m the ball rises about 1.3 m (overhand) and 2.3 m (underhand) over the hand. In a low room the lob flattens in 4 degree steps until its top clears the ceiling over the hand and over the middle of the flight by 0.4 m (`EnemyAgent.CastAngle`, at least 12 degrees).
- The widow's spinning bullet (SpinSlash) is her third attack: `Pattern_WidowSpin` with its own clip timeline (`SwingPatternData.enemyClipWindows / enemyChopLeadSeconds / enemyStateName / enemyClipSeconds`, `EnemyAttackPhase.NormalizedTime(pattern, ...)`; the clip plays at its own pace, the blades sweep through the flight 0.80..1.22 s), started from 4.4..5.6 m, carried 3.44 m by the code. Attacks without clip windows keep the shared timelines. The gap closer rolls once per band entered and picks the attack used last time half as often, so the leap and the bullet alternate.
- Mirror run `Logs/runs/20261201-152450-819` after this code: ProjectileSim, ProjectileBlock, RangedLocation, CombatAuthority, NetCombat pass; EnemySweep (maul, 2) and 8 enemy EditMode failures are exactly the ones present since 30 Nov; nothing new fails.
- Mirror Play (`Logs/acceptance/crypt-casters-play/`): the keeper in the pit hall threw underhand, underhand, overhand (no refusals; the underhand ball rose above the column tops); the widow did a spinning leap (3.44 m), another, then a leap (2.90 m).

## Owner review 4: a 6 m bullet that lands at the player and hits

- The spinning bullet's travel is the clip's curve stretched to 6 m and done by 1.10 s of the clip (`TravelCurve` with a length and a time map); its blow lasts from 0.80 s to 1.30 s (the landing, blades still out; active 0.50 s, recovery 0.70 s), and it starts from 4.6..6.7 m. From the far edge it flies 6 m; it stops 0.7 m before the player.
- Found in Play: the body reached the player only at the end of the blow (no hit), and a windup that began during the last swing's recovery kept the travel attack and spun in place at 0.7 m. Fixed: `RepickForDistance` no longer waits for the last swing to end (the pending attack is the next one), and `ApplyAttackTravel` starts a new travel when a windup follows a recovery.
- Mirror Play: both spinning leaps (started 6.5 m out, 5.8 m flown) hit the player in flight (12 each, 1.5 m apart, phase 2) and landed 0.7 m before them; the next blow at arm's length was the hook; a leap (2.90 m) hit for 23.

## Owner review 5: through the player, land behind, uppercut from the back

- The spinning bullet no longer stops at the body (`SwingPatternData.enemyPassThrough`): it flies through the player, the spinning blades cutting them, and lands behind. While it flies, the widow's colliders and the target's ignore each other (`EnemyAgent.PassThrough`), otherwise the player's controller was shoved along and she landed in front of them; hit volumes and the sweep are unaffected. It starts from 4.2..5.0 m (the leap now from 2.6..4.2 m), so it lands 1.0..1.8 m behind.
- It chains the hook uppercut (`SwingPatternData.enemyFollowUp`, `EnemyAgent.ArmFollowUp`, `EnemyBrain.ClearAttackCooldown`): when the bullet's swing ends, the hook is the next attack and the pause between attacks is skipped; she turns and winds it up at once.
- Mirror Play: the bullet hit the player in flight (15), she landed 1.2 m behind them and the uppercut hit their back (15) about 0.5 s after the landing; a leap (2.88 m) hit for 15.

## Owner review 6: "something is wrong with the bullet", recorded again

- A per-frame trace (`Logs/acceptance/crypt-casters-play/carried-trace.txt`) showed the fault: the bullet's travel had been compressed to end at 1.10 s while the clip keeps her airborne to 1.22 s, so she stopped in mid-air at 1.30 m and dropped straight down. The travel now keeps the clip's timing (push-off 0.40 s to landing 1.22 s, about 7.5 m/s); passing through, the blades still meet the player in mid-flight.
- A first bullet flew into a wall. A carried attack is now chosen only when its path is open (`EnemyAgent.TravelPathClear`: nothing of the level at body height over its length, floor at about the same height where it lands).
- The review camera had flipped round as she flew through the player; it now holds one wide, lit side view over the whole combo.
- Mirror Play: three bullets in the earlier take and one in the last flew 5.87 m, cut the player in flight (23), landed 1.1..1.2 m behind them and the uppercut hit their back (15); two leaps hit for 23 and 15. Combat gates after the pass-through code (`Logs/runs/20261201-160041-520`): ProjectileSim, CombatAuthority, NetCombat pass; EnemySweep and the 8 EditMode failures are the ones present since 30 Nov.

## Owner request: the old one-handed sword skeleton off the map

The servitor sentry (the old skeleton with the one-handed sword, `CryptDemoSentry.prefab`) held every ordinary post that no archer, ember keeper, temple widow or bell keeper took. At the owner's request (1 Dec) `MiniMapAssembler` leaves those posts empty (`raiseServitors`, off by default; on brings it back). The boss, archers, bell keepers, ember keepers and temple widows are unchanged. This is not yet checked in Play.

## Open

- The keeper has only the slow staff walk (0.26 m/s), the widow no walk (she patrols on the sprint at half rate); no keeper flinch clip (Hit plays Idle); the keeper's throw choice is random (no rule for the distance yet).
- Splash and burn not yet seen in Play on a second body; no fire floor area (burn status instead); network raid presentation of the fireball not checked.
