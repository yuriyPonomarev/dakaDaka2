# Combat reaction feedback - 30 Nov 2026

User request (30 Nov, after the combat review): make the block and parry lockouts visible. Until now the authority already refused an attack after a held hit (0.45 / 0.90 / 1.30 s), after a parried attack (1.267 s, two-handed 1.133 s) and after a broken guard (0.80 s), but nothing showed it: no pose, no HUD, and a network client only learned of it from the server's refusal.

## Reference (decoded, `D:/DarkAndDarker-decoded/pakchunk500-Windows/DungeonCrawler/Content/DungeonCrawler/`)

- `Item/Weapon/ArmingSword/Animations/AM_ArmingSword_Deflected.json`: an `UpperBody` slot montage, 1.266667 s at play rate 1.0, section `Default` -> `Loop`.
- `AM_ArmingSword_Block_Weak / _Mid / _Heavy.json`: `UpperBody` slot, 0.45 s x1.0, 0.9009 s x1.11, 1.30435 s x1.15 (the durations pass 2 already uses).
- `Data/Generated/V2/Item/ItemEffect/Id_ItemEffect_DeflectReactionState.json`: the deflect is a tag-only state `State.Character.Act.React.Deflect` (event `Ability.Player.Act.React.Deflect`).
- Not decodable: the bone tracks of `AS_ArmingSword_Deflected` and the block sequences (only compression settings and length decode). The poses below are therefore OUR design; only the timing and the fact that they are upper-body reactions come from the reference.

## What changed

- `Runtime/Combat/CombatReaction.cs` (new): `CombatReactionKind` (BlockWeak/Mid/Heavy, Deflected, GuardBroken), `CombatReactionState` (kind, remaining, duration; sanitised), `ICombatReactionSource`, `CombatReactionRules` (block strength by impact power / resist with the existing thresholds, priority broken > parried > block, HUD label, rise-hold-ease envelope). `CombatFlowRules.BlockReactionSeconds` now calls these rules, so the lockout and the shown reaction cannot disagree.
- `Runtime/Combat/LocalCombatAuthority.Reactions.cs` (new) + three one-line hooks in `LocalCombatAuthority.Swings.cs`: when a lockout stamp is written, its start, end and block strength are remembered. `TryGetCombatReaction` reports a reaction only while its own lockout still runs; pruned with the swing-side state. No rule reads it.
- `Runtime/Player/PlayerRig.cs`: `CombatReaction` (authority offline / on the host, replicated value counted down on a thin client) and `ApplyReplicatedCombatReaction`.
- Network: `CombatReactionWire` (kind, duration, end in server time) in `Net/NetCombatWire.cs`; owner-only `NetPlayerRig.CombatReaction`, written by `NetCombatServer.PublishVitals` only when a new reaction starts (jitter under 50 ms is not rewritten), logged as `combat-reaction id=.. kind=.. duration=..`. Protocol 49 -> 50.
- HUD (`Runtime/UI/HudController.cs`): a cue under the combo pips: `BLOCKED` / `BLOCKED  HARD` / `BLOCKED  HEAVY` (steel, heavy in pale gold), `PARRIED` (amber), `GUARD BROKEN` (red), with a bar that drains with the lockout.
- First person (`Runtime/Player/CombatReactionPose.cs` new, `FirstPersonArmsDriver.cs`): the shown hands are knocked out of their pose and eased back over the last 55 % of the lockout (rise over the first 12 %). Held hit: the guard is pushed back toward the face and the blade tipped back (up to 11 cm and 16 degrees for a heavy hit; a shield takes the push instead of the sword hand). Parried attacker: the weapon bounces back and up, blade thrown back (15 cm, 38 degrees). Broken guard: knocked down and out (a shield down and to the left). A block reaction still allows the riposte, so the player's own swing fades the block push out (`CombatReactionPose.Scale` by 1 - swing weight). The authority's guard volume (the weapon rig) does not move.

## Evidence

- Working Editor (clean_handoff): compiles with 0 errors.
- EditMode: `CombatReactionRulesTests` 5/5 and `CombatReactionWireTests` 3/3 (run together as the `CombatReaction` filter, 8/8), `GuardTimingRulesTests` 5/5, `AvatarCombatWireTests` 20/20, `NetLaunchArgsTests` 27/27.
- Gates extended: ProjectileBlock (the real player's blade block reports its block reaction with the lockout's remaining time and length; the attacker is reported as parried exactly when it is deflected), CombatHud (new section: cue hidden / PARRIED full bar / drains to a quarter / heavy label / hidden when over).
- Mirror gates: see CURRENT_WORK (the mirror was held by another session's open Editor when the slice was finished; the run waits for it).

## Limits and open items

- A broken guard never happens in the current rules (`BladeGuardRules.IsGuardBroken` returns false by design: "the force of a blow never pierces a guard"). The GuardBroken cue and pose exist for when that changes; today only the block and parry reactions can be seen.
- Other players and rival bots do not show these reactions on their bodies yet (needs a field on `AvatarCombatWire` and `RemoteWeaponPresentation`).
- Bow and crossbow guards return early in the arm solver, so their first-person pose does not get the knock-back; the HUD cue still shows.
- No sound and no camera kick for the reactions.
- Not reviewed in motion. The poses need the recorded first-person review from the shared visual procedure before acceptance.
- Uncommitted. `LocalCombatAuthority.Swings.cs` also carries another session's uncommitted two-strike change; committing this slice needs those hunks separated.
