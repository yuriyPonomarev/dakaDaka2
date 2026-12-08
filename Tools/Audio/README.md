# Dungeon-synth raid music (30 November 2026)

Owner request: free music in the style of the owner's dungeon-synth reference, a livelier opening pad, a combat version and smooth transitions both ways. Original deterministic synthesis; no samples, downloads, model service or credits. Regenerate both loops from the primary checkout:

```powershell
node Tools/Audio/SynthesizeDungeonSynthAmbience.cjs Assets/Emberdelve/Resources/Emberdelve/Audio --speed 0.75 --metrics Logs/acceptance/dungeon-synth-ambience-20261130/v6-no-bassoon/metrics-installed.json
```

`--speed` is a tape-speed factor (default 0.75): the composed buses are stretched circularly before the hall and tape stages, so everything plays slower and lower while the reverb, hiss and seam stay natural. The owner asked for "lower and more drawn out", heard half speed (0.5, an octave lower) and chose the middle: the installed loops use 0.75, 132.41 s at an effective 43.5 BPM, about a fourth lower; a 30 Hz two-stage high-pass removes the sub-sonic remainder of the lowest drums. `--demo <file.wav>` additionally renders a 150-second explore -> combat -> explore preview using the runtime blend rule. Output is byte-identical between runs.

Arrangement: D minor, 58 BPM, 24 bars (A: Dm Dm Bb C Dm Gm Bb A; B: Dm C Bb C Dm Bb Gm A; C: Gm Dm Bb F Gm Dm C Dm). Shared bed in both loops: loop-locked drones, cavern air, bass and a string-machine pad whose notes morph between dark and bright filters, bloom after the attack, breathe and chorus; in the opening section the pad's top voice is a moving half-bar line with suspensions. Exploration plays the shared strings at half level (the opening line at a quarter) and carries the harmony on winds instead, after the owner found the strings too even: a horn section in staggered, swelling entries whose brightness follows loudness, and a clarinet on the opening's moving top line. A bassoon walking bass was tried and switched off (`BASSOON_ON`) when the owner found three winds too busy. It also adds plucked arpeggios, a flute theme with tape echo, a distant bell, timpani and a choir that builds through the sections. Combat adds sixteenth-note war drums and frame drum with fills, a galloping low-string ostinato, brass stabs, high tremolo strings, a full choir and the B theme on a low horn. Freeverb-style hall (one wet gain for both loops), wow/flutter, 9 kHz tape low-pass, gentle saturation with common gain staging and hiss. Notes, reverb and filters wrap circularly, so both loops are seamless.

Runtime: `DungeonAmbience` starts both clips on one DSP time and re-aligns the combat source only while it is silent. `CombatMusicBlend` rises in 1.5 s, holds 8 s after the last combat fact and releases over 6 s (equal-power gains). Combat facts: local player damaged by a non-neutral source, local player dealing damage, guard contact, or an `EnemyAgent` targeting the local player winding up an attack within 15 m. A merely nearby enemy does not trigger the music. On network clients no `EnemyAgent` exists, so only the event facts apply.

Checked: EditMode `RaidReadabilityTests` 10/10 (both loops stereo 48 kHz 132.41 s with equal sample counts; blend timing). Not yet checked: mirror Play recording, network client, owner listening.

# Dark fantasy ambience (22 November 2026, superseded)

Original deterministic synthesis recovered from Sol's interrupted 21 November work and completed in the primary handoff checkout on 22 November 2026. No downloaded audio, reference-game recording, external samples, model service or API credits are used.

Regenerate from the primary checkout:

```powershell
node Tools/Audio/SynthesizeDarkFantasyAmbience.cjs Assets/Emberdelve/Resources/Emberdelve/Audio/DarkFantasyAmbience.wav
```

The user's follow-up replaces the drone with a melodic 48-second stereo PCM16/48 kHz chamber arrangement. Twelve bars at60 BPM move through D minor, B-flat, G minor and A dominant. Synthesized cello/viola, low horn, breathy woodwind melody, harp and sparse frame drum form six timbres. Three melodic phrases and restrained plucks keep space for game cues. Notes and room-reflection tails wrap around a circular buffer, preserving the loop without truncation. The audio importer keeps stereo and compresses in memory; one listener-relative source fades between outdoor/covered room levels. Short per-flame crackle emitters have been removed. World footsteps, combat and door cues remain spatial.

`AmbienceIntegrationReview.cs` is a mirror-only verification helper, not a runtime game script. Copy it to `DakaDaka_ci/Assets/Editor/`, then invoke `AmbienceIntegrationReview.Build` in batch mode for the merged door/module assets. Invoke `AmbienceIntegrationReview.Run` in a separate visible mirror Editor for an ordinary Solo raid recording. It preserves the real player camera, HUD, AI and lighting, starts capture near the audio loop boundary, and checks playback/disable/re-enable/resource ownership. Never run this helper in the primary Editor.

The melodic audio's source hash and measured peak/RMS/seam are recorded under `Logs/acceptance/ambience-20261122/melodic/audio-metrics.json`. Peak−3.50dBFS, RMS−14.74dBFS, no clipping, loop-edge sample steps6/6. Runtime recording and test results are separate evidence; generation alone is not an audio acceptance claim.

The first live check migrated the existing raid cameras and network player prefab to include the missing AudioListener. Future player cameras receive it from `EmberdelveLevelBuilder`; remote/bot presentation disables it as usual. The old drone recording passed13 playback/lifecycle checks; it does not validate the later melody/art revision. New reviews accept `-emberdelveRaidSeed N` and save a6-second first-person look sweep with game audio under `Logs/acceptance/ambience-20261122/melodic-review-N`. They require `--ember-profile-dir` pointing to an isolated directory under the mirror's `Logs/acceptance/`; the helper refuses ordinary personal saves. Camera/HUD/AI/lighting remain ordinary during recording. Only the subsequent component disable/re-enable/destruction checks pause simulation, preventing combat death from invalidating the live-player precondition. The complete helper has14 checks.
