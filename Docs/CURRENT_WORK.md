# DakaDaka - current work

12 декабря в пайплайн анимации добавлены [исполнитель](../.agents/skills/dakadaka-animation-executor/SKILL.md) и независимый [режиссёр анимации](../.agents/skills/dakadaka-animation-art-director/SKILL.md). Исполнитель передаёт MP4 каждой версии, координатор публикует замечания режиссёра в текущем чате до правок, режиссёр проверяет новое видео.

В пилоте Warrior guard в Solo на seed 11 независимый режиссёр вернул E01 после [r01](../Logs/acceptance/animation-director-pilot-20261212/Warrior-guard-r01.mp4). Увеличение фрагмента записи в [r02](../Logs/acceptance/animation-director-pilot-20261212/Warrior-guard-r02.mp4) не дало нужного ракурса. E01 закрыт после [новой записи r03](../Logs/acceptance/animation-director-pilot-20261212/fixed-capture/Warrior-guard-fixed-r03.mp4) с неподвижной боковой камеры, 51 кадр при 30 кадрах/с.

M01 остаётся в следующем срезе Warrior guard. На 0,667–0,700 с при подъёме щита обе ступни оказываются носками под тазом. Сохранить опорную стопу до переноса веса и проверить движение тем же неподвижным планом.

13 декабря в независимом отсмотре Archer и Warrior сверены 66 строк, включая 3 исключённые ветки. После досъёмок закрыты XSHOT01, NETW01, DIRVIEW01 и EUTIL01. После пересмотра J1 открыты девять правок. Приоритет P1 у четырёх — FIST01 (два принятых удара кулаком без движения рук), UTIL01 (питьё и бинтование в Solo), CLOTH01 (накидки скрыты на обоих героях) и SHIELD01 (левая рука Warrior проходит сквозь щит). M01 остаётся в назначенной правке Warrior guard. [Отчёт, матрица и видео](Reviews/PLAYER_ANIMATION_ART_REVIEW_20261212.md)

## 12 декабря · опора стопы при ходьбе

Визуальная коррекция `608c34888479aca89a9752103c874283b906ac03` уменьшила измеренное скольжение обеих ног Warrior и Archer на ровной полосе W/D. Подробные четыре сравнения, остаточный пик Archer, проверки и видео — в [отчёте](Reviews/WALK_CONTACT_20261212.md). Оценка владельцем, лестницы и наклон остаются открытыми.

1. Исследовать существующее переключение Warrior Walk → Run при входе в guard: в парных записях до и после обе стопы кратко отрываются от пола. Это связано с уже открытой отдельной правкой guard на чистом риге.
2. Сохранить оставшиеся приоритеты ниже: оценку походки владельцем, правую руку Archer у тетивы, скорость диагонали рапиры и остановку первого этажа на seed 11.
3. Squire Royale, боты и серверное сохранение следуют после предыдущих требований.


## 11 декабря · походка Warrior и Archer

Локальная правка походки 9b74ce143 проверена в Solo и с другого сетевого клиента. На ровном W у Warrior появился поворот плеч 9,46° при ходе глаз 6,50 см. Частота Archer снизилась с 2,32 до 1,99 цикла/с при прежних 5,245 м/с. На боковом шаге сохранилась опора 48/48; удерживаемый лук и кисти движутся вместе. Полный заряд, выстрел и кант 45° подтверждены в Solo. [Видео, тесты и ограничения](Reviews/WALKING_POLISH_20261211.md) · [Исходная проверка походки](Reviews/WALKING_REVIEW_20261211.md) · [Руки и крипта](Reviews/ROADMAP_CONTINUATION_20261211.md)

1. Остаются оценка роликов владельцем, скольжение левой стопы в отдельных фазах и проверка лестницы и наклона.
2. По Warrior guard по-прежнему выделить отдельную правку на чистом риге. Проверить треугольники контакта и положение плеча, локтя и кисти с тика 39 первого удара.
3. Вернуться к правой руке Archer у тетивы, скорости диагонали рапиры и причине остановки первого этажа на seed 11. Squire Royale, боты и серверное сохранение следуют после предыдущих требований.

Updated 26 November 2026. The ONLY development checkout is `C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff`. Legacy `../DakaDaka` is read-only; `../DakaDaka_ci` is the disposable verification mirror. Keep the user's primary Editor open. Reviews use isolated saves and owned mirror Editors; record/deliver MP4 with game audio.

On 28 November, realistic low-poly became the project standard for models and animations. The [anatomy and review rules](AI-Pipeline/ASSET_STANDARDS.md#realistic-low-poly-and-anatomy) include the BodyParts3D reference and attribution.

Character motion agents now start from the [external motion rules](AI-Pipeline/ASSET_STANDARDS.md#анимация-персонажей-из-внешних-источников). The [free KinemIQ walk trial on skeleton v4](Art/AI_CHARACTER_ANIMATION.md#проверенная-бесплатная-примерка-на-скелете-v4) includes a re-imported clip and a two-view preview.

## Reference animation rules and skills (7 Dec, committed)

- **What was studied.** The owner asked for every reference character animation to be studied and rules and skills drawn from it. The inventory on D: covers 2,039 montages and 3,041 sequences (`D:/DarkAndDarker-study/AnimInventory/`).
- **Rules.** [Reference animation rules](Art/REFERENCE_ANIMATION_RULES.md), linked from AGENTS.md, `.claude/rules` and `.cursor/rules`.
- **Skills.** Four new skills: `dakadaka-reference-timing`, `dakadaka-motion-qa`, `dakadaka-weapon-body-port`, `dakadaka-mob-animation`. `dakadaka-combat-animation` gained a step 0. All are in the registry, with `.claude/skills` junctions, including the two older animation skills.
- **Tools.** New in `Tools/DarkerReference`: `anim_inventory.py`, `timing_card.py`, `motion_qa.py`, `aim_offset_study.py` (README section).
- **Checks.**
  - The tools were run against the export on D:.
  - The links resolve.
  - No Unity run: no game code changed. The planner selects everything only because the new Python tools are unmapped.
- **Gaze lean on other players' bodies (owner, option b: as far as the reference).**
  - What it does: other players' and bots' bodies now lean their pelvis and spine towards the view, with the reference's shares, the feet kept planted.
  - Code: `Runtime/Player/BodyAimOffset.cs`, `RemoteWeaponPresentation.LeanWithGaze`. Back, the owner chose the halfway between (a) our 30° with the rest in the neck and (b) the reference's lean: the trunk gives the neck half of what lies past −30° (`TrunkBackGivenUp`) and never bends past −45° (`HumanJointRanges`, was −30, −60 under (b)); weapon keys keep −30 (`KeyTrunkBack`).
  - How the hands stay on the weapon: after the lean, the pose's frame is the level frame carried by the bone the arms hang from (as the reference's arms ride on spine_03). The elbow hints, the chest frame the arms read and a utility item's place go with it. The pelvis leans back only as far as the hips' range allows, measured after the legs are re-solved; the lower spine takes the rest. Details: [the weapon-body-port skill](../.agents/skills/dakadaka-weapon-body-port/SKILL.md#наклон-за-взглядом).
  - Checks: `BodyAimOffsetTests`; a look sweep (0 → +85 → −85, up to 130°/s, standing and in guard) in the anatomy audit, so `AnatomyRangeTests` cover it; outside renders `OURS_*_Look` (`ExportLookWithFramesBatch`).
  - Results:
    - Full `Emberdelve.Tests.Visual` run `Logs/runs/20261207-052917-284` (ci2): 371 tests, 12 failed. These are the same 12 that fail in the 6 Dec baseline `20261206-225920-982`. With the halfway lean: `Logs/runs/20261207-100915-442` (DakaDaka_ci), the same 371 and 12, and the same single look contact.
    - Halfway lean at +85 (Warrior, ready): pelvis 31° back, the trunk from the pelvis 45° back from its level pose (54 under (b)), the neck 8.6°, the face at 84.9°. At +45 nothing is cut.
    - `BodyAimOffsetTests` 5/5. `BodiesTurnTheirHandsWithoutFlips` passes, the look included.
    - The look sweep adds no joint-range fault. Before the fixes it added hip −42°, SpineSide 50°, arm roll 99–179°, wrist faults, hand flips, and a bow 43 cm off the hand.
    - One look contact remains: the free left hand brushes the left thigh, 2.9 cm, for 3 frames while bowing to −85. It is gone once the bow is held.
    - Renders and a 30 fps video: `Logs/review/look-gaze-20261207/` (from the review mirror's `class-model-clips/OURS_*_Look`).
  - **The riposte's head contact: fixed (7 Dec, committed).** It was the crossguard's end (8 cm across the blade) entering the Warrior's helmet in the wind-up, 1.1-1.4 cm for 4-5 frames from 0.217 s.
    - The audit's depth (`EmberdelveBodyContacts.DepthBehind`) now counts only vertices inside the other part: inside its bounds, with an odd number of crossings on 2 of 3 rays. The 49.6 cm reading (the blade's far end against the open neck rim) is gone.
    - `RemoteWeaponPresentation.CarryTo(..., keepOffHead: true)`, on the key path only, checks the weapon as the solved hand holds it. The rooms off the head's 26-plane shell (`HeadVolume`) are 0.5 cm for the weapon's own vertices (`OutlineOf`), 3.5 cm for the fist and 2 cm for the blade's line. When short, it moves the fist's centre out, keeps the blade's direction and solves the wrist again.
    - Probe, riposte at 48 idle phases: no HeldR/Head contact in any phase. The hand is pushed up to 5.7-6.7 cm for 8 frames (Warrior) and 4.1 cm for 11 (Archer). Cut 2 is pushed 5.2 / 4.0 cm for 5 frames, though it never entered the helmet: the shell is convex and larger than the helmet. Cut 1 is pushed under 1 cm; ready, guard, blocks, overhead and thrust are pushed 0.
    - Visual run `Logs/runs/20261207-143039-858`: 371 tests, the same 12 failures as `20261207-100915-442`. The contact audit lists no riposte contact (before: HeldR/Head and HandR/Head).
    - Renders: `Logs/review/riposte-head-20261207/` (Warrior riposte and cut 2 at 30 fps, a slowed riposte, a frame sheet).
    - Open: a finer head model than the convex shell would drop cut 2's push.
  - **Crossbow reload shown (7 Dec).** `Logs/review/crossbow-reload-20261207/`: the Archer's shot and reload from outside at 30 fps, a frame sheet, and the stick comparison with the reference (`AM_Crossbow_Stand_Reload`).
  - No network change: the view pitch was already in every pose snapshot. Not checked: Play mode, NetCombat.
- **Committed 7 Dec** (owner: commit after the halfway lean), in two commits: the third-person body pose with the gaze lean, then these rules, skills, study reports and offline tools. The body commit carries the earlier uncommitted third-person work it needs to compile (body motion keys, joint ranges, hand-over, crossbow lever, anatomy audit and contacts; checked by compiling HEAD plus those files with Unity's compiler). The low-poly Warrior and Archer class bodies followed the same day on the owner's word (prefabs, meshes, material and shader, the builder, the Blender scripts and sources, the class data; not the review renders), at Warrior 28,538 and Archer 25,230 triangles. The first-person pass and the other sections below stay uncommitted.
- **Open: one crossbow finding.** One ours-only `motion_qa` finding remains: the crossbow reload turns the right hand 49° in one frame at 0.133 s.

## Player first-person attack, eye and reaction pass (5 Dec, uncommitted)

The owner asked to implement the reference study's proposals in order ([study and status](../Tasks/DARKER_PLAYER_ANIMATION_REFERENCE_20261205.md), sections 7-8). Done: arming sword cross-body strikes (`SwingPatternData.crossBodyCut`, cut 2 from the upper left), combat eye translation applied to rendering only (`CombatEyeMotion`, `CombatEyeView`), block and parried reactions in the measured directions (`CombatReactionPose`). Gates Hands, Visual, SweptMelee, ProjectileBlock pass; EditMode has the same 11 failures outside this slice. Variants of the ready pose and one-handed guard: `Logs/review/pose-variants/`.

6 Dec: the owner picked "ready C, guard C" (`FirstPersonArmsDriver.SwordReadyHand/Rotation`, `GuardBladePose.GuardHandPosition/GuardBladeRotation`; the guard also moves the authority block volume). Run `Logs/runs/20261206-012708-146` (DakaDaka_ci): Hands 92/0, SweptMelee 1201/0, NetCombat 395/0, Visual 216/0 (marked FAIL only by a bus-connection line in the log), EditMode the same 11 failures; ProjectileBlock 207/8. Seven of the eight were the riposte probe at 5 % of the blade: it struck from beside the defender's head, now raised to the hilt, and grazed the head volume 2 mm before the blade, so the probe now strikes from the front (gate file); rerun `Logs/runs/20261206-020355-530`: ProjectileBlock 210/1, Visual 216/0, Hands 92/0. The eighth is real: guard C's blade lies at face height and a frontal arrow at the chest passes 0.40 m from it (catch radius 0.24), so the 25 Nov rule "a raised sword stops a frontal arrow at the chest" no longer holds. The owner then had the tip lowered to 30 degrees (`GuardBladeRotation` Euler(30, −38, 0); the chest arrow now passes 0.22 m from the blade): run `Logs/runs/20261206-032522-705` (D:/DakaDaka_mirrors/ci2) ProjectileBlock 210/0, Hands 92/0, Visual 216/0, SweptMelee 1201/0, EditMode `Emberdelve.Tests.Visual` 359 with the same 9 earlier failures; NetCombat not rerun (DakaDaka_ci and the review mirror hold stale `Temp/UnityLockfile` files left by two batch runs that stopped on a compile error at 03:23; the guard says to leave them, owner to decide). The owner also asked to see the fight from outside: `EmberdelveOpponentView.RenderOutside` puts a bot's body (archer body, same sword) against the player's and renders it from the side and over the bot's shoulder (`Logs/review/duel-outside-20261206/`); strikes now stop where the authority's own path meets the guard volume (`ContactShare`), in the first-person duel too. Duel seen by the opponent: `Logs/review/opponent-view-20261206/` (`EmberdelveOpponentView`). Combo videos with the new defaults and correct timing: `Logs/review/combo-video-20261206/` (the 5 Dec MP4s had zero timestamps, fixed in `Tools/Art/assemble_combo_video.py`).

6 Dec, later: the owner said the reference's characters attack and block differently and asked for them to be carried over exactly, seen from outside. The body of every player and bot with a one-handed arming sword now takes its strikes, guard and block/parried reactions from `BodySwordMotion` (sparse key poses measured from the reference's third-person montages: grip, blade direction, both elbows, free hand, pelvis, chest and head turn at the phase marks; our own timing, Hermite interpolation and IK; no animation file copied, the reference data stays on D:). `RemoteWeaponPresentation.PoseFromTable` turns the hips with the feet planted, splits the rest over spine and chest, and holds the blade exactly; other weapons keep the earlier presentation. Hands 92/0 on the current runtime code (`Logs/runs/20261206-042154-153`, ci2). Review: reference against ours from one camera at the same phases (`Logs/review/dad-motion-compare-20261206/`, video and three sheets), the outside duel rendered again (`Logs/review/duel-outside-dad-20261206/`, 30 fps). Details, limits and open choices: [study section 9](../Tasks/DARKER_PLAYER_ANIMATION_REFERENCE_20261205.md#9-body-attacks-and-blocks-from-the-reference-6-december-2026-uncommitted). Not run: Visual, SweptMelee, EditMode Visual, NetCombat and the phase sheet render, because all four mirrors (DakaDaka_ci, review, ci2, ci3) now hold stale `Temp/UnityLockfile` files left by aborted batch runs of this pass (no Editor process holds them; the guard says to leave them, owner to decide).

6 Dec, night (owner asleep, [study section 10](../Tasks/DARKER_PLAYER_ANIMATION_REFERENCE_20261205.md#10-whole-body-joint-ranges-stick-comparison-bow-and-crossbow-6-december-2026-uncommitted)): the joint ranges and contact rules now hold on the body path (`HumanJointRanges` in `RemoteWeaponPresentation.PoseStance`, whole-body stance keys from `body_keys.py`), an audit covers every body, first-person pose and clip (`EmberdelveAnatomyAudit`), bow and crossbow shoot, reload, guard and block from the reference's keys (`BodyRangedMotion`), stick skeletons are exported and compared with the reference for 24 clips (`Logs/review/stick-bones/compare_final/`: mean key-joint distance 1.6–5.3 cm per clip, the riposte 11.6 cm, its cause fixed in the keys since), and the low-poly Warrior and Archer (`Tools/Art/LowPolyPlayers`, `EmberdelveLowPolyClassVisuals`) are now the two classes' bodies. Not verified: the re-export after the riposte/thrust key fix, the anatomy audit on the new bodies (its first run stopped on a skinned renderer whose weights point past its bones; the contacts now name and skip it), the model videos (`ExportAllWithFramesBatch`), Visual, SweptMelee, EditMode Visual, NetCombat. All four mirrors then held stale `Temp/UnityLockfile` files (no process held them; three were stalled pre-fix audits stopped after two hours).

6 Dec, day:
- Mirror locks: the owner had the guard fixed. `Tools/MirrorGuard.ps1` now removes a lock no process holds when no Unity has the mirror open; a held lock still refuses.
- Invisible bodies: the low-poly bodies were invisible in the game and in the renders because the builder's `CopySerialized` saved meshes without vertices. Fixed, and the builder now re-reads every mesh from disk.
- Detailed models: at the owner's request the Warrior (muscular, 19,102 triangles) and the Archer (lean, 19,586) were rebuilt. Details are in [study section 10](../Tasks/DARKER_PLAYER_ANIMATION_REFERENCE_20261205.md#detailed-models-about-20k-triangles-each-6-december-2026-owner-request).
- Clip videos from outside: `Logs/review/class-model-clips/`.

6 Dec, evening (details in [the study](../Tasks/DARKER_PLAYER_ANIMATION_REFERENCE_20261205.md), section 10, "Hands on the weapons"):
- Hands on the weapons: the bow and crossbow stay in the bow hand through the guard and blocks, and the fists close. The review renders recompute skinning per step (the Archer's "missing" animation was a stale skin).
- Class hands: the Warrior wears `Gloves_Metal` and the Archer `Gloves_Leather` (owner). Triangles: 28,538 and 25,230, over the owner's 20k; the owner decides.
- Crossbow reload: the crossbow slides along its axis and the goat's-foot lever (`CrossbowGoatsFoot`) is drawn. Palm timeline: right fist 0.3–0.6 cm from the lever over 1.2–2.4 s; left hand 3.9–4.1 cm under the prod. `RangedHoldTests` 3/3.
- First-person regression fixed. The night's `KeepInRange(0, true)` turned the sword hand, so the blade left the damage path (44 `FirstPersonSwingTests`). Now only the elbow moves.
- Runs:
  - `Logs/runs/20261206-225920-982` (DakaDaka_ci): EditMode `Emberdelve.Tests.Visual` 365 with 12 failures (the 9 earlier ones and the 3 new `AnatomyRangeTests`), Hands 92/0.
  - `Logs/runs/20261206-224529-871` (ci2): Visual 216/0, SweptMelee 1201/0 (before the fix).
  - `Logs/runs/20261206-230918-475`: NetCombat 395/0, flagged FAIL only by NullReferenceExceptions in URP's SSAO stripper during the player build.
  - The run before that (`20261206-224853-080`) missed one check: the stunned enemy's swing came after the gate's 20 s window.
- Jerks in the strikes (owner: "меч дёргается на последнем кадре тычка… ни в одной атаке"). Fixed in `RemoteWeaponPresentation`; details in the study, "Jerks in the strikes":
  - the thrust's hand flip;
  - the riposte's elbow jump;
  - the blade drifting after the thrust (the hand was turned for one wrist position and drawn at another);
  - the recovery's 19° forearm step and the grip shift;
  - the great sword's second hand rolling over its handle;
  - the jump from the guard into a strike.
  The sword video `Logs/review/class-model-clips/warrior_arming_sword.mp4` shows none of them, frame by frame. `AnatomyRangeTests.BodiesTurnTheirHandsWithoutFlips` passes; it adds a jump-and-return measure (`HandJerk`).
  - Runs: `Logs/runs/20261207-000400-764`, EditMode Visual 366 with 12 failures, the same 12 as before. `Logs/runs/20261207-000400-775`, NetCombat 395/0, flagged FAIL only by the SSAO stripper NREs.
  - Open: the great sword's second arm is solved without joint ranges. Its fist now rolls instead of flipping, which shows as a new `WristBend L` fault over 23 frames.
- The 3 `AnatomyRangeTests` were written at night and fail on their first run. Findings:
  - joints past their ranges in the body strikes and blocks (wrist side bend in the heavy block, hip roll in the guard, two-handed forearm turn);
  - first-person wrists in the overhead and two-handed strikes;
  - the Warrior's upper arms through the head part, 5–9 cm over nearly every frame (likely the aventail under the pauldrons; not confirmed).

7 Dec, no jerk anywhere (owner: "на 0.87 тоже рывок меча… движения оружия и тела должны быть плавные на всех участках"). Every clip was scanned at 30 Hz on the exported sticks against the reference. Details are in the study, under "No jerk anywhere".
- Thrust at 0.87 s: the handle now shifts in the fist inside the solve (`CantShiftFor`, with no corner at its ends), not a frame late.
- Soft ends:
  - every arm's reach (`ArmReach`);
  - the ankle's range (`EaseIntoRange`);
  - the riposte's free elbow across the chest (`FreeElbowAcross`).
- Bow guard: the shoulder now lifts (`SwingMotion.TurnClavicle`).
- Crossbow reload: the knee no longer flips (`HipRollAtHinge`).
- Second cut's wind-up: the sword keys carry the reference's shoulder joint and shoulder angles.
- Starts from a standstill: strikes, guard raises and lowerings, and reloads run on `BodySwordMotion.EasedClock`. It ramps to the clip's pace and makes up the time where the clip moves slowly.
- The crossbow's shot and the bow's release go on from the aim and the hold (`PoseHandOver` start).
- Left, with reasons in the study:
  - the fist turning on its handle in the thrust's lunge and the riposte (the key asks for more wrist than ours has);
  - the blocks' smooth start;
  - the riposte's stepping toes sliding (our foot is shorter in proportion);
  - the crossbow reload's opening flick (`motion_qa.py`'s one finding, at 0.133 s).
- Runs:
  - Hands PASS: `Logs/runs/20261207-054132-532`.
  - EditMode `Emberdelve.Tests.Visual`, 371 tests: `Logs/runs/20261207-054507-599` (ci2). The same 12 failures as before, and `BodiesTurnTheirHandsWithoutFlips` passes.
  - The anatomy audit ran to its end.
- Videos: `Logs/review/class-model-clips/*.mp4`.

Next:
1. The owner reviews the three clip videos for jerks (the crossbow reload's start and a heel lift placed from the ball are the candidates for the next pass), and decides:
   - whether the Archer keeps the back quiver or the weapon's hip quiver (both show now);
   - the proportions: our shoulders sit 7–10 cm lower than the reference's;
   - whether the bow grows.
2. Run on one mirror at a time: Visual, SweptMelee and NetCombat (the anatomy audit and EditMode Visual ran on 7 Dec).
3. Commit the slice when it is accepted.

## Monster cloth with a frame budget: every monster's cloth loosened, the same at every frame rate (1 Dec)

The greatsword knight's tabard is simulated on a 69-point grid under the hips (`Runtime/AI/MobClothSimulation.cs`). The grid is baked into his prefab by `Editor/EmberdelveMobCloth.cs`.
- One budget (`Runtime/AI/ClothBudget.cs`) runs every monster cloth. On High, the 6 nearest seen cloths within 12 m run every frame and the next 10 within 25 m every second frame. Low runs 2 and 4. Off, unseen, a headless server and batch runs simulate nothing.
- The budget cuts the full tier itself above 0.75 ms a frame.
- The cloth is presentation only.
- The default map spawns the knight from his prefab, so the cloth is there with no rebuild.
- The owner approved the knight's cloth on 1 Dec. No further cloth tests or profiling for now.

Evidence:
- Mirror EditMode: `MobClothTests` 5/5, `OathbrokenGreatswordTests` 4/4, `OathbrokenKnightMixamoTests` 1/1.
- Play on the mirror: 15 knights in view on High cost 0.66 ms a frame (p95 0.95; the limit cut full sims from 6 to 3). Low cost 0.17 ms, Off 0.015 ms, and one close knight 0.11-0.13 ms.
- [Report and limits](Tasks/MOB_CLOTH_20261201.md) · [knight close-up](../Logs/acceptance/mob-cloth-pilot/knight-cloth-closeup.mp4).

Pipeline step:
- The import instructions now include connecting cloth: [Blender](AI-Pipeline/BLENDER_WORKFLOW.md#hanging-cloth-that-unity-simulates) and [Unity](AI-Pipeline/UNITY_IMPORT_WORKFLOW.md#simulated-cloth).
- `bake_game.py cloth=<spec.json>` keeps cloth out of the merged game mesh.

Skeleton archer and Bell Keeper:
- The archer has a skirt on the hips and a one-shoulder cape on the chest.
- The Bell Keeper has a shoulder cape and a stole on the chest. His short belt linen stays skinned: simulated, it stretched more than its skin.
- They are split off in Blender with byte-identical textures and unchanged export counts. They are baked by `EmberdelveRosterEnemies`.
- On the mirror, at 30 Hz, nothing enters the body while alive. Every simulated cloth stretches less than its authored skin.
- In Play, two cloths per monster cost 0.15-0.17 ms. [Archer video](../Logs/acceptance/mob-cloth-pilot/archer-cloth-minimap.mp4) · [Bell Keeper video](../Logs/acceptance/mob-cloth-pilot/bellkeeper-cloth-minimap.mp4).

Loose cloth, the same at every frame rate (1 Dec, owner: the mage's and then the archer's cloth looked static):
- Measured with `Tools/Art/ClothSwingProbe.cs` (Edit Mode on a mirror, the solver's own step). At the old pull back to the drape, a walking archer's hem stayed within 2.3 cm on average (4.8 at most) and the mage's within 1.2 (2.3). At 144 Hz the cloth was twice as stiff again, and the game runs uncapped with vSync off.
- The archer's skirt and cape and the mage's robe now have the pull and the gravity cut to a tenth from the second free row down (`EmberdelveMobCloth.LooseRows`, `LooseGravity`). The rest shape stays as modelled (1-2 cm). Walking archer 8 cm on average and 17 at most, turning 21/29, running 16/41. Mage walking 6/10, turning 19/24.
- `MobClothSimulation` steps at most every 1/60 s; between steps the points ride with their bone. The pull, the body friction and the soft links are scaled to the step length. All five monster cloths now measure the same from 30 to 240 Hz. At 30 and 60 Hz the knight's numbers are identical to before. Shorter steps alone had left the widow's trouser cuff hooked round her shin at 90-200 Hz.
- Play on the mirror, camera 3 m beside the monster (`RangedBehaviourReview --cloth-close`): [close-up video](../Logs/acceptance/cloth-loose-20261201/cloth-loose-closeup.mp4) (archer, then mage; a 22 MB copy for the phone beside it). Checked by the log and frame strips, not frame by frame. Awaiting the owner's look.
- Then the owner asked for the same on every monster, the knight too. Shares: a tenth for the knight's tabard and the widow's mantle; a fifth for the Bell Keeper's knee-long cape and stole (at a tenth the cape flew 80 cm running and stayed caught 30 cm up the body); a half for the widow's trouser legs (at 0.3 the cuff wraps round the shin and stays). Knight walking 14/30 cm, turning 23/30, running 14/29, rest 0.8. Bell Keeper walking 6/14, turning 14/18, running 16/50, rest 5 (as before: his cape is modelled partly inside the thigh capsules). Widow walking 6/19, running 8/28, rest 1. All the same from 30 to 240 Hz with no catches.
- The knight's copy in the masonry demo scene (`CryptDemoMasonry.unity`, another session's uncommitted build) got the same two values by hand; its builder copies the knight prefab, so a rebuild keeps them.
- `MobClothTests` 10/10: the walking test covers the archer, the mage, the Bell Keeper and the widow; the knight's Advance must swing over 15 cm; "flew off" means over 0.9 m (the loose tabard flares 76 cm in the spin; its hem is 0.8 m long).
- Play on the mirror, all five fighting close up (`KnightClothReview.RunShowcaseAndExit`, now any test mirror): [video](../Logs/acceptance/cloth-loose-20261201/cloth-showcase-loose.mp4), a 28 MB copy for the phone beside it. Largest offsets in fights: archer 69 cm, mage 58, widow 56, knight 36; the Bell Keeper 105 while rising from the floor (his stole whips out). Checked by the log and frame strips, not frame by frame. Awaiting the owner's look.

Open:
- The archer and Bell Keeper visuals carry their cloth in the working checkout (baked 1 Dec after the Editor's recovery dialog).
- Owner review of both videos.
- Rebuild `CryptDemo.unity` after the mini-map session's sentry prefab change lands. The scene keeps an old copy of the knight.
- A settings entry for the quality.

## Ember Keeper and Temple Widow in the game (1 Dec, committed, owner reviewing the recorded Play pass)

Owner: spherical see-through fireball burst with real flame tongues, cloth on both skeletons, "let the code move them, connect both in Unity and place them on our main map". The keeper is a ranged undead that throws the fireball through the projectile authority: an overhand throw at 35 deg and an underhand one at 50 deg, splash and burn (reference skeleton mage: 15 impact + 15 radius + fire floor 30), and sounds for the charge, the flight and the burst. The widow is moved by code. She has a hook, a leap (2.6..4.2 m) and the 6 m spinning bullet (4.2..5.0 m): it flies through the player, cutting them in flight, lands behind their back and chains the hook uppercut; it is chosen only on a clear path. Both use the shared mob cloth, the widow's trouser legs included. The old skeleton with the one-handed sword (servitor sentry) is off the mini-map at the owner's request (`MiniMapAssembler.raiseServitors`, off): its posts stay empty. Gates after the pass-through code: ProjectileSim, CombatAuthority, NetCombat pass; EnemySweep (maul) and 8 EditMode failures predate this work. [Report, references, evidence and open items](Tasks/CRYPT_CASTERS_20261201.md).

## Low-poly chests in the crypt mini-map (30 Nov - 1 Dec, committed)

Four Blender chests (Supply 3.3k, Ember 4.8k, Sealed 7.3k, Jeweler 2.0k tris), new `ChestVariant.Jeweler`, eased lid (`ChestLidMotion`), late joiners see open chests open, four synthesized opening sounds, 24 chests per mini-map (`MiniMapAssembler.PlaceChests`). [Report](Tasks/LOWPOLY_CHESTS_20261130.md). EditMode: ChestLidMotion 3/3, GameAudio 8/8, SpatialAudio 5/5, Chest 34/34, Loot 39/39. Mirror run `20261130-234052-724`: ChestInstance, ChestPartial, NetInventory, LootGoldenCapture pass; RetroVisual chest checks pass (its 3 failures are other sessions' enemies and weapons). Mirror Play: all 24 chests spawn on the low-poly set, Supply opens through `Open()`, swings and stays open (`Logs` in the mirror: `Assets/Logs/lowpoly-chests/`). 1 Dec: placement clearance fixed. Every spot (authored ones too) is tested with the largest chest's box against colliders on every layer and against the vertices of all assembled meshes (collider-less dressing), plus the space the lid sweeps through; a chest moves up to 0.55 m off its wall until both are clear, and lids open 95 degrees. Mirror Play, four random maps: 24 chests each, 0 bodies and 0 open lids touching the level; all four kinds opened and stayed open ([sheet](../Logs/acceptance/loot-chests/in-game/InGame-Chests-Sheet.png)). Mirror gates after the change, run `20261201-105206-282`: ChestInstance, ChestPartial, NetInventory pass. Later on 1 Dec: more detail on every chest, chests 1.2-1.5x bigger (`ChestVisualSet.Entry.sizeScale`, mini-map set only), lid hinge taken from the model (`lidPivotIsHinge`); four maps clean again, [new sheet](../Logs/acceptance/loot-chests/in-game-v2/InGame-Chests-Sheet.png). Not done: listening to the sounds; NetInventory not rerun after the size change (runtime default 1 for the raid). Owner asked for less open lids: every chest lid (low-poly, raid set, blockout) now rests 60 degrees from the base instead of 95/105/115. Then baked textures: each chest has its own 1024 px albedo (wood grain, rust, tarnish, corner dirt, worn edges) on the faceted shader's textured kinds 5 and the new 8 (textured metal); one material per chest.

## Item rarity: six tiers (30 Nov, committed)

Owner set the ladder: Common white, Uncommon green, Rare blue, Epic purple, Legendary orange, Unique red (0..5 rolled affixes). The grey Poor tier is removed from rules, enum, colours, search times and gates; its stored int 6 is retired and refused like any unknown int (no authored table ever dropped it; no local save holds it). Stored ints 0..5 are unchanged, so existing saves load as before. Docs: [ITEM_AFFIXES](Design/ITEM_AFFIXES.md), [DND_PARITY](Design/DND_PARITY.md) C7. Working Editor: compiles; ItemRarityRulesTests 14/14, GearScoreRulesTests 15/15, LootSearchTests 6/6. Mirror run `Logs/runs/20261130-223150-522`: AffixDefinition, ItemInstance, LootGoldenCapture, LootRoller, D3Content, ItemCatalog pass; RarityLadder, ContainerSnapshot and Slots fail only on checks that predate this change (they still expect snapshot schema 5 and the old belt layout, while committed code is at schema 6). Every rarity check in them passes, including the new retired-int-6 refusals. Drop rates (same day, owner approved): five gear tables now carry rarity ladders copied from reference drop-rate rows (supply LowRate, ember HighRate, Ashen Warden Monsters_SubBosses, jeweler Accessory_OrnateSmall_N_Mid, sealed VeryHighRate_3001), via `Editor/EmberdelveRarityLadders.cs`; nine golden drop lines re-recorded (items, amounts, uids unchanged). [Sources and adaptation](Tasks/LOOT_RARITY_LADDERS_20261130.md). Gates updated to "tier comes from the ladder" (AffixProfile, CloakSlot, D3Content, LootPipeline); mirror runs `20261130-225506-814` + `20261130-225829-696`: LootGoldenCapture, AffixProfile, CloakSlot, D3Content, LootPipeline, ItemCatalog, LootRoller, ChestInstance, AffixDefinition, ItemInstance pass; working Editor EditMode Loot 39/39, Chest 31/31, Rarity 15/15. Network gates not run (drop shape unchanged). The crypt mini-map uses only the supply table, so there gear tops out at Epic. Open: playtest of the balance; Legendary/Unique chests in the mini-map.

## Item rarity: six tiers (30 Nov, committed)

Owner set the ladder: Common white, Uncommon green, Rare blue, Epic purple, Legendary orange, Unique red (0..5 rolled affixes). The grey Poor tier is removed from rules, enum, colours, search times and gates; its stored int 6 is retired and refused like any unknown int (no authored table ever dropped it; no local save holds it). Stored ints 0..5 are unchanged, so existing saves load as before. Docs: [ITEM_AFFIXES](Design/ITEM_AFFIXES.md), [DND_PARITY](Design/DND_PARITY.md) C7. Working Editor: compiles; ItemRarityRulesTests 14/14, GearScoreRulesTests 15/15, LootSearchTests 6/6. Mirror run `Logs/runs/20261130-223150-522`: AffixDefinition, ItemInstance, LootGoldenCapture, LootRoller, D3Content, ItemCatalog pass; RarityLadder, ContainerSnapshot and Slots fail only on checks that predate this change (they still expect snapshot schema 5 and the old belt layout, while committed code is at schema 6). Every rarity check in them passes, including the new retired-int-6 refusals. Drop rates (same day, owner approved): five gear tables now carry rarity ladders copied from reference drop-rate rows (supply LowRate, ember HighRate, Ashen Warden Monsters_SubBosses, jeweler Accessory_OrnateSmall_N_Mid, sealed VeryHighRate_3001), via `Editor/EmberdelveRarityLadders.cs`; nine golden drop lines re-recorded (items, amounts, uids unchanged). [Sources and adaptation](Tasks/LOOT_RARITY_LADDERS_20261130.md). Gates updated to "tier comes from the ladder" (AffixProfile, CloakSlot, D3Content, LootPipeline); mirror runs `20261130-225506-814` + `20261130-225829-696`: LootGoldenCapture, AffixProfile, CloakSlot, D3Content, LootPipeline, ItemCatalog, LootRoller, ChestInstance, AffixDefinition, ItemInstance pass; working Editor EditMode Loot 39/39, Chest 31/31, Rarity 15/15. Network gates not run (drop shape unchanged). The crypt mini-map uses only the supply table, so there gear tops out at Epic. Open: playtest of the balance; Legendary/Unique chests in the mini-map.

## Skeleton roster - Ember Keeper 01 (30 Nov, committed with the in-game work on 1 Dec)

Owner asked for a skeleton mage with a fire staff on the v4 base, modelled in Blender, who will lob fireballs at players in an arc. First model in the concept pose: [report, comparison with the concept and open items](Art/References/EmberKeeper/README.md). Built in code (`Tools/Art/EmberKeeper/build.py`): the Warden's reduced v4 body, mitten, belt with censer, flame-marked apron, 1.95 m crozier with a hanging brazier. Owner reviews the same day: the wrap became a black mantle to the calves, torn open at the front; three authored hoods were turned down, then the owner supplied a Meshy hood (`SourceArt/References/EmberKeeper/`) and allowed using it. It is fitted at 0.68 scale, lowered over the upper eye sockets, reduced to 3,237 triangles and skinned to head and chest; its Meshy usage terms are the owner's to confirm. The cloak is now one garment with the hood: it starts under the collar edge, reaches the ankles, flares and has 12 mm cloth; the owner approved that and asked for a slightly smaller hood crown, which is done and not yet seen. 18,411 triangles, 52 bones (v4's 50 plus `Staff` and `Brazier`), mounts `Mount_BrazierFire` and `Mount_CastHand_L`. FBX and GLB re-imported in Blender: 52 bones, 20 meshes, 18,375 triangles. Animations (same day, owner asked for a slow staff walk, a fire-throwing attack and a death with the brazier dying): `EmberKeeper-Animated.blend/.fbx/.glb` with Idle 3.0 s, Walk 2.2 s at 0.26 m/s, Attack 2.7 s (fire drawn 0.54-1.06 s, release 1.62 s), Death 2.8 s; fire is driven by bones (`Flame` scale = brazier strength, `FireStream`, `Fireball`), 58 bones, 18,678 triangles, half the teeth removed. After the owner's review of the first video the staff moved to the right leg, its crook points ahead, the walk source was smoothed (knee roughness 17.4 -> 0.3 deg per frame) and the fireball became a 17 cm ball of lightning. The owner accepted the second video and asked for a heavier throw, a flatter arc and a burst on contact: the attack is now 3.1 s with a whole-body wind-up and a 21 cm step of the right foot beside the staff (release 1.80 s), the preview arc is 24 deg instead of 35 over the same 5 m, and the projectile is its own asset `EmberKeeper-Fireball.blend/.fbx/.glb` (16 bones, 1,188 triangles, `Fireball_Flight` 0.5 s loop, `Fireball_Explode` 0.7 s). Round trips pass; clips checked at 30 Hz in Blender (attack: staff clear of the body, mantle touches the legs in 1 frame and the staff arm in 6 of 94); the owner then asked to move it to Unity. Unity (Edit Mode, main Editor): `Assets/Emberdelve/Art/Models/Original/EmberKeeper` holds both FBX files, 18 URP Lit materials, `EmberKeeper.prefab` (controller Idle/Walk/Attack/Death, brazier light driven by the `Flame` bone), `EmberKeeperFireball.prefab` (Flight/Explode, bursts on the collider it meets) and `EmberKeeper_ThrowPreview.prefab`; import and a stepped review pass (58 bones, 18,644 triangles, after the owner's "make the throw longer" the preview range is 8 m instead of 5 at the same 24 deg: the throw meets the floor at 7.91 m and a stand-in 6 m away at 1.62 m; then the owner asked for a second attack, a low sidearm throw on a higher arc with the arm going behind the trunk and the upper body following it: `EmberKeeper_AttackUnderhand`, 3.4 s, arm behind the spine at 1.66 s with the upper body turned 47 deg, release 2.10 s at 50 deg, top of the arc 3.3 m against 2.4 m; it is in the FBX, the controller (`AttackUnderhand` trigger) and the throw preview, and in Unity it meets the floor at 7.94 m and the stand-in at 1.73 m; mantle touches the staff arm in 16 of its 103 checked frames; then the owner asked for a burst with more fire, no lightning, bigger, and with more detail: `Fireball_Explode` is now 1.8 s of fire (flash with glare, a fire ball over a low blaze, 20 colour-banded flame tongues up to 2.7 m, sparks, embers, soot, and on a floor a wave to 2.6 m with six small fires), 67 bones, 2,996 triangles in two skinned meshes, the floor-only mesh hidden on a body hit), [review video](../Logs/acceptance/ember-keeper-unity/EmberKeeper-Unity.mp4). Standalone visuals only: no EnemyData, ranged-attack logic, server projectile, network visual or spawn; no Play Mode or build check; harness selected all 71 gates for the new files and none were run. Not done: hit reaction, the enemy logic that spawns the projectile at the release and bursts it on contact, cloth outside the authored poses, animations (idle, walk, throw, hit, death), hem bones or cloth simulation for the long mantle, the enemy and its arcing projectile, one-atlas bake.

## Saltmarsh Archer and Bell Keeper in the game (30 Nov - 1 Dec, committed 1 Dec, awaiting owner review)

Owner asked for animations of the two roster skeletons, then for them in the game.
- Archer clips: Idle, Walk, DrawArrow (from the back quiver), Aim, AimHold, Shoot (authored release), Hit, Death.
- Bell Keeper clips: Idle, SlowWalk, LookAround, Alarm, RingOverhead, FleeRing. The clapper is a simulated pendulum with recorded strikes.
- Bodies come from the retargeted v4 archive. Both are baked to one URP Lit atlas, apart from the simulated cloth.
- The archer is the Hollow Bowman's visual. He breaks the distance when a player comes inside 5 m, then shoots again.
- The Bell Keeper (`Enemy_BellKeeper`) never attacks. He flees, rings, and every 1.5 s rouses the monsters of his module.
- Presentation wire v7 and protocol 54.
- Both have spawn records in the Ashen Halls layout. The mini-map assembler places archers and up to two Bell Keepers.

[Report, files and open items](Tasks/ARCHER_BELLKEEPER_MOTION_20261130.md).

Evidence:
- Mirror EditMode on 1 Dec: `BellKeeperTests` 5/5, `EnemyArcherTests` 14/14, `NetEnemyPresentationWireTests` 26/26.

Not committed: `CryptMiniMap.unity` (it also carries the chest work). Until that scene is rebuilt and committed, the committed mini-map places no archers or Bell Keepers.

Open:
- Owner look in the game.
- Network gates.
- Ranged monsters, owner design (1 Dec, committed). This applies to the archer and the fire mage (`EnemyBrain.TickRangedChase`):
  - They patrol instead of lying dormant.
  - On sight they close to their range and shoot standing. They never move between shots unless the player comes close.
  - Inside the flee distance they turn away and run (walking once outside it) to their minimum distance, then turn back and shoot standing.
  - If they cannot gain 0.3 m in 0.8 s (plus the time to cover 0.6 m at their speed), or have nowhere to go, they shoot from where they stand and try again after the shot. A run is capped at 8 s. The gain counts from the closest the player has come since the last gain, so a player who follows for a moment and stops no longer forces a point-blank shot (seen in the recording).
  - A close player who drops out of sight is waited for, facing the way the player went, until memory runs out. Before this the archer walked back, saw the player, ran again and circled.
  - A player lost from sight within range is turned to for 1.5 s before it follows. In the recording the archer walked off with the player behind it and ran back toward the last-seen spot before it turned and shot.
  - A player who leaves the range or the sight line is followed until they are 1.5 m inside the range again.
  - The cooldown strafe is gone.
  Reference tree names: `BT_Common_ConditionalTopPriorityAction_Flee` (`BTT_CheckWallToCanMove`, `BTT_RotateWithOptions`, `BTT_MoveWithOptions`), `BT_Common_Combat_DoTracking_Move_Ground`, `BT_Common_Peace_Patrol_FromTargetLocation`. Distances are ours: no parameters were decoded.
- Shaking fixed by the same change. A mirror probe logging every frame showed two causes:
  - The archer lost a just-seen player behind it (sight cone, or a sight line grazing a ledge) and walked back toward the player. That gave 435-540 reversals per run.
  - The retreat direction flipped every tick beside walls.
  The brain now keeps a just-seen player for the run-or-turn choice (0.5 s grace, longer with a clear line; it draws only on a seen player) and keeps its retreat direction while open. The probe now shows 0-8 reversals.
- Tests in the working Editor: EnemyArcherTests 17/17, with three new tests (a player behind a fleeing archer; standing between shots and following; never walking back to a close hidden player). Level suite 244/244, RoyaleDescentRuntimeTests 10/10. Mirror EnemyArcherTests 16/16 before the last test was added.
- Play probe on the mirror (`Logs/acceptance/mob-cloth-pilot/ranged-behaviour-probe.txt`). Archer:
  - It patrols and closes to 12.5 m.
  - At 12 m it shoots 3 times without moving.
  - At 3 m it turns, runs past 5 m and walks to 7.7 m (a wall), then turns and shoots standing.
  - When the player is 20 m away it follows to 12.5 m and shoots.
  Fire mage: it patrols, and at 3 m walks off to 4.4 m (a wall) and casts standing. The previous probe's circling (17 m run while staying 4 m from the player) is gone.
- Recorded Play video (owner asked, 1 Dec): `Logs/acceptance/ranged-behaviour-20261201/ranged-behaviour.mp4`, made with `Tools/Art/RangedBehaviourReview.cs` on mirror ci3. It has a side camera on the player body and Russian captions. Archer at Urns_Keeper:
  - It patrols, closes from 15.5 m to 12.5 m and shoots standing (0 m moved in 7 s).
  - Player at 4 m: it runs, then walks to 7.2 m (a wall) and shoots.
  - Player backs off to 14 m: it follows to 12.4 m and shoots.
  Fire mage, moved by the tool from its Chapel post (no open approach) to an open post: it patrols, walks from 16.5 m to 11.5 m and casts standing; from 2.3 m it walks off to 4.6 m (a wall) and casts; it follows back to 11.5 m.
  Tests on mirror ci3: Level suite 257/257, with the two new archer tests.
- The Bell Keeper is over the 20k triangle budget (74k).

## Low-poly fire and light particles in the crypt scenes (30 Nov, committed, owner approved the recorded Play pass)

Owner asked for light and fire particles in the low-poly style. `Assets/DakaDakaCryptDemo/CryptFireParticles.cs` finds every authored faceted flame at scene start and adds flame shards, ember cubes, dithered smoke and lit pixel dust (`CryptParticle.shader`, same shader lamps, shafts and mist); candles excluded, fires beyond 30 m off. No builder or scene changed. Recorded Play in CryptMiniMap on the mirror passed; video and details in [CRYPT_FIRE_PARTICLES_20261130](Tasks/CRYPT_FIRE_PARTICLES_20261130.md).

## Crypt mini-map, ten low-poly modules, the default map (30 Nov, committed, not run in Play)

Owner picked six modules from the location references and asked for one mini-map: corridors, ruined chapel, dark library, royal vault, columbarium, stepped altar; more ruin, low-poly study look, every module with an upper and a lower level, props and light sources made in code (nothing from the high-poly raid art), a giant skull modelled in Blender, bluish particle fog. Scene `Assets/DakaDakaCryptDemo/CryptMiniMap.unity`, menu `DakaDaka/Crypt Demo/Build Mini Map`, code `Assets/DakaDakaCryptDemo/Editor/MiniMap/`. [Task report](Tasks/CRYPT_MINIMAP_20261130.md) · [decoded reference facts](Tasks/CRYPT_MINIMAP_REFERENCE_20261130.md). Working Editor build: 623k triangles, 1618 colliders, 188 lamps (streamed 24 at a time), 15 monster posts incl. the Oathbroken Knight boss, 7 chests, nav 3646 cells with every post, chest and the exit reachable; stills in `Logs/acceptance/crypt-minimap/`. Not verified: Play on the mirror (walking, fights, loot, extraction), fog motion, depth/joins camera sweeps.

East wing added (pit hall, torture rooms at the bridge, prison tower, urn chamber): the map is 5 x 2 modules, about 1.02M architecture triangles, 318 lamps, 24 monster posts, 11 chests, nav 5775 cells with every post, chest and the exit reachable. `CryptMiniMap.unity` is now the first scene in Build Settings (offline; Lobby and ModularCrypts stay listed for the network raid). Archive phase 1: the URP sample scenes and assets (952 MB) and the raid-style crypt twin moved to `Archive/HighPoly/`. Phase 2, the old raid environment, is not done: it is generated and loaded by raid code, gates and tests; see the task report.

## Dungeon-synth raid music with combat transition (30 Nov, uncommitted, awaiting owner listening)

Owner asked for free music in the dungeon-synth style of the reference video, then for a livelier opening pad, a combat version and smooth transitions both ways. `Tools/Audio/SynthesizeDungeonSynthAmbience.cjs` writes two 99.31 s sample-locked loops (`DungeonSynthExplore`, `DungeonSynthCombat`); `DarkFantasyAmbience.wav` is removed from Resources. `DungeonAmbience` plays both on one DSP clock and `CombatMusicBlend` cross-fades (1.5 s in, 8 s hold, 6 s out). [Details](../Tools/Audio/README.md). Working Editor: compiled, RaidReadabilityTests 10/10. Preview: `Logs/acceptance/dungeon-synth-ambience-20261130/v2/TransitionPreview.wav`. Open: mirror Play recording (mirror was locked by another session), network client behaviour, owner listening.

## First-person hands and gloves (30 Nov, uncommitted, awaiting owner review)

The owner asked for low-poly player hands made in Blender with gloves. After the first review: bulkier plate gauntlets, fingerless leather gloves, and expensive velvet gloves for mages instead of cloth. Built in code (`Tools/Art/FirstPersonHands/build.py`) on a 35-bone rig with humanoid names. Per arm: bare 3,144 triangles, gauntlets 4,832, leather 1,892, velvet 2,556; the gloves go over the bare hand. FBX and GLB re-imported cleanly. [Report and files](../SourceArt/Original/FirstPersonHands/README.md) · [review sheet](../Logs/acceptance/first-person-hands/final-v2/FirstPersonHands-Sheet.png). Not imported into Unity, not wired to `FirstPersonArmsDriver`; no grip or motion review.

## Combat review fixes and additions (30 Nov, committed, awaiting mirror gates and in-game review)

All uncommitted work as of about 03:50 is committed in eleven meaning-based blocks; heavy Blender/video/zip sources (about 530 MB, no LFS) and material drift were left out on purpose. Fixed: pierce damage now meets armor, per-strike target budget, guard tuning, small dead code; removed the ignored shield-riposte field; rejected Meshy armor and a 2 GB stale git temp pack moved to `D:/DakaDaka-archive`. Added: block/parry reactions in HUD, first person, other bodies, ranged guards and sound (protocol 51); shown hit-stop and view kick; ranged draw/reload move multipliers and bow release recovery; shielded-monster block and monster stagger; the reference armor curve (PDR, 95 % cap, penetration; item ratings on the reference scale); bleed and burn. [Report with sources, commits and evidence](Tasks/COMBAT_REVIEW_FIXES_20261130.md). EditMode suites of every slice pass in the working Editor; mirror: ProjectileBlock, CombatHud, Riposte pass, the rest of the combat gates are queued behind another session's open mirror Editor. Open: those gates, an in-game look, the Warden's shield animation, status icons, new weapon families.

## Skeleton v4 - owner's Meshy animation archive

30 November: retargeted 20 Meshy takes at their original 60 FPS onto the owner-checked 50-bone rig. The Blender copy has the exact original mesh, weights, UVs, bone rest transforms and packed texture. The new forward walks with bow and with sword and shield reverse the corresponding backward takes, including their travel. The original forward walk while aiming stays the source for that pose. At full bow aim the head follows the shot and the left palm plane is vertical. Fingers missing from the source tracks keep the original bind curl.

[Blender](../SourceArt/Original/BellKeeper/Skeleton-v4-Retargeted-Meshy.blend) · [FBX](../SourceArt/Original/BellKeeper/Skeleton-v4-Retargeted-Meshy.fbx) · [GLB](../SourceArt/Original/BellKeeper/Skeleton-v4-Retargeted-Meshy.glb) · [Clip names and measurements](../SourceArt/Original/BellKeeper/Skeleton-v4-Retargeted-Meshy.json) · [22-clip video](../Logs/acceptance/skeleton-v4-meshy-retarget/Skeleton-v4-All-Animations.mp4).

Blender re-import confirmed 22 takes in both exports. Their triangulated mesh has 18,424 triangles after omitting 36 duplicate triangles in the original Blender mesh. Unity Edit Mode imported a valid Generic Avatar with all 50 bones and 22 clips at 60 FPS and sampled the two reversed paths and the shot. The isolated import was removed after inspection. The preview shows the bare rig. Visual acceptance for equipment, grips with props, and in-game transitions remains open.

## Crypt Warden - equipment study

30 November: fitted the [Crypt Warden v1 concept](Art/Concepts/Skeletons/Crypt-Warden-v1.png) to the original v4 rig. Current sizes are a 66 cm round shield and a 96 cm sword, with steel greaves. Prior owner reviews refined the stance, pointed helmet with round rolled brim, finger flexion around the sword hilt and the baldric over the left shoulder and down the back.

In the latest review the owner flagged the waist fabric, waist belt, rounded pauldron and missing upper face. The updated tabard pinches into the belt with diagonal creases and a draped slit over the right thigh. The waist belt has a bevelled iron frame and a punched, pointed hanging end. The right pauldron uses a broad upper facet, a raised collar lip, an angled lower bevel and one overlapping lame. The following review reduced its outward reach from 14.54 to 12.05 cm and its front-to-back span from 30.61 to 26.75 cm, keeping the facets. The [prior volume](../Logs/acceptance/crypt-warden/before-pauldron-volume/Warden-Torso-Comparison.png) shows the difference in the same view.

[Current torso comparison](../Logs/acceptance/crypt-warden/Warden-Torso-Comparison.png) | [Full comparison](../Logs/acceptance/crypt-warden/CryptWarden-Reference-Comparison.png) | [Previous comparison](../Logs/acceptance/crypt-warden/before-drape-belt-shoulder-revision/CryptWarden-Reference-Comparison.png) | [Guard pose](../Logs/acceptance/crypt-warden/Warden-Guard.png) | [Grip](../Logs/acceptance/crypt-warden/Sword-Grip.png) | [Baldric from behind](../Logs/acceptance/crypt-warden/Warden-Baldric-Rear.png).

[Blender](../SourceArt/Original/CryptWarden/CryptWarden.blend) | [FBX](../SourceArt/Original/CryptWarden/CryptWarden.fbx) | [GLB](../SourceArt/Original/CryptWarden/CryptWarden.glb).

On 30 November the owner set a [20,000-triangle project limit](AI-Pipeline/ASSET_STANDARDS.md) per delivered model and selected the 10,742-triangle skeleton. The active Crypt Warden uses the approved 20k geometry. The FBX imports into Unity at 19,920 triangles, comprising 10,742 for the skeleton, 6,914 for clothing and armor, and 2,264 for sword and shield. GLB re-imports at 20,000.

[Before and after](../Logs/acceptance/crypt-warden/Warden-Optimization.png) | [Face and grip](../Logs/acceptance/crypt-warden/Warden-Optimization-Face-Grip.png) | [Archived original-skeleton version](../Logs/acceptance/crypt-warden/30k-original-skeleton/CryptWarden.blend). Both fitting poses passed body and sword-to-armor intersection checks. Unity Edit Mode confirmed 50 bones, both poses and both hand mounts. The 66 cm shield and 96 cm sword survived both export round trips. The art version is selected. Motion-library attacks require separate equipment fitting.

30 November, armed animation preview. Copied the 14 applicable 60 FPS Meshy takes from the [retargeted v4 archive](../SourceArt/Original/BellKeeper/Skeleton-v4-Retargeted-Meshy.blend) to the selected Crypt Warden geometry. The clips cover stance, locomotion, four sword attacks or combos, a shield push and two falls. The existing reverse walk is retained. The hand mounts and the original 50 bones survive both re-imports. The animated copy adds 20 equipment fitting controls. Unity Edit Mode sampled all 14 motion clips and counted 19,920 triangles; GLB retained 20,000.

[All 14 clips in MP4](../Logs/acceptance/crypt-warden-animation/CryptWarden-All-Animations.mp4) | [Animated Blender](../SourceArt/Original/CryptWarden/CryptWarden-Animated.blend) | [FBX](../SourceArt/Original/CryptWarden/CryptWarden-Animated.fbx) | [GLB](../SourceArt/Original/CryptWarden/CryptWarden-Animated.glb). Reviewed contact geometry on 2,232 source frames. Cloth and some armor contacts remain, particularly the shield against the tabard at the start of the backward fall. The combo clips still have isolated hand-to-prop contacts. The reel is for art review; production clearance and in-game transitions remain open.

The owner flagged yellow color on the helmet and pauldron. Reused the two parts' steel finish from [the Oathbroken Knight cuirass](../SourceArt/Original/OathbrokenKnight/OathbrokenKnight.blend), with UVs fitted to a clean region of the original packed atlas. The previous Warden shader had a warm tint. The initial transfer reused the donor textures bit for bit. The two Warden Blender geometry and action snapshots match across the finish change. Unity Edit Mode imported the textured finish on all 16 affected meshes and retained 14 motion clips and 19,920 triangles. Both GLBs contain color, metallic/roughness and normal textures on the steel. [Same-light comparison](../Logs/acceptance/crypt-warden/Warden-Steel-Comparison.png) | [Neutral side light](../Logs/acceptance/crypt-warden/Warden-Steel-Raking.png).

Weathered the cuirass-based steel on the helmet and pauldron with patchy iron oxide, matte recesses, pitting in the normal map, and exposed steel at worn edges. The 16 updated surfaces retain their geometry, skin weights, and motion curves. Both GLB exports contain the new packed color, metallic/roughness, and tangent-normal maps. The Blender and FBX exports keep the approved 10,742-triangle skeleton within the character budget. [Same-light comparison](../Logs/acceptance/crypt-warden/Warden-Rust-Comparison.png) | [Updated animation reel](../Logs/acceptance/crypt-warden-animation/CryptWarden-All-Animations.mp4).

## Skeleton roster - Saltmarsh Archer 10

The [posed archer and concept comparison](Art/References/SaltmarshArcher/README.md) exercise the modeling and PBR-metal skills on the approved v4 body. The static GLB re-imports at 22,512 triangles after the mantle and low-slung belt fitting. Front comparison, rear silhouette, full-height mesh and matched brass-lighting views are available for owner review.

## Skeleton roster - swordsman 03

29 November, [Mixamo impact trial](Tasks/OATHBROKEN_MIXAMO_20261129.md). One impact is fitted to the greatsword knight with the authored two-handed grip and imported into an isolated Unity prefab. A separate copy with the Mixamo bone hierarchy is active in the Great Sword catalog. Great Sword Idle played on it in the browser. The owner selected eight clips. The [Oathbroken Knight offline encounter](Tasks/OATHBROKEN_GREATSWORD_20261129.md) is available from F8; pre-existing raid spawn tables are untouched.

All eight clips now carry the downloaded Mixamo body and finger motion unchanged, apart from in-place hips. The greatsword is fixed in the right fist with one constant offset, as in the Mixamo previews. The animation study prefab passes OathbrokenGreatswordTests 2/2. Open item: the F8 visual prefab was replaced by a static armor preview in parallel work. The owner chose to wait for the armor work to move the armor onto the animated rig. F8 is unchanged until then.

The knight now guards the nave of the low-poly [crypt demo](Tasks/OATHBROKEN_GREATSWORD_20261129.md#в-low-poly-крипте-зоны-атаки-и-зоны-получения-урона). Attack windows are re-measured on the Mixamo clips. 15 damage zones follow the bones, and the test kit's combat mode draws them. Played on the mirror: all three attacks hit, located player hits were recorded and the knight died. [Video](../Logs/acceptance/oathbroken-crypt-demo/knight-crypt-play.mp4). Not checked: block and parry, wall recoil, network. Uncommitted.

On 30 Nov the animated knight was moved onto the current armor (159 meshes, new greaves and tabard). High Spin now carries the sword at eye level on most of its circle and lands its hit 0.45 s into the sweep. After the owner's review the left fist is pinned to the grip in the two-handed clips. The spin circle clears the helmet surface. High Spin runs at half speed and hits twice: swing patterns gained `strikeStarts`, and the authority lets each strike hit a target once. [First-person recording](../Logs/acceptance/oathbroken-combo-fp/knight-crypt-play.mp4): every state except Retreat. EnemySweep fails on the unrelated, uncommitted second maul pattern. High Spin starts only from 2.05-2.25 m: swing patterns gained `enemyStartDistance`. When the player is nearer, the knight swaps in another attack; he never backs away, and his between-attack retreat is off. The trunk is straightened at the pelvis: walking from 18-19 degrees to 7-8, idle from 29 to 10. The attacks, hit and rise fade into the same guard, so their ends match idle exactly, with bent arms and both fists on the grip. The shoulder blades are spread in every clip. The crypt-demo scene was rebuilt: it stores its own copy of the knight visual, and the old copy had no leg armour. Rebuild CryptDemo after every knight prefab rebuild. The knight's face looks level at the player in every clip. The grip is back at its distance from the body, the shoulders are wider, and the vertical strike keeps the hands off the helmet. [Latest first-person recording](../Logs/acceptance/oathbroken-gaze-fp/knight-crypt-play.mp4). Uncommitted.

The active F8 preview has [fuller breeches to the knee, two steel knee cups and a fitted belt and tabard](Art/References/OathbrokenKnight/README.md#штанины-до-колен-и-подгонка-пояса). The left greave balances the right pauldron. Blender and the re-imported FBX and GLB agree on the leg bounds. Unity Edit Mode confirmed both cup and cloth bindings, textured materials, all eight tabard roots and nine archived clips. The static preview is shown [in profile](../Logs/acceptance/oathbroken-breeches/Side.png). The [separate animation study and Mixamo source handoff](Tasks/OATHBROKEN_GREATSWORD_20261129.md#покадровая-сверка-с-mixamo) preserve the nine takes and the prior 84-frame review.

The static preview also has the [extended greatsword point](Art/References/OathbrokenKnight/README.md#удлинённое-остриё-двуручника). The taper is 26.25 cm. The raised grip leaves 5.28 mm of clearance in the measured Unity prefab.

On the same preview the [lower cuirass](Art/References/OathbrokenKnight/README.md#посадка-нижнего-края-кирасы) now sits 28.64 mm closer to the spine at the front hem, with matching belt and tabard fit. The front inset was measured on the rebuilt Unity prefab.

The [pectoral plate](Art/References/OathbrokenKnight/README.md#профиль-груди-и-пробоина) projects 54 mm less. The jagged left chest opening is now about 82 × 86 mm, and the torn arming doublet exposes the existing ribs. The [rear helmet fit](Art/References/OathbrokenKnight/README.md#посадка-шлема-на-затылке) reduces the central lower-nape gap from 49 to 17 mm at the measured station. Blender and re-imported FBX and GLB confirmed the openings and rear profile. Unity Edit Mode verified the static F8 prefab.

The [character animation workflow](../.agents/skills/dakadaka-combat-animation/SKILL.md) now routes video work through full-body frame annotations and checks weapon/body and arm/arm clearance on the evaluated rig.

The revised [walk cycle](Art/References/OathbrokenKnight/OathbrokenKnight-Walk-Shoulder.mp4) uses the opening hand and shoulder-sword pose of the one-handed attack over the revised shuffling step. The [continuous walk-to-attack preview](Art/References/OathbrokenKnight/OathbrokenKnight-Walk-to-OneHand-VH-Shoulder.mp4) enters the one-handed vertical-to-horizontal action on the left foot.

In the one-handed vertical-to-horizontal transition, the right leg follows reference track A and the left follows B throughout frames 129–197 of recording 025412. At frame 155 the right toe bears the load and the shin angles 76° to screen left. [Frame 155](Art/References/OathbrokenKnight/OneHand-VH-RightLeg-155.png) · [69-frame comparison](Art/References/OathbrokenKnight/OneHand-VH-LegGuides-Tracked.mp4). Frame 45 matches the annotated reference frame 133. Frame 68 matches the low blade angle and loaded stance in source frame 162, followed by a screen-right to screen-left horizontal release. [Synchronized review](Art/References/OathbrokenKnight/OneHand-VH.mp4). The rig also checks elbow flexion in [both one-handed combos reconstructed from the supplied videos](Art/References/OathbrokenKnight/README.md#одноручные-комбо-по-видеореференсам). The fitted № 03 knight also has a six-action motion library and a separate [two-combo Blender/GLB pack](Art/References/OathbrokenKnight/README.md#два-смешанных-комбо-мечника--29-ноября-2026). The combos mix a horizontal and a vertical hit in opposite orders. Both heavy attacks reach 1.8° flexion at each elbow on contact. The support hand sits by the pommel. Both sets of fingers wrap around the handle through anticipation, impact and recovery. The attack clips have 96 Hz keys. All six takes passed the arm–cuirass mesh check at 96 Hz in Blender and on GLB re-import. [Motion review and asset files](Art/References/OathbrokenKnight/README.md#анимации-мечника--03). Gameplay integration is separate.

The [Oathbroken Knight](Art/References/OathbrokenKnight/README.md) has a posed Blender source, verified static GLB, four views and mesh review. The owner selected the earlier single-dome cuirass. Its folded rims and fitted baldric have a freshly mapped iron finish. See the [pectoral silhouette and mesh comparison](Art/References/OathbrokenKnight/Cuirass-anatomy.jpg), [current fitted armor and wire](Art/References/OathbrokenKnight/Cuirass-restored.jpg) and [skeleton-series Markdown index](Art/Concepts/Skeletons/README.md). Awaiting owner visual review.

A separate [Sentinel torso fitting](Art/References/OathbrokenKnight/Sentinel/README.md) adapts both owner-supplied topology examples. The owner selected the closed abdomen with the girdle and buckle. Its standalone textured GLB was re-imported at 844 triangles against a 1500 limit.

## Oathbroken Knight, faceted version (28 Nov, shape pass 2, uncommitted, awaiting owner review)

At the owner's request, a second, separate model was built from scratch from the same concept, leaving the version above untouched. [Report, views and differences from the concept](Art/References/OathbrokenKnightFaceted/README.md). The geometry is all-new faceted low-poly made in code: 14,488 triangles, 1.79 m, 8 materials with a per-face grit colour attribute. Only the SkeletonWarrior armature was reused (50 bones, joint positions); no BodyParts3D geometry. Both GLBs, rigged with a ConceptPose clip and posed static, were re-imported and checked in Blender. Unity import, a surface texture pass and skin weights are still to do. The second pass reshaped the armet, pauldron, cuirass, stance, grip, blade and tabard; the remaining gap is mainly the rust surface texture.

## Bell Keeper · 28 Nov

The [Bell Keeper](Tasks/BELL_KEEPER_20261128.md) is a standalone four-clip visual prefab, checked in Unity Edit Mode. The owner approved the reference series and supplied SkeletonWarrior as an anatomical benchmark. [Reference and feedback instructions](Art/REFERENCE_FEEDBACK.md) capture the silhouette corrections for subsequent work. The new undressed Bell Keeper uses the supplied SkeletonWarrior mesh and rig. The owner approved the six-pair v4 body. The [full-height wardrobe review](Art/References/Style/BellKeeper-draped-comparison.png) compares the two fittings and concept two. The revised Blender scene has fitted linen, torn hems and pinned cloth simulation. The [third fitting, front and rear](Art/References/Style/BellKeeper-tailored-comparison.png) has a canted belt following the pelvis, woven stole borders and a torn knee-length rear cape. Hood and shoulder ease sit between the earlier fittings. This Blender revision awaits visual approval. The four-clip Unity proof applies to the earlier prefab.

## Ashen Warden, original Blender visual (28 Nov)

[Ashen Warden report](Tasks/ASHEN_WARDEN_20261128.md). The revised anatomical 10,046-triangle body is active on the raid Warrior and its network prefab. The rig, seven clips and both melee patterns passed Edit Mode proof. The enemy, weapon and both combat patterns retained matching hashes. The broader visual fixture passed 49/55 with six existing failures outside the Warden checks. The CI mirror lock blocks recorded Play and network proof.

## 3D asset tooling (28 Nov)

Art direction now uses a [versioned visual bible](AI-Pipeline/VISUAL_STYLE.md), a reusable brief with a worked coffin example and a project skill for visual review. The reference index records which decisions apply to the raid, inventory and standalone study.

The [modeling and metal standard](AI-Pipeline/MODELING_AND_METALS.md) and its two project skills collect the owner's reference and revision decisions for future assets.
AI QC pilot, 28 Nov. Unity Edit Mode verified three isolated copies of PH_IronBrazier. At a 20 mm pilot tolerance, the baseline LightSocket was 6.1 mm from the rounded manifest value and the shifted copy was 349.6 mm away. Codex identified the glossy metal copy from anonymized URP frames before reading the measurements. See Logs/ai-pipeline/brazier-qa-pilot for the comparison, technical CSV, visual JSON and replay script. This was an isolated preview of a placeholder. In-raid acceptance was outside this pilot.

[Installation and live status](AI-Pipeline/TOOL_CONNECTIONS.md). Blender bpy, DCC and the community Blender MCP, the visual Codex plugin, 29 Blender skills, 9 project skills, Unity Pipeline, CoplayDev and Meshy MCP/CLI were exercised. Meshy used zero credits. The Blockbench server is registered and awaiting the UI plugin load. DCC auto-discovery remains open. The separate [sword fixture](AI-Pipeline/TEST_REPORT.md) passed through FBX import and prefab in Edit Mode.


## Processional Crypt study (27 Nov, awaiting Unity Play review)

[Visual reference, model paths and sentry attack video](Art/References/ProcessionalCrypt/README.md).

`Assets/DakaDakaCryptStudy/ProcessionalCrypt.unity` is the owner's standalone Strata prototype, revised in this checkout. The 27 November owner reference supersedes the smooth Innerscene grip bake. Each bare first-person hand is now an authored, connected 964-triangle mesh, including forearm, thenar pad, four curled fingers, thumb and inset nails. The wrist and palm have broad planes. The two grips follow their own shaft axes. The torch and brazier animate four and nine base-pinned tongues. Stone chips, blade facets, the relocated arcade pier, the stair landing and the warm/cool shader belong to this study. No raid scene or build configuration was integrated.

Evidence at `Logs/acceptance/processional-crypt-v2/`: `ProcessionalCrypt-start.png` and `ProcessionalCrypt-v2.mp4` (D3D11 render of final serialized meshes, study camera, shared shading equations and project ambience, 1280x720, 30 fps). Start, brazier hold at 6-9 s, coffer, sentry, first stair treads. Mesh/reference checks, standalone new-input controller compilation, both actual URP HLSL entry points compiled with the project's package headers, and offline media decode passed. The mirror runner stopped before Unity at its process ownership check (Windows CIM unavailable). Play, Recorder, final Editor appearance and CharacterController traversal remain unverified. Review the study before promoting any assets.

Latest hand review is in `Logs/acceptance/processional-grips-v3/` (`ProcessionalCrypt-start.png` and `DakaDaka-Faceted-Grips.mp4`). Each hand and its held prop share a rigid transform; the torch light follows its revised position. Closed connected mesh checks passed for both hands, as did the focused triangle-crossing check, scene references, route clearance and offline URP stage compilation. The mirror still stops at the CIM process check before Hands/Visual and Play. Production prefabs and raid scenes are outside this study.

Reference inspected under `C:/Users/yrapa/Downloads/DarkAndDarker-extracted/pakchunk602-Windows/DungeonCrawler/Content/DungeonCrawler/Environment/Dungeon/Crypt/EightToOne_01/Meshes/`. `SM_Blind_Arch_02.uheader` names chapel wall, column and trim materials, and `SM_Stair_Plinth_01.uheader` names a separate trim material. The study differentiates ashlar and dressed arch trim. Its dimensions and stair route come from the owner's prototype.

28 November. [Processional cast](Tasks/PROCESSIONAL_CAST_20261128.md) adds the Meshy warrior, archer, skeleton and fitted first-person sword to the study with a local pixel atlas. D3D11 preview and audio decode passed. Unity Play is pending. Review the four models before promoting them.

28 November, attack preview. ProcessionalCrypt now drives a common palm/blade pivot with Weapon_ArmingSword combo data and FirstPersonArmsDriver.CutBlend. Click during recovery to continue either cut into the next step. After the thrust or timeout, the blade returns to its original grip. Study presentation only. Controller compiled against project assemblies. Isolated sampling verified three steps and rest, with native interpolation substituted for the offline renderer. See Logs/acceptance/processional-attack/Crypt-Sword-Combo.mp4 (180 frames, stereo AAC, decoded). Unity Hands/Visual and actual Play remain pending: mirror process enumeration via CIM failed before launch.

28 November, [nave detailing and volumetric light](Tasks/PROCESSIONAL_RELIEF_20261128.md). Three memorials, two leaded windows, a candle corona, floor inlays and urns now frame the route to the stair. Warm scattering and cool diagonal shafts use the study surface shader. Unity imported the 6,900-triangle mesh and shader. The 20-second offline walkthrough decoded with stereo audio. Mirror Play review is pending.

28 November, [sentry attacks](Tasks/PROCESSIONAL_SENTRY_20261128.md). Approaching the central skeleton now triggers the two Hollow Servitor sword clips on the skinned Meshy model. Both variants and the return to idle were sampled in Unity. Eight-second first-person preview and audio decoded. Mirror Play review is pending.

## Low-poly crypt test scene (28 Nov, separate session, awaiting Unity Play review)

`Assets/DakaDakaLowPolyTest/LowPolyCrypt.unity` is a second, independent standalone study of the same owner reference, requested in another session. It shares nothing with `Assets/DakaDakaCryptStudy`. Everything is generated by `Editor/LowPolyCryptBuilder.cs` (menu `DakaDaka/Low Poly Test/Build Crypt Scene`): block-built walls and round arches, a broken archway, pier with banner, two arcades, stair, two tombs with candles, a spear skeleton, an open chest, first-person hands with torch and sword, 14.5k triangles, URP Lit with 64 px point-filtered textures. Meshes, textures, materials and the volume profile live in `LowPolyCrypt_Generated.asset`. Hands are on rendering layer 2 with their own light. `LowPolyWalker` (new Input System) and `LowPolyFlicker` are runtime scripts in the default assembly.

Evidence: `Logs/acceptance/lowpoly-crypt-test/start.png`, `hall.png`, `back.png`, rendered by the scene's own camera in the working Editor (scene loaded additively and isolated by scene culling mask; the open raid scene was not replaced or dirtied). Scripts compile. Play, walking, collision and flicker are NOT verified. No raid scene, prefab or build setting was touched; nothing committed.

Rounded-forms pass (28 Nov, owner request "более округлые формы"): the builder now eases every block edge (chamfers carrying the adjoining face normals), and adds smooth lathe/tube/ball primitives. Round columns replace the arcade piers, barrel vaults replace the flat ceilings, tomb lids are half barrels, hands, torch, sword hilt, skeleton, shield, coins and candles are rounded. Scene rebuilt at 50,666 triangles (was 14,538). Evidence after the pass: `round-start.png`, `round-hall.png`, `round-back.png`, `round-vault.png`, `round-skeleton.png` in the same folder; the earlier three PNGs show the blocky version. Play is still NOT verified.

## Playable crypt demo, two-storey test module (28 Nov, UNCOMMITTED, played once on the mirror)

Owner request: a playable demo in the Processional Crypt style with its models, but with the raid's animations and mechanics; for now one two-storey module with surroundings and a stair like the reference. Everything lives in `Assets/DakaDakaCryptDemo/`; no raid scene, prefab, data asset, build setting or file under `Assets/Emberdelve` or `Assets/DakaDakaCryptStudy` was changed.

- **Scene** `CryptDemo.unity`, rebuilt by `Editor/CryptDemoBuilder.cs` (menu `DakaDaka/Crypt Demo/Build Playable Demo`). Generated meshes, materials, the nav grid and the layout asset are sub-assets of `CryptDemo_Generated.asset`; the sentry visual is `CryptDemoSentry.prefab`.
- **Module** (our own plan, not decoded from the Dark and Darker reference; no reference package was inspected for it): vestibule, a nave open through both storeys, a 16-riser stair to the upper floor at 3.2 m, galleries on both sides joined by a cross hall behind the stair, an undercroft with the coffer below the left gallery. 71k triangles, 83 box colliders on `Emv_Level`.
- **Look**: `CryptDemoSurface.shader` is the study shader with its lamps, haze pools and light shafts supplied by `CryptDemoLamps` (the study shader has that room's lamp positions written into it). No shadows; each lamp lights only inside its own box. Props (sarcophagi, braziers, sconces, memorials, windows, corona, inlays, coffer, standards) are cut out of the study's merged meshes at build time; the Warrior and Archer casts stand as effigies.
- **Mechanics** are the raid's offline game, wired like `EmberdelveLevelBuilder`: `RunDirector`, `LocalCombatAuthority`, HUD, `PlayerRig` with `PlayerMovement`/`MeleeCombat`/`ClassLoadout` (Class_Warrior), three `EnemyAgent`s with `Enemy_HollowServitor` created through `EnemyAgent.CreateForFloor`. The sentry body is the study's `SentryRig` with the Minion animator controller and `EnemyVisualDriver`.
- **First person**: the study's rigid torch and sword hands. `CryptDemoHands` reads the swing from the raid's `WeaponVisualRig.TryGetSwing` and poses it with `FirstPersonArmsDriver.CutBlend`; the raid's own arms and weapon model are built as usual and only not drawn.
- **Navigation**: one `NavGridSurface` bake over both storeys (1 m cells). From the start 224 cells are reachable, 116 of them upstairs. Step colliders are one column per tread and the stair starts at z = 10.6, because nested step boxes and cell centres on tread joints broke the bake.

Evidence in `Logs/acceptance/crypt-demo/` (seven stills from the scene camera in the working Editor, scene loaded additively and isolated by a scene culling mask): start, nave, fight (Minion overhead clip sampled on the sentry, sword step 1 of Weapon_ArmingSword sampled on the hand), gallery, stair top, undercroft, cross hall. Scripts compile with no console errors; an edit-time check of 18 raid components found one empty reference, `PlayerMovement.viewTransform`, which the raid builder leaves empty too.

Play on the mirror (28 Nov, study-style scene only): mirror synced by `Tools/Run-All.ps1 -SkipGates -EditMode -EditModeFilter EnemyAttackVariantTests` (run `Logs/runs/20261128-160628-121`, 6/6), then `CryptDemo.unity` opened in an interactive mirror Editor and entered Play through the Unity CLI. The owner took the Game view and played about a minute; this session only sampled state and screenshots (one simulated click). Observed: run started and Running, HUD with class, raid clock, hotbar and "Slain: 1"; 12 raid view-model renderers present and none drawn; the nave sentry woke on sight, chased and was killed (0/70); both upper sentries woke, chased on the upper floor and attacked with the Minion Attack and Overhead clips; the player climbed to 3.2 m and came back down, took and regenerated damage, guarded; the two upper sentries were cut to 20/70 and 21/70; 0 console errors. Screenshots `Logs/acceptance/crypt-demo-play/01..03` (04-05 are after Play stopped). Not observed: a monster on the stair itself, the player's death and result screen, the full sword chain, loot drops, the raid-style scene.

Fixed after that session and rebuilt in the working Editor, NOT replayed: a walkable pocket between each effigy and the wall behind it that monsters could not path into (both sentries stood idle above it; the effigy collider now reaches the wall, in both scenes); the effigies faced the wall (the cast models face -Z); the torch lamp sat 0.6 m ahead of the eye and left a wall faced at arm's length unlit (lamp moved to 0.26 m, the haze stays at the flame); 4 cm slits beside the lower piers and a 0.4 x 0.2 m hole above each stair wall. Joins were not swept systematically. The mirror still holds the build from before these fixes.

Known limits: the shield of Class_Warrior blocks but is not drawn (the left hand holds the torch), the coffer is decoration, monsters do not enter the gallery bays above the undercroft, sword and metal turn strongly teal next to the great window.

Raid-style twin (28 Nov, owner request "такую же сцену, но в старом стиле"; read as the raid's own look, not confirmed by the owner). `CryptDemoRaidStyle.unity`, menu `DakaDaka/Crypt Demo/Build Playable Demo (Raid Style)`, same builder with `Build(keepOpen, raidLook: true)`. Same plan, colliders, nav bake and offline game. Different dressing: flat masonry (13k triangles) in `World_Stone_Wall/Floor/Ceiling`, fog and ambient of `EmberdelveLevelBuilder`, `Emberdelve_Dungeon_Volume`, 15 URP point lights in the raid fire palette (5 shadowed), `PH_*` placeholder props, `EnemyVisual_Minion` as the sentry body, the raid's own first-person arms (no study hands, no camera light). One real chest in the undercroft: the layout asset carries a `ChestSpawnSpec` with the loot table and materials of the first Ashen Halls chest; `ChestSpawner` builds it at run start, so it is absent from the stills. Cold-fire braziers at the head of the stair stand in for the study's great window. Nav: 213 cells reachable from the start, 111 upstairs. Stills in `Logs/acceptance/crypt-demo-raid-style/` (six, same viewpoints, no arms because they are built at run start). Never run in Play either; the upper floor is dark.

Cloister court module (28 Nov, owner request: a second ancient-crypt module on the same assets, based on a castle's inner court with columns, a central fountain and gargoyles on the walls). `CryptDemoCourtyard.unity`, menu `DakaDaka/Crypt Demo/Build Courtyard Module`, same builder with `Build(keepOpen, false, courtyard: true)`; study look only. Our own plan, no Dark and Darker package inspected. Vestibule, a roofed walk 3.25 m wide all round, a garth 10.5 x 10.5 m open to a night sky with a moon, three arches on four octagonal columns per side, the keep wall above with string course, 16 block-built gargoyles with ember eyes, leaded windows, cornice and merlons, a two-tier octagonal fountain, braziers, sarcophagi, memorials, the coffer between two effigies. 81k triangles, 57 colliders, four Hollow Servitors. Lamps: moonlight boxed to the garth, fountain glow, four braziers, sconces. Stills `Logs/acceptance/crypt-courtyard/`.

Played on the mirror through the Unity CLI (player placed by script: simulated keys do not reach the game while the Editor window is unfocused), screenshots `Logs/acceptance/crypt-courtyard-play/`. Three rounds, each after a mirror sync (runs `Logs/runs/20261128-182652-540`, `-183406-470` and two later ones; the EditMode fixture used for the sync now fails 1 of 6 on another session's uncommitted SwingMotion/SwingPatternData change, not on these files). Findings and fixes:
- A sentry wedged at a corner of the fountain and another at a column and never moved again. Cause: the raid walks 2 m nav cells and turns for the next waypoint 0.85 m early; on this 1 m grid that cuts corners. Every demo sentry now has `waypointTolerance` 0.25 (set per instance by the builder, all three scenes).
- Still one sentry held at a column: arcade lines and columns on cell borders leave 3 cm of clearance on the diagonal links round a column. The cloister was rebuilt with arcade lines and columns on cell centres, 3 m bays, slim column colliders and props on whole cells.
- A 0.2 m kerb under a cell centre is baked as floor (the capsule test starts 0.33 m up) and would cut the arcade off, so the sill is flush and has no collider. The same rule moved the crypt stair to z = 10.6.
- Final round: all four sentries woke, came through the arcade and attacked at both test positions; the player died and the run went to Dead; 0 console errors. Not checked: the player's own attacks in this scene, loot, the crypt and raid-style scenes after the tolerance change.

## Test kit (28 Nov, UNCOMMITTED, exercised once in Play on the mirror)

Owner request: a basic toolkit for testing the product: a free mode for movement and level checks, a combat mode showing strike trails, projectile flights, hit and parry registration and floating damage numbers, a debug mode that changes the render mode and shows or switches colliders, and in every mode a hotkey switch between first person, third person and a free camera. Everything is in `Assets/DakaDakaTestKit/` (default assembly); no file of the game was changed.

- **How it exists.** `TestKit` creates itself after scene load in the Editor and in development builds and does nothing until a function key is pressed. It is not created in batch mode (gates, builds), when `DAKADAKA_TESTKIT=off`, or when switched off in the menu `DakaDaka/Test Kit/Enabled in Play` (a PlayerPrefs flag on this machine). F1 opens a panel that lists every key; the game's own spawn panel stays on F8.
- **Views (F5/F6/F7).** First person is the game camera, untouched. Third person and the free camera render through a second camera; the game camera keeps its transform, so aim and attacks still come from the character's eyes. The body is the game's own `PlayerAvatar`: the kit un-hides it for the local player and feeds it the local swing the way the bot driver does. The free camera suspends gameplay input (`EmberdelveInput.SetGameplayInputEnabled`), P freezes time (offline only), F12 saves a screenshot to `Logs/testkit-shots`.
- **Free mode (F2).** N flight through geometry, G health kept full, K monsters stopped (`EnemyAgent.enabled`), T jump to the point under the crosshair, Backspace back to the start, [ ] time scale (offline only), and a readout of position, speed, ground and slope.
- **Combat mode (F3).** Listens to `LocalCombatAuthority.HitResolved`, `ProjectileLaunched`, `FlightEnded` and `GameEvents.GuardContact`; decides nothing. Floating numbers and location labels at the authority's hit point (block, parry, head, kill marked), player blade trails from the weapon rig's pose, monster attack arcs from `BladeWarning` (the path the authority sweeps), projectile arcs from the launch report cut at the reported end, a log of the last ten events, C clear, H heal all.
- **Debug mode (F4).** F9 render: normal, wireframe, wireframe over the picture, untextured, lighting only, overdraw. Wireframe, lighting and overdraw use URP's runtime debugger; untextured swaps every material for one grey, because the project's own shaders ignore the pipeline's material views. F10 collider wires by group (level, bodies, triggers, all), Shift+F10 through walls, F11 switches the collider under the crosshair off, Shift+F11 restores them; the panel names what is under the crosshair.

Evidence: compiles with 0 errors in the working Editor; in Play on the mirror (courtyard scene) each mode was switched through the kit's public methods and captured, `Logs/acceptance/testkit-play/01..10`: panel and free mode, third person with the body, free camera, combat with monster arcs, numbers, location labels and a 13-hit log, wireframe, untextured, collider wires, collider off and restored, flight on and off with movement restored, the player's swing trail. Only console error: the Editor's Unity account sign-in.

Keys (owner report the same day: "none of the hotkeys work"; cause on the owner's side not established). Added: a second key source from IMGUI key events with de-duplication, spare keys that need no function row (` panel, Alt+Z free, Alt+X combat, Alt+V debug, Alt+B next view, Alt+O render, Alt+L colliders, Alt+; collider under the crosshair, Alt+P screenshot), the menu `DakaDaka/Test Kit/` with every mode, view, render and collider step as an item, a line that stays in the bottom-right corner while the kit runs, and a Console line at start. Checked in Play on the mirror by queuing key states into the Input System (the mirror window is never in focus during a run, so its input was set to ignore focus for that run): F1, `, F2, N, Alt+Z, F3, Alt+V, F9, Alt+L, F6, Alt+B and F5 each changed the state they should, 0 console errors, `Logs/acceptance/testkit-play/13-panel-after-keys.png`. Physical key presses, the IMGUI source and the menu items were not exercised by this session.

NOT verified: projectile arcs, parry and block markers and the lighting-only and overdraw views (no ranged weapon was fired, nobody blocked); the swing on the third-person body; a development build; network play (a client has no local authority, the panel says so). The panel background was made opaque after the run and only compiled. Known limits: in the low-poly scenes the torch light follows whichever camera is active, because that shader places it from the camera.

## Completed slices (24 Nov)

- **Skeleton archer "Hollow Bowman"** - [SKELETON_ARCHER_20261124](Tasks/SKELETON_ARCHER_20261124.md). Ranged undead: keeps 6-14 m with line of sight, backs off (1.5 s flee budget, then point blank), visible 1.1 s draw + aim strip, real server arrow through `LaunchProjectile` (16 Pierce, 30 m/s, gravity, ballistic aim). Draw bound to its target; refused when aimed > 40 deg off facing. Procedural bow (`EnemyBowRig`) and a generated two-arm IK bow clip. Two layout records (floor 1 created by the modular assembler when the scene authors monsters; floors 2-3 by `FloorContentSpawner`). Presentation wire v6 (ArcherKind), protocol 49; enemy arrows now replicate to clients. Brain fix: a windup ends when its target dies or leaves.
- **Speed-matched locomotion** - [LOCOMOTION_GAIT_20261124](Tasks/LOCOMOTION_GAIT_20261124.md). Loops play at the measured ground speed (per-model strides from planted feet), reverse for a retreat, the body turns toward sideways motion; monsters (server + client proxies) and other players / rival bots (`PlayerAvatar`). Planted-foot slide: Servitor chase 2.20 -> 0.46 m/s, rival bot at 3 m/s 1.89 -> 0.48, archer backing off 6.55 -> 0.41. Minion walk/run now Walk_Loop / Jog_Fwd_Loop.
- Earlier today: Servitor overhead attack ([SKELETON_OVERHEAD_20261124](Tasks/SKELETON_OVERHEAD_20261124.md)), sword combo data canonical ([SWORD_DATA_CANONICAL_20261124](Tasks/SWORD_DATA_CANONICAL_20261124.md)), raid AI population restored.

## Dungeon look: light + module furnishing (26 Nov, committed 9a87f8d73, awaiting in-game review)

[DUNGEON_LOOK_20261126](Tasks/DUNGEON_LOOK_20261126.md). Target = the user's recording `Videos/Captures/Dark and Darker   2026-11-25 23-39-37.mp4` (golden pools, cool dark night). One fire palette (`DungeonLightPalette`): the old 22-intensity unshadowed orange braziers are now local and wall-occluded; up to 10 wall lanterns per room; the entry environment adopts the scene moon and sets a cool fill through a Custom ambient probe (the Trilight change never reached surfaces); softer grade. 24 primitive placeholder props (`PH_*`, `DungeonPrimitiveProps`) and per-kind furnishing (guard post, barracks, library, prison, catacomb, pit, chapel, treasury, ritual, ruin; 32-43 items per room) with a runtime-nav contract check in the furnisher. Gates: run `Logs/runs/20261126-011821-541` NetMovement 198/0, NetFinal 172/0, NetDoor 49/0, Visual 216/0, EditMode 10 failures outside this slice. Not reviewed in Play; floors 2-3 still darker than the reference.
Follow-ups 26 Nov (UNCOMMITTED): wall relief (`DungeonWallRelief`, stronger surface normals) and pass 3 (19 more placeholders: hanging chandeliers/censers/cages, standing torches, fire pits, statues, tomb slabs, rugs, grass, ivy; 49-64 items per room). **Placeholder models to generate:** all 43 `PH_*` prefabs are labelled `PlaceholderModel` / `NeedsGeneratedModel`; the work list with sizes, pivots, light sockets, usage and briefs is [PLACEHOLDER_MODELS](Tasks/PLACEHOLDER_MODELS.md) (+ `Art/Generated/PrimitiveProps/PLACEHOLDER_MANIFEST.json`), regenerated by `DungeonPrimitiveProps.WriteManifest`.

## Meshy player weapons (25 Nov, committed, awaiting in-game review)

Crossbow (26 Nov, committed, awaiting in-game review): the generated crossbow is fitted over the procedural one (guard boxes, string, reload unchanged), in first person and on bodies; the left hand moved under the prod mount. Run `Logs/runs/20261126-161104-903`: Hands, Visual pass, EditMode 9 baseline failures (one old crossbow-hand failure fixed). Stills `Logs/acceptance/crossbow-20261126/`. Not seen in Play. Details in the weapon report.

Meshy MCP connected to Claude Code (user scope). [MESHY_WEAPONS_20261125](Tasks/MESHY_WEAPONS_20261125.md): short sword, rapier and two-handed sword now use generated Meshy models (URP PBR); the rapier retry has an open slot at the fuller, accepted by the user; crossbow imported, not integrated. 111 credits, balance 869. First-person stills only; no motion or Play review yet.

## Armor set, inventory icons, flowing cloaks, standard bodies, random bot kits (26 Nov, committed, awaiting in-game review)

Report: [MESHY_ARMOR_20261126](Tasks/MESHY_ARMOR_20261126.md).

**Inventory icons.** Icons for all 32 items are rendered from their game models. The user accepted them.

**Armor.** Eight new armor items are authored in code: three helmets, three leg pieces and two body pieces. The Meshy versions were rejected; 192 credits were spent on them.
- The items drop from the chests (Supply 2, Ember 3, Sealed 3).
- Evidence:
  - fast set + CloakSlot, D3Content, LootPipeline, ChestInstance, GearInstance, Hands, Visual: `Logs/runs/20261126-014146-585`. LootGoldenCapture was re-recorded and passes (run 20261126-014618-954). RarityLadder 7 failures are baseline (same 7 schema-version checks since 21 Nov).
  - NetInventory 148/0: `Logs/runs/20261126-014703-802`.

**Bare characters.** At the user's request, the Warrior and Archer player visuals now show the plain Human body.
- The class helm/hood, cuirass, tabard, shoulders, bracers, greaves, belt, pouches and quiver were removed from the prefabs.
- The Footpad Boots pieces stand in for the shell boots.
- The skin starts at a clean neckline at 1.565 m.
- The builder has a `ClassArmor` switch, off by default (`EmberdelveGrimClassVisuals`).
- Stills: `Logs/acceptance/bare-characters-20261126/`.
- Hands 92/0, Visual 216/0, CloakSlot 5348/0 with the bare characters and the rev 14 cloaks: `Logs/runs/20261126-135057-660`.

**Cloaks.** Both cloaks now flow (`Runtime/Player/WornClothSimulation.cs`, builder `Editor/EmberdelveFlowingCloaks.cs`, review `Editor/EmberdelveCloakClothReview.cs`).
- The simulation is an 8x10 cloth grid on spine01 with 18 body capsules, at about 0.1-0.3 ms per visible cloak in the Editor.
- Videos: `Logs/acceptance/cloak-cloth-20261126/`.
- Final measurement (simulation rev 14, 1/75 s steps):
  - no sheet inside the body at 30, 60 or 144 fps, under jitter, at time scale 0.25, or at rig scale 1.3;
  - 0.1 s hitches still push the mantle up to 58 mm in for 4 frames;
  - the trail is 32-60 degrees and depends on the frame rate.
- Not seen over the new armor, in Play, or over the network.

**Standard body for the Warrior, random bot kits** (user request, 26 Nov).
- In game the Warrior used the Meshy `CryptDelver` body (since 18 Nov), which the armor does not fit. `Class_Warrior.characterVisual` is now the Human `PlayerVisuals/Warrior.prefab`, the same body as the Archer and the armor previews.
  - The Warrior controller got the `LocoScale` parameter, and the prefab got `LocomotionStrides` (walk 0.83, run 4.61 m/s, the same as the Archer).
  - The first-person arms stay the Meshy ones.
  - Rerunning the menu "Install Meshy Warrior" would put the Meshy body back.
- Every bot gets a random kit on the server at spawn (`Runtime/AI/BotOutfitter.cs`, called from `RunDirector.TryCreateRoyaleBot`).
  - Armor: each of head, chest, legs, hands, feet and back gets a random catalog piece; each slot stays empty with chance 0.25.
  - Warrior bots: a random melee main weapon; with a one-handed weapon they keep the shield with chance 0.7. The crossbow and its bolts stay.
  - Archer bots: the bow and its 20 arrows stay; the backup melee weapon is random.
  - Replaced kit pieces are discarded. The roll is seeded from the raid seed and the player id.
  - Our choice: only the class kit's ranged weapon has ammunition, so ranged weapons are not swapped.
- `ClassLoadout.RebuildWeaponVisual` now uses DestroyImmediate outside Play (edit-mode rigs).
- Tests:
  - new `BotOutfitterTests`;
  - `RoyaleInitialPopulationTests` resets the combat registry per scenario;
  - the portal case now asserts on the slot the bot actually took, not slot 0. Before, its patrol start depended on the ids left by earlier fixtures and on the kit's move speed.
- Evidence:
  - stills of 8 kits: `Logs/acceptance/bot-kits-20261126/sheet.png`;
  - mirror run `Logs/runs/20261126-142831-291`: Hands 92/0, Visual 216/0, CloakSlot 5348/0, NetRoyale 372/0, NetInventory 148/0;
  - EditMode run `Logs/runs/20261126-150325-735`: 1684 tests, 10 failures, all from the 26 Nov baseline (run 112625-937).

**Not done.**
- No in-game (Play) review of armor, characters, cloaks or bot kits.
- Not committed with it: the rejected Meshy armor imports (`Art/Models/AI/Meshy/PlayerArmor`, unreferenced) and the evidence under `Logs/`.

## Committed, awaiting in-game review: Dark and Darker combat port, passes 1-2 (separate session, 24 Nov)

Pass 5 (25 Nov, committed): visible and slower arrows, first-person bow pose, rival bodies (weapon in the fist, arm layer, joint limits, bow draw), generated first-person strike motion with chained combos (`SwingMotion`, `CutBlend`), stroke ribbon in camera space, short sword chain closes with a thrust (our choice), two-handed sword opens with a thrust. User accepted the first-person motion in play; bodies, the two-handed thrust and the ribbon are not confirmed in motion. Gates green in `Logs/runs/20261125-153652-244` (EditMode: the same 12 known unrelated failures). Pass 6 (25 Nov, committed, awaiting the user's in-game check): dead player rigs no longer block movement, rival bots show the bow draw and shot, a raised blade deflects projectiles within 0.24 m (our tuning), first-person bow takes its arrow from a hip quiver and has a reload motion; run `Logs/runs/20261125-162055-062`. Pass 6b (committed): the torch swings through the same shown motion as the swords (no idle flash between attacks); run `Logs/runs/20261125-164638-103`. Pass 7 (26 Nov, committed, awaiting the user's in-game check): two-handed sword redone after the user's reference recording (hands stay in the picture; chain = thrust, right-to-left cut, cut down-left), also on bodies; the shoulder girdle moves (chest turn + collar bones) in first person and on bodies; the second hand closes on the handle itself (measured: 0.0 cm off the handle line over the chain). Run `Logs/runs/20261126-010315-584`: Visual, Hands, NetCombat green, EditMode 10 failures, all among the known 12; the last fix (handle line) was compiled and rendered on the mirror but not gated (mirror held by another session). Pass 7d (26 Nov, committed): the two-handed chain is thrust, swing to the left, swing to the right (third step is our choice, not the reference); run `Logs/runs/20261126-151447-343`. Pass 7e (26 Nov, awaiting the user's in-game check): the rapier chain is thrust from the right, thrust from the left, diagonal cut down to the left, diagonal cut down to the right (our choice at the user's request; each step keeps its place's reference timing); in first person the last cut comes in high from the left. Video `Logs/acceptance/rapier-combo-20261126/ember_rapier.mp4`; gates in the port report.

Reports: [DARKER_COMBAT_REFERENCE_20261124](Tasks/DARKER_COMBAT_REFERENCE_20261124.md) (decoded facts), [DARKER_COMBAT_PORT_20261124](Tasks/DARKER_COMBAT_PORT_20261124.md) (mapping, changes, evidence, open items).

- The local extraction is now decodable: `Tools/DarkerReference` builds a property schema from the game executables' reflection tables and turns packages into JSON (`D:/DarkAndDarker-decoded`, outside the repo). Design data decodes 99 % exactly; weapon montages (notify times), ability defaults and curves decode. Blueprint graphs and native code do not.
- Ported (`Editor/EmberdelveDarkerCombat.cs`, menu `Emberdelve/Data/Apply Dark and Darker Combat Timing`, also the last weapon step of `BuildAll`): attack phases and chains of the arming sword (now 3 steps), short sword, rapier (now 4 steps) and two-handed sword (= reference longsword), riposte cuts, move multipliers, held move penalties, wall recoil 0.70 s, bow (draw 1.5 s, 8 arrows, reload 2.5 s, gravity 9.6), crossbow (reload 2.673 s). Model: `ComboStep.activeScale` and `ComboStep.comboWindow`. This replaces the sword tuning of SWORD_DATA_CANONICAL (newer explicit user request). Combat starts much slower: windups 0.40-0.93 s, hit windows 0.07-0.23 s.
- Evidence: mirror runs 20261124-211531-499 / 212807-676: CombatData, SweptMelee 730/0, CombatFlow 593/0, ActionSpeed, Riposte, BladeDefense, CombatAuthority, DrawSpeed, ReloadSpeed, TurnCeiling, Hands, D3Content, EnemySweep, CombatHud pass; NetCombat 397/0 (run 213019-227). Five gates had old literal expectations rewritten from the data. Not run: smoke combat flow, Visual, the other gates. NOT reviewed in game (animation feel, balance, bots).
- Pass 2 (same reports): the guard intercepts 0.15 s after the press, a blocked hit puts a 0.45 / 0.90 / 1.30 s reaction on the defender (no ordinary attack, riposte allowed), a parried attacker cannot attack for 1.27 s (two-handed 1.13 s). Tunables on `CombatFlowTuning`. Mirror run 20261124-215843-035: 14 combat gates pass (Riposte 147/0, ProjectileBlock 202/0, CombatFlow 599/0 ...); NetCombat: run 20261124-220434-195, 397/0. No animation or HUD cue for the new states yet.
- Pass 3 (UNCOMMITTED, same reports): attack directions from the reference crosshair angles. Each player sword swings its own directed cuts (13 new `Pattern_*` assets; the rapier is now thrust + three cuts); steep cuts are shortened so they do not end in the floor; mechanics gates swing a flat-arc fixture of the short sword. Mirror run 20261124-231051-124: 15 combat gates pass; NetCombat: run 20261125-001101-171, 396/0. The first run of this pass (20261124-232150-489) failed 391/12: the short sword's opening cut (-122) lands on the head (loc=Head x1.5, 36.7 instead of 24.5 on the body) and passed a mid-held guard. The user chose to keep the reference direction, so the duel scripts in `Net/NetCombatSender.cs` now raise the guard into a steep cut (view 30 degrees up; blade 8 degrees left, shield straight), from poses measured by the CombatFlow gate ("REAL ... guard catches", run 20261124-235033-273: blade 20-40 degrees up at yaw -10..-5, shield 20-40 degrees up). Reference animations, hand poses and bow placement are NOT ported (not decoded, and not our assets to import).
- Pass 4 (UNCOMMITTED): a wall stop or a blocked hit ends the combo; directed cuts keep the hand on a compact low path and falling cuts start further back; avatars hold the weapon in the hand within arm reach (`RemoteWeaponPresentation.ReachAndHold`). Mirror run 20261125-023918-981: 13 combat/visual gates and NetCombat 396/0 pass. Not reviewed in game.
- Open: hit-stop, arrow speed loss in flight, bow recovery after release, draw/reload move multipliers, other weapon families, enemy timing.

## Verification

EditMode: EnemyArcherTests 13/13, LocomotionGaitTests 7/7, NetEnemyPresentationWireTests 26/26, controller contract 5/5, RaidInspectionModeTests 4/4, EnemyVisualQuaterniusTests: only the two known baseline failures (derived mesh vertex count, CinderWarden variant mapping).
Mirror: run 20261124-200559-375 EnemySweep 210/0 (incl. archer draw -> real arrow hit at 9 m, no draw behind a wall), NetCombat 399/0, Visual 216/0, Hands 92/0, RetroVisual 104/3 (baseline: cinder_club unmapped, one weapon material, two enemy visual checks); run 20261124-202835-176 NetMovement 198/0, NetFinal 172/0; run 20261124-203603-865 RunCombatFlow 264/2 (baseline HUD passives / skill cooldown). The smoke's combat lane now requires 1 m half width (a right-to-left slash next to a wall stopped at sample 0).
Opus review of the archer: 3 important findings fixed (client loaded the Minion body; target switch mid-draw; a following player could keep the archer fleeing).

The mirror's 128 GB `Builds/HarnessCache` was deleted with the user's approval (C: had 0.1 GB free and player builds failed); `HarnessPlayers` (92 GB) and `Playable` (48 GB) remain.

Not done: in-game review by the user (archer feel/damage, locomotion look, overhead reach). Inherited material/model/Oasis/settings drift and ~30 `.mat` files remain uncommitted; `Tools/DarkerReference/` (Python decoders) and the combat-port files above were committed by the separate combat-port session. No push.

## Preserved baseline and limitations

Lighting 55c5379ed, furnishing 6f00729f8, layouts b59f72dc5. `EmberdelveAssetLibrary.BuildAll` authors the committed weapon/pattern data; change tuning in the library and regenerate+commit Data together. No dedicated strafe/backward loops in the animation library (sideways = body turn, backward = reversed loop).

## Next three actions

1. User plays a raid and judges the new dungeon light and furnishing against the reference recording (and the earlier items: archers (range, damage, retreat), monster and bot movement, Servitor overhead, and the reference weapon timings (sword chains, rapier, two-hander, 1.5 s bow draw)); accept or adjust.
2. Address concrete feedback with focused gates; revisit remodelling only if the models themselves look wrong after the gait fix.
3. Resume authorized unfinished gameplay work from ROADMAP.
