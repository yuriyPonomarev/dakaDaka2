# DakaDaka harness

The harness selects relevant checks and reuses verified player builds. It never reuses PASS verdicts. See [what each of the 70 scenarios checks and how long it took](VERIFICATION_COSTS.md).

## Everyday loop

From the project root (Python 3.9+ and existing PowerShell/Git; no pip packages):

```powershell
# Before editing: save a content checkpoint, especially in this inherited dirty tree.
python Tools/harness.py checkpoint Logs/harness/before-my-slice.json
# After editing: inspect the selection and reasons without launching Unity.
python Tools/harness.py plan --since Logs/harness/before-my-slice.json
python Tools/harness.py plan --since Logs/harness/before-my-slice.json --json
# Run precisely that plan; it is recorded with the test evidence.
python Tools/harness.py run --since Logs/harness/before-my-slice.json
```

Without --since, comparison is against HEAD: committed-base differences, staged/unstaged changes, deletes, renames and untracked files all count. A checkpoint records file content, not timestamps, Git cleanliness or test acceptance. Never create a new checkpoint simply to hide an untested relevant change.

For an explicitly reviewed slice in a mixed tree:

```powershell
python Tools/harness.py plan --files Assets/Emberdelve/Runtime/Rules/InteractionSpeedRules.cs
python Tools/harness.py run --files Assets/Emberdelve/Runtime/Rules/InteractionSpeedRules.cs
```

`--files` deliberately limits the claim to those files; it does not certify the whole tree. Unknown/shared dependencies fall back to all + EditMode. A full selection requires `--allow-full` on `run`; planning always remains read-only. Inspect and explain that expensive choice before launching. Empty/docs-only plans do not launch Unity. Test-only changes run EditMode without gameplay gates. An audio-only change to the cue bank, player action cues, event window, UI sounds or audio fixtures uses the `AudioTests` filter. A second change requiring broader EditMode coverage restores the `Emberdelve` filter. Written task reports, project skills and Cursor rules select zero Unity scenarios; an executable beside a document still follows its own routing.

Routing lives in Tools/harness.py, validated by Tools/tests/test_harness.py. It is an explicit conservative map, not a compiler dependency graph. Update routing and its tests whenever a new subsystem/cross-system dependency is introduced. Source/data changes not safely mapped must remain broad. Gate selection is deduplicated and retains suite order.

## Focused runs

For a change to a single rule in `RULE_CHECKS`, the planner selects its fixtures and the scenarios that exercise the rule or its consumers. For example, `InteractionSpeedRules.cs` selects `InteractionSpeedRulesTests`, `InteractionSpeed` and `NetEcsItems`. Changing shared attribute definitions still requires a broad review.

For existing test files with one public fixture named after the file, the planner batches the fully qualified names in stable order. Shared helpers, deleted sources and ambiguous files keep the broad EditMode selection. Review the printed filter before launch. The runner accepts a quoted semicolon-separated list of names. A batch fails if any entry matches no test case in the NUnit XML, even if the remaining cases passed.

```powershell
# For a reviewed fixture repair, repeat the affected cases together.
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Run-All.ps1 -SkipGates -EditMode -EditModeFilter 'Emberdelve.Combat.Tests.RoyaleDescentRuntimeTests.PreparedMapOwnsArrivalPositionAndPreservesCarriedItems;Emberdelve.Combat.Tests.RoyaleSourceRetirementTests'

# One synchronized run for related rule fixtures and their scenarios.
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Run-All.ps1 -EditMode -EditModeFilter 'Emberdelve.Rules.Tests.DrawSpeedRulesTests;Emberdelve.Rules.Tests.ReloadSpeedRulesTests' -Set DrawSpeed,ReloadSpeed,NetEcsSlice
```

Use one invocation per related batch. EditMode, the scenario suite and an explicitly requested player build each have their own Unity process. The layer check already runs before synchronization. Leave synchronization and build caching enabled for normal checks. A compiler error preventing EditMode from running cancels the later Unity launches. The aggregate fails. A failed assertion still allows the remaining scenarios to collect evidence.

Read `summary.txt` or `run.json`. The latter records `phaseSeconds` for preflight (including layers), mirror wait, setup, sync and each executed Unity stage. `editmode.nunitSeconds` comes from the XML and is included in `phaseSeconds.editMode`. The difference includes Editor startup, import, shutdown and report handling. The gate summary measures time inside the suite. Exclude overlapping work on other mirrors when estimating elapsed waiting time.

### Standalone profiling

The raid sample, room render comparison and system timers are excluded from Editor compilation. For `RaidPlayerSample.cs`, `RaidRoomSample.cs` and `RaidSystemCosts.cs`, `run` requests one Development build on a ready tests mirror or the primary. A change to `Tools/Run-RaidComparison.ps1` alone can use an existing compatible player. The plan lists separate `playerChecks`. A successful build alone does not establish a measurement. Other changed game files still contribute their own tests.

Run the affected capture modes separately when the machine is free of other performance work. Use the same build stamp for both modes if they are both affected.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Run-RaidComparison.ps1 -BuildRun <stamp> -ProfileSystems
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Run-RaidComparison.ps1 -BuildRun <stamp> -RoomCost
```

Check the system samples in `systems.csv` and the room comparison in `room-cost.csv`. The latter omits geometry on selected frames and cannot establish normal gameplay FPS.

## ECS baseline

`python -B Tools/Architecture/check_layers.py` checks the current source graph with the [local Roslyn indexer](../Tools/Architecture/README.md). Run-All checks before synchronization, including direct invocations. The imported checkout needs .NET SDK 10 and Unity's Editor response files in Library/Bee. The checker caches the index under `Logs/harness/ecs-layers` by source content, independently of the diagram watcher. A changed input during analysis invalidates the run. Let the import finish and retry.

`Tools/Architecture/layers.json` records each legacy file's destination and the exact directed file pairs already crossing a boundary. Assign a destination to each new legacy source. Delete obsolete exceptions when resolving them. New assembly definitions under `Assets/Emberdelve/ECS/` are checked even if empty. The v3 count excludes retired endpoints and links to review tools. The scan covers statically resolved C# references, with a separate check for assembly names and GUID references in project asmdefs. Reflection and serialized asset names need a separate audit.

`powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Run-All.ps1 -Set EcsBaseline,LootGoldenCapture` replays the seeds twice, compares against the versioned gzip TSVs in Docs/ecs-migration, and writes the actual TSVs beside the gate summary. Saved fixtures are never regenerated by a run.

Add `-Release` to `-Build` to build the Windows player without Development. This only changes the playable build. The scenario players keep their development hooks. Use a new directory with `-PlayableOutput` to retain a baseline separately from the rotating Playable builds. The same Windows executable supports a dedicated server and clients.

To capture legacy network inputs and feedback, set the process-local environment variable `EMBER_ECS_TRACE_DIR` to a new absolute directory for the runner. Leave unset for normal play. The trace is buffered until a clean session shutdown. Ignore any folder without a complete `session.csv` or with `truncated=True` (262144 rows per stream). A killed client may have no capture. Timings are wall-clock durations for the movement callback and server Update separately. See [step 1](ecs-migration/step-01.md) for interpretation.

To check saved references across the two legacy assembly renames, run `Tools/Run-All.ps1 -Set Emberdelve.EditorTools.R8aSavedSerializationGate.Run,EcsBaseline`. This opens saved scenes and reads the network prefab only on a test mirror.

For T4 use `Tools/Run-All.ps1 -Set EcsIteration -Mirror D:\DakaDaka_mirrors\ci2`. The gate requires a separate batch mirror with no Git checkout and a synchronized CombatFlowRules.cs. In the mirror only, it changes a comment, checks for recompilation of Emberdelve.Runtime, then times entry to Play Mode in Emberdelve_Level01. It records a warm-up and six samples in `gates/iteration.csv`, restores the original bytes and verifies the last reload. If interrupted, use a fresh sync before any further measurement.

For T6 use `Tools/Run-All.ps1 -SkipGates -Build -Release -NoBuildCache -MeasureReleaseBuild`. After a warm-up the builder times three pairs in one Editor process, using [BuildOptions.CleanBuildCache](https://docs.unity3d.com/6000.2/Documentation/ScriptReference/BuildOptions.CleanBuildCache.html) for the first build of each pair. The second uses the same destination with ordinary Release settings. See `[EcsBuildTiming]` in build.log. The timer includes the existing prefab check. Editor startup, queueing, mirror synchronization and copy-back are outside the timer.

For the archived step 1 network recording use `Tools/Run-EcsBaseline.ps1 -PilotOnly` for one smoke session or `Tools/Run-EcsBaseline.ps1 -Rounds 2` for the pilot and two passes over the six network settings. The runner takes the primary mirror lease, verifies the pinned SHA-256 inventory under `Logs/acceptance/ecs-01`, checks that the player is idle and publishes the validated archive from `Builds/EcsBaseline/step-01` to the stable net-final location. Keep both local directories. Old payloads rotate under the usual harness retention policy.

Add `-MovementOnly` to run a separate two-client control without enemies or bots. Dead clients may continue sending input, so discard intervals with a recorded death before the window ends or with no movement. The main scenario stays in duo mode with 14 bots. The completed matrix writes `rollup.tsv`. To recalculate from the original NTFS recording directories run `python -B Tools/Architecture/measure_legacy.py Logs/acceptance/ecs-01/release-<stamp> --summarize`. Copying the directories to a new location may change creation times.

The headless Windows Release processes use loopback only. Each client has its own local UDP relay. The relay records incoming payload bytes before simulated loss, applies half the requested round-trip delay in each direction and records actual hold times. This excludes IP and UDP headers. Counters use a 60-second window after 65 seconds of movement and exclude the pilot. Trace clocks use the creation time of each trace directory for approximate alignment with the external start marker. Use the raw inputs and map seeds to check comparability. Do not infer frame rate or input latency from these logs.

## Build cache

Tools/Run-All.ps1 enables EMBER_BUILD_CACHE=1 for its child Unity processes. Net proof and lobby-first NetFinal builds have separate keys. The key includes:

- Unity version, build profile, target, options, extra scripting defines, executable filename and ordered scene list
- SHA-256 of paths and contents under Assets, Packages and ProjectSettings (including editor scripts, tests and metadata)
- mutable resolved local/Git package contents outside Packages. The package manifest, lock and Unity version identify registry and built-in packages.

Cache location: mirror Builds/HarnessCache. A completed entry has an atomic manifest plus a uniquely named payload. The full output inventory and hashes are validated, including additions/deletions, before reuse; inputs and copied outputs are checked again on a hit. Tests use stable mirror Builds/HarnessPlayers/net-proof and net-final paths; logs remain isolated per run. The canonical cache payload is never launched. An unchanged stable payload stays in place; a changed payload swaps directories only when its executable is not running, retaining the previous generated payload for diagnosis. Profile/inputs changing means a miss. Failed builds publish no manifest. Dirty authored persistent assets bypass caching. Builds with unexpected input changes are never stored. Cache errors fail explicitly. Linked inputs are unsupported. Use a normal mirrored checkout or disable caching. Cache is opt-in through the runner and is off for interactive/direct calls unless explicitly enabled in a batch process.

Before hashing, the batch mirror saves builder-produced resources. Unsaved native serialized assets/importer changes still bypass caching. Imported shader/texture editor dirty flags are not serialized source changes: their source files and importer metadata are hashed. The interactive Editor is never saved through this helper.

The v2 lookup key retains the settings and scene descriptors present before the build. After a successful build, `BuildWrites` accepts only unchanged inputs or the following generated changes.

- URP rewrites exactly the predicted shader prefilter fields in PC_High and PC_Low.
- The two Input System references at the end of the player preload list can become null slots.
- Entities can add a new 48-byte descriptor in `Assets/SceneDependencyCache` with a matching GUID and default importer metadata. Existing descriptors stay in the comparison.

These rules only affect publication after a build. They do not exclude settings files, metadata or whole directories from lookup. Changing the source settings before the next synchronized run changes the key. A change to Unity or its packages can introduce a new write. Inspect `NOT_STORED` and compare the affected files before updating the predictions.

A first `MISS` may report `DERIVED` before `STORED`. Repeating the same synchronized check should give `HIT` with the same key. Verify both runs completed the scenarios. `BYPASS` requests a fresh player or indicates dirty inputs. The cache never uses timestamps to establish equality and never accepts an arbitrary executable.

Escape hatch:

```powershell
python Tools/harness.py run --files Assets/Emberdelve/Editor/EmberdelveEcsWorldGates.cs --no-build-cache
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Run-All.ps1 -Set NetEcsPlayer -NoBuildCache
```

Retention (28 Dec 2026). Run `./Tools/Clean-Artifacts.ps1 -Main -PrimaryIfIdle` from the development checkout for a preview. Add `-Apply` to prune. The script uses the runner mutex and skips an occupied mirror. Run-All still requests a daily pass. On the owner's PC the hourly Windows task `DakaDaka - cleanup (clean_handoff)` also runs when logged in, including on days where runs use `-NoClean`. The two paths share the [retention rules](../AGENTS.md#verification-artifacts-owner-decision-28-december-2026). Add a `KEEP` file before relying on an old player or recording. A link in a report may expire. The ECS baseline archive and its SHA-256 inventory remain available.

HarnessCache keeps the three most recently used entries (hits touch the manifests). Unreferenced payloads and stale temporary manifests expire after an hour. HarnessPlayers retains each profile and its newest previous payload. Unfinished `.next-*` directories expire after an hour. Reuse avoids compilation/build processing, but still hashes inputs/outputs and materializes a stable player directory when its content differs. Windows uses native CNG streaming SHA-256 (tested against standard SHA-256); other editor platforms use the managed implementation. For the [30 December comparison](VERIFICATION_COSTS.md#кэш-сборок-после-исправления), NetEcsPlayer and NetEcsRaid together took 58.5 s on a hit and 96.4 s with a forced build on the warm mirror. The actual savings depend on the profile and the cost of the incremental build.

## Existing direct interface

`Tools/Run-All.ps1 -Set <gate-list-or-set> [-EditMode] [-Build] [-NoBuildCache]` stays available.
`-SkipGates -EditMode` runs only NUnit. Plans are copied to each run's selection-plan.json; run.json also records cache/selection options. `Tools/Get-WorkStatus.ps1` prints concise results and distinguishes explicit cancellation from a discovered regression.

Start PowerShell in the development Git root and use the scripts from that checkout. All Windows batch entry points validate the source and the mirror. Each mirror has its own process lock across synchronization, tests and builds; a busy Editor or a remaining Unity lock makes a mirror busy.

Mirror pool (1 Dec 2026): `../DakaDaka_ci` is the primary mirror; extra disposable mirrors are listed in `Logs/local-testing/mirror-pool.json` (machine-specific, not in Git) and created with `Tools/New-TestMirror.ps1 -Path D:\DakaDaka_mirrors\<name> [-Purpose tests|review]`, which seeds the Library from the primary, synchronizes, runs a short fixture and only then marks the mirror ready. Named sets (including `ecs`) and Net* gates require the primary for its firewall rules and cached HarnessPlayers. Without `-Mirror`, EditMode and local gates prefer the first ready tests mirror. Ordinary builds prefer the last ready tests mirror to keep its build cache warm. Local checks may fall back to primary. When any extra tests mirror is ready, builds queue for that pool even if all its projects are busy. `-Purpose additional` excludes primary for these jobs. `-Purpose review` selects a review mirror for visual work. When every candidate is busy it queues for `-MirrorWaitSeconds` (30 min) and prints who holds each mirror once a minute, instead of refusing at once. Keep evidence under the primary or mirror Logs directory. The network build shortcut also uses this runner and keeps its existing default player location. A focused verification can pass `-EditMode -EditModeFilter <fixture>`.

Only one runner owns a mirror at a time. Do not launch overlapping runs on the same mirror; let Run-All pick or queue. No package upgrades, changes to game assertions, or main-Editor Play mode are required for this harness.

### Parallel checks

Use `python -B Tools/harness.py plan --parallel --since <checkpoint> --json` to see the jobs. Run the same selection with `python -B Tools/harness.py run --parallel --since <checkpoint>`. An explicit `--files` slice works too. Without `--parallel` the default stays a single runner.

The planner reserves primary for Net* gates and named sets. With extra mirrors it creates up to two other batches for builds, EditMode and local gates. With one extra project those three operations may share a batch. Without extras it combines the selection on primary. For each flexible batch, PowerShell chooses a free project when acquiring the lock. A busy ci2 therefore leaves ci3 available. Only jobs with no primary-only sibling can fall back to primary. Review and unready mirrors stay outside this pool.

Each job has its own log and selection file. The parent checks the run stamp, plan path, actual mirror against the eligible list and success before reporting results in `Logs/harness/<stamp>-plan/summary.json`. Check `phaseSeconds.mirrorWait` in the child's `run.json` to distinguish queue time from import and execution. [Timing comparison](VERIFICATION_COSTS.md#ожидание-зеркала).

### Concurrent builds and network checks

For separate tasks, run `Tools/Run-All.ps1 -SkipGates -Build` and `Tools/Run-All.ps1 -Set NetEcsPlayer,NetEcsRaid` in independent sessions. Start both in the development checkout. With this machine's pool the build tries ci3, then ci2, and waits for one of them. Only a pool without ready tests mirrors falls back automatically to primary. Use `-Mirror ../DakaDaka_ci` for an explicitly pinned control run. The network process always uses primary. A single Run-All with gates and a build intentionally retains one synchronized project and runs those phases in order. Use the planner's `--parallel` flag to separate independent jobs in one plan.

Development, ordinary Release and instrumented raid samples use the same routing. The build editor writes to its own `Builds/Playable/<stamp>`, then copies the result to the usual development output. Publication uses a separate mutex. Use distinct output directories to retain different players. Never target a mirror with `-PlayableOutput`. Review checks validate the recorded producer and still launch Development players from the primary net-final path. Startup comparisons lock the recorded build projects. No extra firewall rules are needed.

`-MeasureReleaseBuild` remains on primary for consistent timing. An unpinned `-NoSync` build stays on primary to avoid reusing an arbitrary stale tree. The first build on another mirror may need to populate its Unity Library and Burst cache. If an existing tests mirror lacks the primary project's compiled shader variants, run `Tools/Seed-BuildShaders.ps1 -Mirror D:\DakaDaka_mirrors\ci3` once during an idle period. The script waits for both leases, checks their Unity versions and copies missing shader cache blobs only. It never replaces existing entries. New mirrors already receive a Library through New-TestMirror.

Compare both jobs' completion times as well as `phaseSeconds.mirrorWait`. See [the build and network measurements](VERIFICATION_COSTS.md#сборка-и-сетевые-проверки).

## Tools / skills

For interactive Editor work, use the [Unity MCP routing rule](../AGENTS.md#unity-pipeline). Prefer `unity` for development and `unity_ci` for interactive mirror verification. For visual review follow the [shared capture procedure](../Tools/LocalTesting/unity-tester/references/graphical-review.md). The runner owns batch and real-process checks. Use the existing computer-use tooling for actual visual/input acceptance and installed Unity UI/animation-specific skills when their tasks arise. The installed Memory Profiler and Recorder packages are useful during measured performance/visual passes, not every edit. Git + this document + AGENTS are sufficient for task handoff; no new MCP server or external service is needed for this optimization.

A separate project skill would duplicate these instructions today. Consider one only when a reusable workflow spans multiple projects. Do not install plugins or add background services merely because they exist.

## Raid process and rewind samples

For separate memory figures, use `Tools/Run-RaidComparison.ps1 -BuildRun <stamp> -ProcessPair -ReviewMirror` with a successful Development build or an instrumented Release. Use the same build again after driver-only edits. The runner leases the existing primary `net-final` player, checks its localhost rules and creates two empty profiles. The dedicated server has no graphics device. The client renders offscreen. Each role reports readiness with the first-floor start tick. Matching ticks release a common measurement window after warmup. No desktop input, sound or personal saves are required.

The runner prints the result directory. Use `process.csv` for private bytes and working set by PID. Use each role's `memory.csv` for Unity and managed memory, and `frames.csv` for frame measurements. The `-1` sentinel means unavailable. Require valid startup probes before using allocation data. Windows 3D-engine utilization is a percentage over a polling interval. For GPU time use only positive Unity durations at distinct device timestamps. A hidden camera may supply none. See [measured availability](ecs-migration/raid-measures.md#счётчики).

For the longer C1 check set `EMBER_SAMPLE_REWIND=1` only for the test process. It adds 60 paired attacks to the existing two-client gate at 150 ms RTT with 1% packet loss. Keep the environment variable unset for the ordinary gate.

```powershell
powershell -NoProfile -NonInteractive -Command '$env:EMBER_SAMPLE_REWIND="1"; & ./Tools/Run-All.ps1 -Set NetEcsSlice'
```

Check `gates/rewind.csv` and the run summary. Each source and round must have one predicted contact and at most one applied hit. The final column repeats the number of historical contacts in the **pair**. Count this field once per round.

## Windows Firewall (one-time local setup)

The Development Player starts Unity PlayerConnection even in offline mode. For raid comparisons use `Tools/Run-RaidComparison.ps1 -BuildRun <stamp>`. It checks the existing TCP and UDP localhost rules for the exact primary `Builds/HarnessPlayers/net-final/EmberdelveNet.exe` path before starting any Development Player or a Player with connection settings in boot.config. Missing or unreadable rules stop the launch. The runner never changes Windows settings.

The script checks the packaged file inventory and SHA-256 digests, reuses identical files and swaps the full directory only with the Player stopped. It keeps the previous generated directory for normal retention. For a functional check, add `-ReviewMirror`. The review project holds the logs and profiles. A separate lock protects the primary `Builds/HarnessPlayers/net-final` directory through publication and Player exit. The baseline replay uses the same lock and cleanup skips a busy primary payload. Run-All excludes Builds from sync and can use the primary Editor and `net-proof` concurrently. A Release without PlayerConnection settings needs only the review project. The recorded build stays intact.

For FPS or profiling, omit `-ReviewMirror` to reserve the primary project and keep other heavy work off the machine during measurement. Concurrent functional runs do not establish frame-rate performance.

The old timestamped executable paths created repeated program identities (538 matching application filter entries observed). Tests now keep two fixed executable paths across builds. Existing old firewall entries are left untouched.

`Tools/Configure-TestFirewall.ps1` previews four rules. `-Apply` requires one administrator confirmation and allows only IPv4 localhost 127.0.0.1 for those exact programs (TCP/UDP, all network profiles); no LAN/Internet inbound access or global notification change. `-Remove` removes only those script-owned rules. Windows rejected explicit IPv6 loopback in this rule type, so IPv6 is not configured. Current test transport uses IPv4 localhost.

Rules were installed on 8 November 2026. Project moves require reconfiguration; the script refuses silently replacing rules owned by another path. Multiplayer LAN/release permissions are a separate decision. See Microsoft Windows Firewall rules documentation: https://learn.microsoft.com/en-us/windows/security/operating-system-security/network-security/windows-firewall/rules

Review input: opt-in --ember-review-dir uses synthetic Keyboard/Mouse layouts that run in the background. This permits independent input for two player windows without taking OS focus. Normal launches and native input devices retain their focus policy. Inspect matching ack id and deviceKeyFramesPressed plus the rendered outcome; ok=true alone only confirms command delivery, not gameplay success.
