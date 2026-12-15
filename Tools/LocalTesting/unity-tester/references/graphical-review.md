# Visual verification in Unity

## Choose the capture mode

- Run ordinary gates and EditMode checks through the harness with hidden `-batchmode -nographics`. For automated rendering use a hidden mirror Editor with `-batchmode` and graphics enabled. `Tools/Art/RunBatchRaidCameraReview.ps1 -Mirror <absolute-mirror> -SyncedRun <run-stamp> -Seed <seed> -Class <archer-or-warrior>` captures offscreen frames through the real Solo raid entry point. Confirm that the review camera produces readable frames through the scenario and that the frames change as expected. Check the actual renderer, resolution, scenario and frame progression alongside the output files.
- Leave audio output muted in ordinary verification and offscreen camera captures. The Windows runners pass `-disableaudio` to Unity 6000.2.5f1, which uses FMOD's silent output. Pass `-EnableAudio` to a test runner only for an explicitly requested audio test with a verified background capture path. The opt-in travels to that test's proof clients. Builds and mirror imports stay silent.
- For long captures, use the configured review mirror in `Logs/local-testing/mirror-pool.json`. Synchronize it through the harness with `Tools/Run-All.ps1 -Purpose review -SkipGates -EditMode -EditModeFilter <fixture>`. For every run, verify the absolute mirror path, take its lease and confirm it is idle. Set `--ember-profile-dir` to a fresh directory under the mirror's `Logs/acceptance/<run>/` before opening the scene or entering Play. Record transient settings so they can be restored.
- A review that needs an interactive GameView, Recorder audio or desktop input requires a verified way to capture the requested result without activating the mirror window or capturing the desktop. Defer that review when this capability is unavailable. The legacy wall surface, traversal, module joins, layout family and Pixelfx scripts need GameView and Recorder audio and report `DEFERRED` before launching an Editor. The gate wrapper still records its batch result in `DONE` and writes any deferred `-Relaunch` to `wrapper.log`.

## Record and deliver

1. Start the selected capture before the action. Keep the rendered frames, MP4 and measurements together under `Logs/acceptance/<run>/`. Frames go after 7 days, and a mirror's logs go entirely ([verification artifacts](../../../../AGENTS.md#verification-artifacts-owner-decision-15-december-2026)). Lasting evidence is the MP4, GIF or contact sheet with its measurements in this checkout; put a `KEEP` file in a folder only when its frames must stay. Record only what the change affects, one recording per decision. For a review that requires audio, record Unity game audio through the outcome.
2. Execute the assigned scenario with real frame progression. For a player scenario, wait for a living actor. Preserve equipment and admission rules. For viewport checks, measure actual `Screen.width` and `Screen.height` alongside the requested dimensions.
3. Check that the saved evidence shows the action and its result. For recorded game audio, check the audio track as well. Attach the video in the current chat after each run with the scenario and outcome. If background capture fails, keep the evidence and report the blocker. Include which parts of visual or audio review remain open.
4. Restore transient settings. Stop Play and close the verified review Editor owned by the run. Confirm its exit and lock release. Leave held Unity lock files intact. Report measured results and any visual or listening judgement actually performed.

## Animation video review

For animation revisions, follow the [executor and art director handoff](../../../../.agents/skills/dakadaka-animation-executor/SKILL.md). Record the game camera for integration proof and label any authoring preview with its stage. Preserve each version's MP4 and timecodes. The coordinator publishes the director's review with the local video link in the current user chat before the executor acts on the notes.

## Architecture depth and joins

Apply this checklist when geometry, imported models, placements or architectural materials change. Scope the review to affected joins; this does not require a new broad automated suite.

- **Depth / z priority:** no coplanar duplicate opaque surfaces. Locate competing faces and remove redundant geometry or give the intended layers real geometric separation. Do not mask a bad join with renderQueue, sorting priority or material depth bias. Inspect moving camera views for z-fighting/flicker, including oblique angles and distant views.
- **Stairs:** inspect each tread/riser boundary, stair underside where visible, and top/bottom landing transitions. Remove exposed overlapping faces, gaps and protrusions; internal construction overlap must not create competing visible surfaces.
- **Arches and walls:** fit each arch's actual left/right springline to the supporting masonry tops and depth. Overall renderer bounds alone cannot establish contact. Reject floating ends, cut-through supports and unsupported spans. Wall spans must read as solid masonry, not columns tiled as a substitute for a wall.
- **Doors and module seams:** view the leaf/frame/adjacent masonry closed, open and throughout motion. Check adjacent module floor, wall and opening joins in both connector orientations; reject clipping, doubled surfaces and unintended cracks.
- **Actual Play evidence:** orbit or sweep the game camera close and far, from both sides and oblique angles while real frames advance. Visit multiple affected module instances/types and more than one generated seed, including both connector orientations. Record module IDs, seed, view direction and inspected joins with the video and representative screenshots. A static prefab view or one favorable screenshot is insufficient.
- **Acceptance:** inspect the saved screenshots and recording. Any visible flicker, gap, floating support, intersecting part or broken join is a failed visual result even when geometry tests and gameplay gates pass. Preserve the failed artifact and name the defect; correct it and repeat the affected views before claiming acceptance. Missing/unreadable evidence leaves visual verification incomplete.

## Existing D4c1 viewport probe

Run this viewport probe only in a verified background scenario that preserves the actual GameView dimensions and frame progression. Call Prepare and Measure separately, allowing real frames to advance between them. Use the CLI examples below when the evidence checker requires its JSON envelopes or when the mirror MCP tool is unavailable.

```powershell
unity command script run --project-path <absolute-mirror> --format json -- --file AgentScripts/ReviewD4c1.cs --entry ReviewD4c1.Prepare
unity command script run --project-path <absolute-mirror> --format json -- --file AgentScripts/ReviewD4c1.cs --entry ReviewD4c1.Measure
```

Store both JSON envelopes. Check the command and script results, failures, actual viewport and measured bounds. Unity can defer UI child destruction until the frame boundary. For this helper, `python Tools/LocalTesting/summarize_render.py <prepare.json> <measure.json>` checks the recorded measurements. Retain the raw JSON and screenshot with the video.
