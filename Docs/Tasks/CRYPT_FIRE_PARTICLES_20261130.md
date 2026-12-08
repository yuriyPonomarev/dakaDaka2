# Low-poly fire and light particles for the crypt demo scenes (30 Nov 2026)

Owner request: work on the light and fire particles; clarified the same day that the target is the low-poly
version (the crypt demo scenes) and that the particles must be in that style. A first pass on the raid's standard
modules was rolled back (nothing of it remains in the project; code kept in `Logs/review/fire-raid-shelved/`).

## What exists in the scenes

Flames are authored as faceted tongues (vertex kind 4 of `CryptDemoSurface.shader`, swayed in the vertex shader);
light is all shader-side (`CryptDemoLamps`: lamps, warm haze pools, cool shafts, fog banks, the held torch). There
were no particles.

## Reference (decoded with `Tools/DarkerReference/zen_decode.py`)

- `FX/Work/Effect/BG_FX/TorchFire/FXS_TorchFire_002B_NoEffectType`: flame sprites (local space, pivot low), a glow
  sprite, world-space smoke, velocity-bound sparks. Rates and sizes are in compiled scripts and were not decoded.
- `FX/Dust/PS_DustFloating_01`: 800/s, 7-10 s, 0.8-1.2 cm, +-3 cm/s, 10 x 10 x 5 m box, alpha in/out, 5 s warm-up.
- Owner's recording (2.0-2.1 s, 14.0 s): ragged tongues, a thin smoke thread, single sparks.

Adaptation (our own look): faceted mesh particles and pixel motes instead of sprites; no glow sprite (the scenes'
warm haze pools already do that job).

## Implementation (all new files; no builder, scene or existing script changed)

- `Assets/DakaDakaCryptDemo/CryptFireParticles.cs`: added at runtime to every scene with `CryptDemoLamps`. Finds
  each fire in the scene's readable crypt-shader meshes (flame triangles welded into tongues, tongues grouped by
  their roots), classifies candle / torch / brazier and warm / cold, and builds per fire:
  flame shards (flat octahedral flakes born at the tongue tips, stepped white-gold -> orange -> ember red, tumbling
  and shrinking), ember cubes (world space, turbulence, bursts) and dithered smoke puffs (icosahedra). Candles get
  none (533 of them in the mini-map). Fires beyond 30 m are switched off. Dust: 480/s, 7-10 s, 0.9-1.5 cm pixel
  motes in a 12 x 5 x 12 m box following the camera.
- `Assets/DakaDakaCryptDemo/CryptParticle.shader`: flat and solid like the Faceted Surface; fading is a 4x4 ordered
  dither on screen pixels; lit particles (smoke, dust) use the same lamps, held torch, light shafts and distance
  mist as the surface. Transparent queue with depth writes: in the opaque queue URP's depth priming hid them.
- `Assets/DakaDakaCryptDemo/Resources/CryptParticles/{Flame,Ember,Smoke,Dust}.mat`.
- Review: `Editor/CryptFireReview.Render(scene, outDir)` (isolated preview scene in the working Editor, 30 Hz contact
  sheets) and `Tools/Art/CryptFireParticlesReview.cs` (mirror Play recording).

## Evidence

- Working Editor, preview renders `Logs/review/crypt-fire-7/{minimap,demo,court}`: mini-map 691 flames (533 candles,
  111 torches, 35 braziers, 4 cold braziers, 2 cold torches, 6 cold candles), demo 99, courtyard 179.
- Mirror Play recording (mirror synced by run `Logs/runs/20261130-060927-952`, WorldLightInteractableTests 6/6):
  `Logs/acceptance/crypt-fire-particles-20261130/CryptMiniMap/` (MP4 12 s, 1280x720, 30 fps, h264 + aac game audio;
  three stills; result.txt PASS). Ordinary Play of `CryptMiniMap.unity`; 691 flames, 152 with particles; dust 4097
  motes; brazier 32 / wall torch 5 / cold brazier 5 live shards in view; 106 far fires switched off; no console
  errors. The held torch is found too and throws sparks (world space, they trail when the view turns).
  Frames 1.5 s, 5.0 s and 8.3 s read at full size.

## Owner feedback 1 (30 Nov): sparks from the base, calmer

Shards and embers now start at the root of the fire (8 % of its height, over 85 % / 80 % of its radius) and rise
through the tongues; shards 8/s brazier, 3.5/s torch (was 20 / 9), speed 0.55-1.05 x flame height per s (was
1.2-2.2), life 0.9-1.6 s, softer spin and turbulence; embers 1.6/s brazier, 0.7/s torch (was 4.5 / 1.8), 0.18-0.45
m/s (was 0.35-1.1), bursts of 1-3. Re-recorded on the mirror (sync run `Logs/runs/20261130-100539-738`): PASS,
`Logs/acceptance/crypt-fire-particles-20261130/CryptMiniMap/` (previous take in `CryptMiniMap-v1/`).

## Owner feedback 2 (30 Nov): less dust; no sparks seen from the held torch

- Dust 150/s (was 480), at most 1800 motes.
- The held torch (owner under the camera) was found but simulated in world space: every step and hand bob left its
  sparks behind the camera (some were 20 m away). It now simulates in the torch's own space, is always a torch-sized
  fire (5 shards/s, 1.4 embers/s, embers 0.8-1.4 s), and has no smoke. Checked in the owner's open mirror Editor in
  Play (script copied, recompiled; no runner sync because that Editor was open): `held-torch/before.png` vs
  `after-1.png`, `after-2.png` under `Logs/acceptance/crypt-fire-particles-20261130/`.

## Owner feedback 3 (30 Nov): light carries further, above all the held torch

In `CryptDemoSurface.shader` and `CryptParticle.shader` (shared constants): room lamps' falloff x0.6 with gain 0.85
(about 1.3x the reach), held torch falloff 0.60 -> 0.25 with gain 0.75 (same at 1 m, +40 % at 3 m, +55 % at 5 m).
A first try that only softened the falloff (lamps x0.5, torch 0.20) washed out everything near a brazier and was
dropped. The particle shader now reads the 64-lamp arrays (`_CryptLamp64*`) the mini-map moved to. Checked in the
owner's open mirror Editor in Play from the same spot by a brazier: `light-reach/before.png`, `after.png`.

## Open

Owner approved the second take (30 Nov). Not recorded in Play: CryptDemo and the courtyard (preview renders only). Optional later: bake emitters through the builders
once the mini-map session's changes are committed.
