# Visual verification in Unity

## Before Play

- From the development checkout, verify the absolute project path of a separate, visible Editor for a synchronized mirror: the review mirror from `Logs/local-testing/mirror-pool.json` for long recordings (synchronize it with `Tools/Run-All.ps1 -Purpose review -SkipGates -EditMode -EditModeFilter <fixture>`, so test runs are not blocked and other sessions' `unity_ci` clients, which point at `../DakaDaka_ci`, cannot stop its Play mode), otherwise `../DakaDaka_ci`. Prefer the `unity_ci` MCP connection for review commands. Confirm its reported path is the mirror and that the coordinator owns this review session, then bring its Game view forward. If a command requires the CLI, pass the same absolute mirror path with `--project-path`.
- Start the mirror Editor with `--ember-profile-dir` pointing to a fresh directory under its `Logs/acceptance/<run>/`. Confirm the actual argument before opening the review scene or entering Play. Keep personal saves and the user's working Editor outside the scenario.
- Check the assigned scene, Play state and transient settings. Use the installed Pipeline command catalog and the versioned helper for the task. Record the original settings so they can be restored.

## Record and deliver

1. Start Unity Recorder before the action. Record the visible Game view and Unity game audio through the outcome. Save the MP4 and evidence together under `Logs/acceptance/<run>/`.
2. Execute the assigned scenario with real frame progression. For a player scenario, wait for a living actor. Preserve equipment and admission rules. For viewport checks, measure actual `Screen.width` and `Screen.height` alongside the requested dimensions.
3. Open the MP4, verify that it shows the action and its result, and check the game audio track. Attach the video in the current chat after each run with the scenario and outcome. If display or recording fails, diagnose and retry on the mirror. Report the blocker if a usable recording cannot be produced.
4. Restore transient settings and window changes. Stop Play and gracefully close only the verified review Editor owned by the run. Confirm its exit and lock release. Leave Unity lock files intact. Report measured results and any visual or listening judgement actually performed.

## Architecture depth and joins

Apply this checklist when geometry, imported models, placements or architectural materials change. Scope the review to affected joins; this does not require a new broad automated suite.

- **Depth / z priority:** no coplanar duplicate opaque surfaces. Locate competing faces and remove redundant geometry or give the intended layers real geometric separation. Do not mask a bad join with renderQueue, sorting priority or material depth bias. Inspect moving camera views for z-fighting/flicker, including oblique angles and distant views.
- **Stairs:** inspect each tread/riser boundary, stair underside where visible, and top/bottom landing transitions. Remove exposed overlapping faces, gaps and protrusions; internal construction overlap must not create competing visible surfaces.
- **Arches and walls:** fit each arch's actual left/right springline to the supporting masonry tops and depth. Overall renderer bounds alone cannot establish contact. Reject floating ends, cut-through supports and unsupported spans. Wall spans must read as solid masonry, not columns tiled as a substitute for a wall.
- **Doors and module seams:** view the leaf/frame/adjacent masonry closed, open and throughout motion. Check adjacent module floor, wall and opening joins in both connector orientations; reject clipping, doubled surfaces and unintended cracks.
- **Actual Play evidence:** orbit or sweep the game camera close and far, from both sides and oblique angles while real frames advance. Visit multiple affected module instances/types and more than one generated seed, including both connector orientations. Record module IDs, seed, view direction and inspected joins with the video and representative screenshots. A static prefab view or one favorable screenshot is insufficient.
- **Acceptance:** inspect the saved screenshots and recording. Any visible flicker, gap, floating support, intersecting part or broken join is a failed visual result even when geometry tests and gameplay gates pass. Preserve the failed artifact and name the defect; correct it and repeat the affected views before claiming acceptance. Missing/unreadable evidence leaves visual verification incomplete.

## Existing D4c1 viewport probe

Call Prepare and Measure separately, allowing real frames to advance between them. Use the CLI examples below when the evidence checker requires its JSON envelopes or when the mirror MCP tool is unavailable.

```powershell
unity command script run --project-path <absolute-mirror> --format json -- --file AgentScripts/ReviewD4c1.cs --entry ReviewD4c1.Prepare
unity command script run --project-path <absolute-mirror> --format json -- --file AgentScripts/ReviewD4c1.cs --entry ReviewD4c1.Measure
```

Store both JSON envelopes. Check the command and script results, failures, actual viewport and measured bounds. Unity can defer UI child destruction until the frame boundary. For this helper, `python Tools/LocalTesting/summarize_render.py <prepare.json> <measure.json>` checks the recorded measurements. Retain the raw JSON and screenshot with the video.
