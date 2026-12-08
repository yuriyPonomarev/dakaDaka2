---
name: dakadaka-first-person-arms
description: Model, rig, fit or review DakaDaka first-person forearms, hands and fingers, including grips, equipment, camera clearance, glove and bracer fit.
---

# first person arms

Use the project [asset pipeline](../../../Docs/AI-Pipeline/README.md) and [asset standards](../../../Docs/AI-Pipeline/ASSET_STANDARDS.md).

- Read the active report in `Docs/CURRENT_WORK.md`, and inspect `Assets/Emberdelve/Runtime/Player/FirstPersonArmsDriver.cs` and the current rigs. Confirm the bare-arm baseline and class equipment before adding any swappable cover.
- **Mandatory parity (owner, 7 Dec 2026):** first person is the third-person body seen from its eyes, and only the camera differs. The hands, fingers, weapon, the weapon's place and the motion equal the third-person body's. Third person is the source: share its code or data, never tune a first-person-only grip or view-model offset. Compare both views from the same weapon-relative cameras by numbers ([rule](../../../AGENTS.md#first-person-matches-third-person-mandatory)).
- Model wrist, thenar volume, palm and individual digits against anatomy references. Give fingers separate control, preserve wrist bend loops and fit the same palm to the established attachment. Check fingertips against each held prop during equip, idle, swing, block and recovery. Test both arms, alternate weapons and any equipped covers through the actual camera.
- Example: sample the off hand around the two-handed sword grip through its combo and measure drift. Run Hands and Visual under the project contract, record real motion and list any clipping by frame. Still images support proportion review only.
