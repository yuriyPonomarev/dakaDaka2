# DakaDaka - development contract

Unity 6000.2.5f1 / URP 17.2 / NetCode for Entities / C# / new Input System.
Root: Assets/Emberdelve. Design: Docs/Design/UNITY_DESIGN.md.
User-approved process reset: 8 November 2026.

## Start here (keep context small)

On this machine, the only development checkout for all agents is `C:/Users/yrapa/OneDrive/Desktop/Unity_DakaDaka/DakaDaka_clean_handoff` (explicit user instruction reinforced 22 November 2026). Set every mutating command's workdir to this exact path and verify `git rev-parse --show-toplevel` before work. Every delegated task must name it. Open, edit, import/generate assets, run builders, commit and push only from this checkout. `../DakaDaka` is read-only legacy material with a different Git history: compare or recover work from it into clean_handoff, but never develop or commit there, even if an older chat used it or its commits are newer. `../DakaDaka_ci` and the extra mirrors listed in `Logs/local-testing/mirror-pool.json` (created with `Tools/New-TestMirror.ps1`, on D:) are only disposable test/build mirrors synchronized from clean_handoff, never from DakaDaka. On other machines, use the checkout cloned from the current GitHub `main` instead of the machine-specific path.

Read Docs/CURRENT_WORK.md first, then only the active task report and relevant code.
Docs/ROADMAP.md owns milestone order; CURRENT_WORK owns current status and three next actions.
Archive and old chats are historical evidence, not mandatory startup reading.
Use rg scoped to relevant folders. Read summary/errors first, full logs only to diagnose.

## Work cycle

1. One active slice: state the defect/behavior, files owned, acceptance and required checks.
2. Inspect current changes; preserve unrelated and inherited work. Implement the smallest coherent fix.
3. Inspect `python Tools/harness.py plan --since <checkpoint-or-commit>`; run the selected checks with `run`. Compile/focused proof only; use the matrix below to review routing, not to add duplicate runs.
4. Record actual evidence, limitations and next action; rewrite CURRENT_WORK (one page).
5. Commit only completed, verified tasks grouped by roadmap milestone, with explicit paths. Never commit WIP snapshots or blanket-add inherited work. Automated proof alone does not close milestones requiring visual/client acceptance. Keep unfinished changes uncommitted and record their missing exit criteria.

One executor by default. Delegate only independent, bounded work when useful; send file paths and a short brief instead of full history. One owner per file. Only the coordinator starts mirror tests/builds; workers request checks and report results. Do not stop useful work merely to poll. Poll bounded calls; user updates for meaningful progress, failures, or decisions.

## Finish existing features first (user priority)

The existing raid was accepted in milestone7f203c9c. On9 November the user authorized a crypt architecture/content pass inspired by Dark and Darker and LOOT-01: paired inventory/container UI and server-owned chest/mob loot. On11–12 November the user explicitly authorized offline persistent stash/preparation/trading, followed by combat matching the current original Dark and Darker, then textures/models/environment/light. Follow CURRENT_WORK and preserve existing work. Server-persistent economy and unrelated new systems remain separate scope.
For each slice choose one concrete acceptance scenario. Prefer an existing focused fixture plus the directly affected runtime scenario; use the full EditMode suite only when changes cross fixture boundaries or isolation is uncertain. Inspect a broad planner result and explicitly justify a narrower selection using the verification matrix instead of automatically running every selected gate.
Do not add tests for cosmetic/documentation changes or duplicate existing proof. Do add a focused regression for item loss, duplication, authority violations and other critical defects. Passing checks are repeated only after relevant changes or new failures. Summarize results and keep raw logs out of conversation. No extra tooling/refactors unless they unblock the current feature.

## Required Dark and Darker reference

Use the local extracted/decompiled Dark and Darker as the primary reference when designing or changing game systems, level modules and environment assembly. This is an explicit user requirement (22 November 2026), not optional inspiration. Before implementation, inspect the relevant local material and record the exact source paths, observed behavior/structure and intended adaptation in the task report.

Source root: `C:/Users/yrapa/Downloads/DarkAndDarker-extracted`. For modules, start with [the verified local reference inventory](Tasks/DARKER_MODULE_REFERENCE_20261122.md), then inspect the relevant room/kit packages: layout families, entrances and connections, height changes, stairs, wall/arch/door construction, furnishing and secret mechanisms. Compare the implemented result against that evidence as well as our depth/join checks.

Distinguish decoded facts from inference. Package names and label counts alone do not establish dimensions, transforms, connectivity or gameplay behavior. If a needed detail cannot be decoded or the source is unavailable, record that limitation and identify any original design choice explicitly; do not claim a reference match from memory or a guess. Follow existing project asset-source rules for implementation.

## First person matches third person (mandatory)

Owner rule, 7 December 2026, given after the bow grip differed between the views again, then sharpened: "the only difference between first and third person is the camera's position". First person is the third-person body, with the same animation and the same pose, seen from a camera in its head. The third-person body, which follows the reference, is the source.

- **One source of the pose.** Both views take the following from the same shared code or data:
  - the hand frame on the weapon;
  - the grip contacts and the finger curl;
  - joint timing and the weapon's motion in the hand.

  For example, both views take the bow hand from `BowHandFit`. Never author, tune or offset a pose, grip, finger set or timing for first person only. A first-person exception needs the owner's explicit approval, recorded in the task report.
- **Only the camera differs.** First person differs from third person only in where the camera stands, at the body's eyes. The following stay the same:
  - the arms, hands and fingers;
  - the weapon and where it sits relative to the body and the eyes;
  - the motion.

  Not drawing the head that the camera stands in is part of the camera. Moving, turning or scaling the arms or the weapon for the first-person view is not allowed. Any such existing offset is a defect to remove: record it, with its size, until it is removed.
- **Change both views in one slice.** A change to one view's hand or weapon pose or animation changes the other in the same slice.
- **Acceptance.** Render both views from the same weapon-relative cameras. Compare their numbers: the hand frame on the weapon (at most 2 degrees apart), the contact points and finger bends (at most 3 mm apart), the weapon's place relative to the eyes, and timing. List every difference in the report. "Looks right in first person" alone is not acceptance.

The rule is repeated in [the reference animation rules](Docs/Art/REFERENCE_ANIMATION_RULES.md#обязательно-первое-лицо-как-третье) and in `.claude/rules/first-third-person-parity.md`.

## Verification matrix

Use the [scenario list with measured costs](Docs/VERIFICATION_COSTS.md) to review the plan. Batch related changes before opening Unity. Combine selected classes or methods in one quoted `-EditModeFilter 'Namespace.TestA;Namespace.TestB.Method'` and pass affected scenarios together with `-Set GateA,GateB`. Use `-SkipGates` for EditMode alone. One run includes compilation. Avoid a separate compilation run unless diagnosing a compiler failure.

| Change | Required focused proof |
|---|---|
| Pure rules | Relevant EditMode fixtures and the affected scenarios named in the plan |
| Movement/spawn/map | Relevant geometry tests and NetEcsSlice for movement, NetEcsFloor for placement and navigation, NetEcsRaid for admission and population, NetEcsEscape for transitions, NetEcsItems for item placement |
| Inventory/equipment | Relevant inventory and hands tests plus NetEcsItems. Include NetEcsEscape for corpse ownership or persistence, RuntimeSmokeTest.RunInventoryUiFlow for the bag and container UI |
| Combat/skills | Relevant rules tests, NetEcsSlice and the affected combat scenarios |
| Arms/animation | Visual EditMode tests, Hands, Visual and actual motion review. Include NetEcsSlice for network enemy presentation |
| Standalone profiling only | For sample C# behind `!UNITY_EDITOR`, build one compatible player and run the changed measurement modes separately. Reuse that build for driver-only edits. Keep checks for any gameplay changes in the same diff. |
| Process/docs only | Review paths and commands for accuracy. No gameplay rerun solely for prose. |

Compile + focused proof per slice. One full `Run-All.ps1 -Set all -EditMode` after integration or before accepting a baseline/build. Repeat passing checks only after relevant changes or new evidence. After a full run and a test-fixture-only correction, rerun the affected scenario (and failing seed); do not restart the entire suite solely to obtain one green aggregate. Record combined evidence honestly; reserve the next full run for substantive integration/release. Never reduce expectations to obtain green.
Readiness is separate: implemented -> automated proof -> visual proof -> accepted. Report seed/version/run path; old passes do not validate later changes. Generated maps need more than one layout for targeted acceptance.

For every visual check follow [the shared visual verification procedure](Tools/LocalTesting/unity-tester/references/graphical-review.md), including save isolation, recording and delivery.

Architecture/model changes also require the [depth and joins checks](Tools/LocalTesting/unity-tester/references/graphical-review.md#architecture-depth-and-joins). Do not leave coplanar duplicate opaque surfaces or hide defective joins with render priority. Inspect actual Play camera sweeps at near/far distances, both sides and connector orientations, across affected module types and multiple seeds. A screenshot or recording showing flicker, gaps, floating support or intersecting parts blocks visual acceptance even when automated tests pass; keep the defect open until corrected evidence exists.

## Verification artifacts (owner decision, 28 December 2026)

- Keep only recent test output. Links in reports do not pin recordings or player builds. Put a file named `KEEP` inside a result folder to retain it and its contents. Keep source material in the project or SourceArt.
- `Tools/Clean-Artifacts.ps1 -Main -PrimaryIfIdle` previews cleanup. Add `-Apply` to delete. Run-All calls the cleaner once a day per mirror under its lease. `-NoClean` skips that invocation. On the owner's PC the Windows task `DakaDaka - cleanup (clean_handoff)` also runs hourly as the logged-in user, in the primary checkout. It skips a busy mirror and never targets the legacy checkout.
- For each project, keep the newest three sets of recordings across `Logs/acceptance` and `Logs/review` within 2 GiB and the newest five detailed `Logs/runs` sets within 512 MiB. Keep the latest set even if it exceeds the budget. Allow one hour for fresh output. Preserve summaries, run manifests, source files, art, patches, configuration and the ECS baseline inventory. Keep `Logs/local-testing` and `Logs/v2_assets` intact.
- Keep the latest numbered Playable and two latest standalone ECS or crypt performance builds, plus marked folders and `Builds/EcsBaseline`. A profile or save protects its player. The mirror keeps three cache entries, the current and previous players per profile, and three recent proofs per network gate. Unreferenced or unfinished cache data expires after one hour.
- Record only what the change affects (the class, the weapon, the scenario), with one recording per decision, not one per trial value. Compare trial values by numbers first (stick exports, `samples.tsv`, test output).
- While iterating, run the narrowest relevant fixtures together. Finish a slice with the remaining focused checks. Reserve `-Set all -EditMode` for substantial integration or baseline/release acceptance. Request `-Build` only when the task needs the player.
- Scratch scripts, traces and dumps go to the session scratchpad or the OS temp folder, never to the `Logs/` root or the repository. Remove temporary diagnostics from code before the slice ends.
- Do not copy assets (`.asset`, `.fbx`, `.prefab`, `.blend`) into `Logs` as backups. Keep them with git: a patch, a stash or a branch.

## Harness commands (read Docs/HARNESS.md for details)

- Before a slice: `python Tools/harness.py checkpoint Logs/harness/before-<slice>.json` (content comparison, NEVER acceptance).
- After edits: `python Tools/harness.py plan --since Logs/harness/before-<slice>.json`; add `--json` for file-by-file reasons.
- Execute: `python Tools/harness.py run --since Logs/harness/before-<slice>.json`. Default base is HEAD and includes staged/unstaged/untracked/deleted/renamed files.
- `--files <paths>` is allowed for an explicitly reviewed slice in an inherited mixed tree; clearly limit the claim to those files. Do not hide relevant changes by resetting the checkpoint.
- Unknown/shared inputs conservatively select all; `run` refuses a full selection without `--allow-full`. Never add this flag automatically just to bypass the cost guard. Explain why broad coverage is needed, or select a justified bounded slice.
- Test-only changes run EditMode without gameplay gates. Check the planned filter. Shared helpers, ambiguous fixtures and deletions can require the full EditMode suite. Docs-only changes launch no Unity. Routing lives in Tools/harness.py and has standard-library tests in Tools/tests.
- Player build cache is enabled by Run-All; it verifies content hashes, profiles/scenes/settings/dependencies and complete output manifests. PASS results are never cached. `--no-build-cache` / `-NoBuildCache` forces a fresh build.
- Network gates use stable Builds/HarnessPlayers/net-proof and net-final paths on the mirror, preventing timestamped Windows Firewall identities. Never replace an active player. Logs remain per-run; do not pass an unchecked `-ember-proof-reuse-exe`.
- Four script-owned firewall rules were installed for IPv4 localhost only. Tools/Configure-TestFirewall.ps1 previews/installs/removes just these rules; administrator consent is needed for changes. Do not disable the firewall/notifications or delete historical rules wholesale.
- Full suites remain for substantive integration/release. A harness change is verified with harness tests and the relevant short real-process scenarios, not repeated all-runs.

## Unity pipeline

Unattended Unity mirrors must stay in the background. Launch ordinary checks and packaged test clients hidden with `-batchmode -nographics`. For camera evidence, use hidden `-batchmode` with graphics enabled and the offscreen camera review in [the graphical procedure](Tools/LocalTesting/unity-tester/references/graphical-review.md). Verify the recorded images contain the requested game camera and action. Defer tests requiring an interactive GameView, desktop capture, or audio playback until their background, non-activating path has been verified. This applies to one-off scripts and editor helpers as well as repository launchers. Never show, focus or raise a window for an unattended check. Start every mirror Editor and verification Player with process-local audio output disabled by default (Unity 6000.2.5f1: `-disableaudio`). Only an explicitly requested audio check may opt into sound; it must meet the same background-window rules. Imports, builds and camera-only captures stay silent. Leave Windows volume, the working Editor and game audio assets alone. Use the harness for verification Players. The Tools/net desktop shortcuts are for manually initiated gameplay. Historical launch snippets under Logs are evidence and require review against these rules before reuse.

Use Unity MCP first for interactive Editor commands. Select the connection by task and confirm that its reported project path matches the intended checkout before changing Editor state.

| Connection | Project | Use |
|---|---|---|
| `unity` | `DakaDaka_clean_handoff` | Development in the working Editor, including inspecting assets and prefabs, reading the Console, recompiling scripts and focused EditMode checks. |
| `unity_ci` | `DakaDaka_ci` | Interactive verification in the coordinator-owned mirror Editor, including scene opening for review, automated Play Mode and recorded scenarios. |

Use the project harness for synchronization, batch tests, network gates and builds so mirror locking and evidence collection stay in effect. If the selected MCP connection or operation is unavailable, use the Unity CLI for the **same project** with an explicit absolute `--project-path`. If the mirror exposes only status, check mirror availability and ownership before starting an interactive review. A busy mirror is never a reason to run that review on the working Editor.

Never close the user's Editor or invoke EditorApplication.Exit in it. Batch/playmode/scene-opening/network gates run only on the test mirrors, using the primary development checkout as the runner source: network gates and named gate sets stay on ../DakaDaka_ci for its firewall rules and HarnessPlayers paths. Ordinary Development and Release builds, including profiling samples, can run on any ready tests mirror (owner decision, 30 December 2026). Reserve the primary for -MeasureReleaseBuild. Run EditMode and plain non-network gate lists on any free tests mirror and long visual reviews on the review mirror.
CLI fallback examples for the working Editor (verify installed command names):
- `unity status --format json`
- `unity command editor set_auto_tick --project-path <absolute-development-root> --enable true`
- `unity command script recompile --project-path <absolute-development-root>`, then query `script recompile_status` against the same path.
- `unity command test run --project-path <absolute-development-root> --mode editor --filter <fixture> --async_tests true`, then query `test status` against the same path.
Read only test summary/errors; do not print entire successful test trees.
If async test state is stuck, diagnose/cancel that test before starting another. Never start overlapping runs on one mirror; Run-All queues for a free mirror instead of failing.
Direct local file edits are allowed. No shell-within-shell deletion/moving.

Mirror: `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Run-All.ps1 -Set <gate-or-set> [-EditMode] [-Build] [-NoBuildCache]`.
Runner prefers free additional test mirrors for local checks and EditMode, queues up to `-MirrorWaitSeconds` (30 min), syncs source, runs batch Unity and writes Logs/runs/<stamp>/summary.txt + run.json. Use `harness.py run --parallel` for independent builds, local tests and network jobs. For a separate build use `Tools/Run-All.ps1 -SkipGates -Build` without `-Mirror` so it prefers ci3, then ci2. A combined `-Set Net... -Build` call remains sequential on primary. Leave `-Mirror` unset unless the path matters. For a functional standalone raid check, use `Tools/Run-RaidComparison.ps1 -BuildRun <stamp> -ReviewMirror` to leave the primary Editor free. Keep FPS measurements separate. See [parallel checks](Docs/HARNESS.md#parallel-checks).
Set may be fast, combat, net, visual, all or comma-separated gate names. Keep one run alive and collect completion. Missing summary/timeout is not success.
Playable builds follow accepted integration, not every edit. Network guide: Docs/NETWORK_PLAY.md.

## 3D asset production pipeline

For AI-generated, captured or library character motion, follow the [character animation rules](Docs/AI-Pipeline/ASSET_STANDARDS.md#анимация-персонажей-из-внешних-источников) and [service and prompting guide](Docs/Art/AI_CHARACTER_ANIMATION.md) before choosing a source or retargeting a clip.

For any character, weapon or mob animation and its timing, follow the [reference animation rules](Docs/Art/REFERENCE_ANIMATION_RULES.md) (owner request, 7 December 2026): timing from the reference montage through a timing card, the shared reaction template, body layers, and the motion check against the reference before review.

For each animation change, use the [animation executor](.agents/skills/dakadaka-animation-executor/SKILL.md) and assign a separate [animation art director](.agents/skills/dakadaka-animation-art-director/SKILL.md). The executor delivers a new MP4 for each revision. The coordinator publishes the director's notes in the current user chat before releasing the corresponding corrections to the executor.

Use [the Blender-to-Unity pipeline](Docs/AI-Pipeline/README.md) for asset briefs, authoring, review, export and isolated import proof. The [project skill registry](Docs/AI-Pipeline/SKILLS_REGISTRY.md) links the specialized workflows. Follow the Unity project and visual-verification rules above.

## Art direction and anatomy

For every new concept, deliver one sheet on the first pass. Show the main concept illustration alongside three full orthographic views of the same design from the front, side and back. Align the three views to a common baseline and scale. Keep proportions, colors and asymmetric details consistent across all four drawings.

For work from owner references or feedback, apply the [reference and revision instructions](Docs/Art/REFERENCE_FEEDBACK.md). Use the owner-approved anatomical benchmark for skeletal proportions and the chosen character concept for costume and pose.

For crypt environment architecture, its stone colour and light, follow the [environment style rule](Docs/Art/ENVIRONMENT_STYLE.md) through its [skill](.agents/skills/dakadaka-environment-style/SKILL.md) (owner decision, 1 December 2026).

For a DakaDaka concept, model, texture or inventory icon, use the [art direction skill](.agents/skills/dakadaka-art-style/SKILL.md) and pin the family reference in the asset brief. Review candidates with the [visual review skill](.agents/skills/dakadaka-style-review/SKILL.md). The [visual bible](Docs/AI-Pipeline/VISUAL_STYLE.md) records shared rules and the scope of each reference.

DakaDaka uses realistic low-poly art across models and animations. Preserve real-world scale, proportions and construction when simplifying geometry. Characters, creatures, skeletons and first-person hands must have anatomically coherent proportions, joint placement and deformation. Animations must respect joint ranges, weight transfer, contacts and grips. Fantasy species follow their own coherent anatomy. Use [the asset standards](Docs/AI-Pipeline/ASSET_STANDARDS.md#realistic-low-poly-and-anatomy) for review and for BodyParts3D reference and attribution.

## Invariants

- No package/engine upgrades or working-tree resets. Use existing scene/prefab builders, no monolithic runtime-generated replacement.
- Client sends intent; server decides damage/items/outcomes. Shields never parry.
- Shared ScriptableObjects immutable at runtime; item UID/affixes belong to instances.
- NUnit EditMode preferred for new logic tests. No source-text grep assertions in gameplay gates.
- For a 3D asset brief or integration, start with the [project 3D skill](.agents/skills/unity-3d-prompts/SKILL.md). It links to the Meshy and Tripo workflows.
- Follow [asset sources and usage rights](Docs/ASSET_PLAN.md#asset-sources-and-usage-rights) for third-party, original and owner-supplied material.
- Exclude Art/Materials/*.mat drift and ProjectSettings/Packages/com.unity.pipeline/ from commits.
- Do not bundle old unverified work into a supposedly completed slice. Explain mixed-worktree limitations.
