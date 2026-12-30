"""Content-based change planning. Standard library only; plan never launches Unity."""
import argparse
import datetime as dt
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]

# Isolated rules with known direct consumers. Include the dependent timings and the
# applicable ECS scenario in the same plan. Shared stats/catalogs remain conservative.
RULE_CHECKS = {
    "ActionSpeedRules": (
        ("ActionSpeed", "AttributeAction", "DrawSpeed", "ReloadSpeed", "InteractionSpeed", "NetEcsSlice", "NetEcsItems"),
        ("ActionSpeedRulesTests", "DrawSpeedRulesTests", "ReloadSpeedRulesTests", "InteractionSpeedRulesTests")),
    "InteractionSpeedRules": (("InteractionSpeed", "NetEcsItems"), ("InteractionSpeedRulesTests",)),
    "RaidCountdownRules": (("NetEcsRaid", "NetEcsEscape"), ("RaidCountdownRulesTests",)),
    "SkillCooldownRules": (("SkillCooldown", "SkillAuthority", "NetEcsSlice"), ("SkillCooldownRulesTests",)),
    "SkillPowerRules": (("SkillPower", "AttributeSkill", "AttributeVitals", "NetEcsSlice"), ("SkillPowerRulesTests",)),
}


# These probes compile only in a standalone player. Capture modes share one build.
CHANGED_SAMPLE = "exercise the changed mode"
PLAYER_SAMPLES = {
    "Assets/Emberdelve/ECS/App/Review/RaidPlayerSample.cs": CHANGED_SAMPLE,
    "Assets/Emberdelve/ECS/App/Review/RaidProcessSample.cs": "-ProcessPair (verify memory and counter availability)",
    "Assets/Emberdelve/ECS/App/Review/RaidRoomSample.cs": "-RoomCost (check room-cost.csv)",
    "Assets/Emberdelve/ECS/App/Review/RaidSystemCosts.cs": "-ProfileSystems (check systems.csv)",
}


def git(root, *args):
    return subprocess.run(["git", "-C", str(root), *args], check=True, capture_output=True).stdout


def paths_from_git(data):
    return [p.decode("utf-8") for p in data.split(b"\0") if p]


def snapshot(root):
    paths = paths_from_git(git(root, "ls-files", "-z", "--cached", "--others", "--exclude-standard"))
    files = {}
    for name in sorted(set(paths)):
        p = root / name
        if p.is_symlink():
            raise ValueError("Symlink cannot be checkpointed safely: " + name)
        if p.is_file():
            with p.open("rb") as stream:
                digest = hashlib.sha256()
                for chunk in iter(lambda: stream.read(1024 * 1024), b""):
                    digest.update(chunk)
                files[name] = digest.hexdigest()
        elif p.is_dir():
            raise ValueError("Nested repository/submodule needs explicit handling: " + name)
    return {"schema": 1, "root": str(root.resolve()), "files": files,
            "note": "Comparison checkpoint only; not test acceptance."}


def changed(root, since):
    candidate = Path(since)
    if candidate.is_file():
        old = json.loads(candidate.read_text(encoding="utf-8-sig"))
        if old.get("schema") != 1 or Path(old.get("root", "")).resolve() != root.resolve() or not isinstance(old.get("files"), dict):
            raise ValueError("Invalid checkpoint or checkpoint belongs to another project")
        current = snapshot(root)["files"]
        return sorted(p for p in old["files"].keys() | current.keys() if old["files"].get(p) != current.get(p))
    # Include staged, unstaged, committed changes since ref, deleted, both sides of renames, and untracked.
    git(root, "rev-parse", "--verify", since + "^{commit}")
    result = set()
    for args in [("diff", "--no-renames", "--name-only", "-z", "--cached", since, "--"),
                 ("diff", "--no-renames", "--name-only", "-z", "--"),
                 ("ls-files", "-z", "--others", "--exclude-standard")]:
        result.update(paths_from_git(git(root, *args)))
    return sorted(result)


def test_fixture(path):
    """Only narrow a conventional single-fixture file. Shared helpers and deletions stay broad."""
    source = ROOT / path
    if not source.stem.endswith("Tests") or not source.is_file() or source.is_symlink():
        return "Emberdelve"
    text = source.read_text(encoding="utf-8-sig")
    namespaces = re.findall(r"(?m)^\s*namespace\s+([A-Za-z_][A-Za-z0-9_.]*)\s*\{", text)
    types = re.findall(r"\b(?:class|struct|interface|record|enum)\s+(\w+)", text)
    if (len(namespaces) != 1 or types != [source.stem]
            or not re.search(r"\bpublic\s+(?:sealed\s+)?class\s+" + re.escape(source.stem) + r"\s*\{", text)
            or not re.search(r"\[(?:Test|TestCase|UnityTest|TestCaseSource)\b", text)):
        return "Emberdelve"
    return namespaces[0] + "." + source.stem


def select(paths, sets):
    selected, reasons = set(), []
    harness_tests, broad = False, False
    required_filters = set()
    player_checks = set()
    player_build = False
    def add(names):
        for name in names:
            selected.update(sets[name] if name in sets else [name])
    for raw in sorted(set(paths)):
        p = raw.replace("\\", "/")
        if p.startswith("/") or ".." in p.split("/") or re.match(r"^[A-Za-z]:", p):
            raise ValueError("Expected project-relative path: " + raw)
        p = p.removesuffix(".meta")
        gates, why = [], ""
        file_edit = False
        fixture = "Emberdelve"
        if p in ("Docs/ecs-migration/loot.tsv.gz", "Docs/ecs-migration/floors.tsv.gz"):
            gates, why = ["EcsBaseline"], "compare production loot and room placements with the versioned baseline"
        elif (p.startswith("Docs/") or p in ("AGENTS.md", "README.md", ".gitignore", ".gitattributes")
                or (p.endswith(".md") and p.startswith(("Tasks/", ".agents/skills/", "Tools/LocalTesting/", "Tools/Audio/")))
                or (p.startswith(".cursor/rules/") and p.endswith(".mdc"))):
            why = "documentation only"
        elif p in PLAYER_SAMPLES:
            player_build = True
            player_checks.add(PLAYER_SAMPLES[p])
            why = "standalone sample excluded from the Editor, build Development once and verify in the Player"
        elif p == "Tools/RaidProcessPair.ps1":
            player_checks.add(PLAYER_SAMPLES["Assets/Emberdelve/ECS/App/Review/RaidProcessSample.cs"])
            why = "process sampling driver only, reuse a compatible Player"
        elif p == "Tools/Run-RaidComparison.ps1":
            player_checks.add(CHANGED_SAMPLE)
            why = "capture driver only, no game code to rebuild"
        elif p in ("Tools/Run-EcsBaseline.ps1", "Tools/Measure-EcsStartup.ps1", "Tools/Architecture/measure_legacy.py"):
            harness_tests, why = True, "test the offline measurement harness; archived Release replay is explicit"
        elif p.startswith(("Tools/tests/", "Tools/Architecture/Ecs/")) or p in ("Tools/Architecture/check_layers.py", "Tools/Architecture/layers.json", "Tools/harness.py", "Tools/parallel_checks.py", "Tools/Get-WorkStatus.ps1", "Tools/Configure-TestFirewall.ps1",
                                                                    "Tools/Clean-Artifacts.ps1", "Tools/ArtifactRetention.ps1", "Tools/Seed-BuildShaders.ps1"):
            harness_tests, why = True, "harness tooling tests"
        elif (p.endswith(".cs") and p.rpartition("/")[0] == "Assets/Emberdelve/Runtime/Rules"
              and Path(p).stem in RULE_CHECKS):
            scenarios, fixtures = RULE_CHECKS[Path(p).stem]
            gates = list(scenarios)
            required_filters.update("Emberdelve.Rules.Tests." + name for name in fixtures)
            why = "pure rule, dependent timings and affected ECS scenario"
        elif p.startswith("Assets/Emberdelve/ECS/Tests/") and p.endswith(".cs"):
            file_edit, why = True, "ECS EditMode tests"
            fixture = test_fixture(p)
        elif p in ("Assets/Emberdelve/ECS/Simulation/Raid/RaidProgressSystems.cs",
                   "Assets/Emberdelve/ECS/Simulation/Raid/RaidResultSystem.cs",
                   "Assets/Emberdelve/ECS/App/RaidTeardownSystem.cs",
                   "Assets/Emberdelve/ECS/App/RaidSession.cs",
                   "Assets/Emberdelve/ECS/View/RaidGateViewSystem.cs",
                   "Assets/Emberdelve/ECS/Audio/MusicMixSystem.cs",
                   "Assets/Emberdelve/Runtime/Flow/EcsRaidProfile.cs", "Assets/Emberdelve/ECS/App/EcsRaidProfile.cs",
                   "Assets/Emberdelve/Runtime/Rules/RaidProgressRules.cs",
                   "Assets/Emberdelve/Editor/EmberdelveNetEcsEscapeGate.cs"):
            gates, why = ["NetEcsEscape"], "three floors, extraction, profile parity and world teardown"
        elif p in ("Assets/Emberdelve/ECS/Components/RaidComponents.cs",
                   "Assets/Emberdelve/ECS/Simulation/Raid/RaidSystems.cs",
                   "Assets/Emberdelve/Editor/EmberdelveNetEcsRaidGate.cs"):
            gates, why = ["NetEcsRaid"], "server clock, population, owner snapshots, late join, disconnect and timeout"
        elif p in ("Assets/Emberdelve/Runtime/Rules/FloorLayoutRules.cs",
                   "Assets/Emberdelve/ECS/Components/FloorComponents.cs",
                   "Assets/Emberdelve/ECS/Components/FloorPlanCodec.cs",
                   "Assets/Emberdelve/ECS/Authoring/FloorCatalogBaker.cs",
                   "Assets/Emberdelve/Editor/FloorCatalogImporter.cs",
                   "Assets/Emberdelve/Editor/FloorTerrainImporter.cs",
                   "Assets/Emberdelve/ECS/Components/WorldData.cs",
                   "Assets/Emberdelve/ECS/View/RoomViewSystem.cs",
                   "Assets/Emberdelve/ECS/Audio/EnemyAudioSystem.cs",
                   "Assets/Emberdelve/ECS/Net/FloorRelevancySystem.cs",
                   "Assets/Emberdelve/ECS/Simulation/World/FixtureSystems.cs",
                   "Assets/Emberdelve/ECS/Simulation/World/FloorDecisions.cs",
                   "Assets/Emberdelve/ECS/Simulation/World/FloorFixtures.cs",
                   "Assets/Emberdelve/ECS/Simulation/World/FloorNavigation.cs",
                   "Assets/Emberdelve/ECS/Simulation/World/FloorPopulation.cs",
                   "Assets/Emberdelve/ECS/Simulation/World/RoomVisibilitySystem.cs",
                   "Assets/Emberdelve/ECS/Scenes/NetworkFloor.unity",
                   "Assets/Emberdelve/ECS/Scenes/FloorContent.unity",
                   "Assets/Emberdelve/ECS/Simulation/World/FloorSystems.cs",
                   "Assets/Emberdelve/ECS/Net/FloorPlanSystems.cs",
                   "Assets/Emberdelve/Editor/EmberdelveNetEcsFloorGate.cs"):
            gates, why = ["NetEcsFloor"], "floor assembly, navigation, bot and enemy traversal, fixture replication and ghost relevance"
        elif p in ("Assets/Emberdelve/Editor/EmberdelveNetEcsItemsGate.cs",
                   "Assets/Emberdelve/Editor/ItemRecipeImporter.cs",
                   "Assets/Emberdelve/Editor/EcsLootParity.cs",
                   "Assets/Emberdelve/ECS/Components/ItemRecipes.cs",
                   "Assets/Emberdelve/ECS/Components/ItemActions.cs",
                   "Assets/Emberdelve/ECS/Simulation/Player/ConsumableSystem.cs",
                   "Assets/Emberdelve/ECS/UI/HudBindSystem.cs",
                   "Assets/Emberdelve/ECS/UI/InventoryWindow.cs",
                   "Assets/Emberdelve/ECS/View/ChestViewSystem.cs",
                   "Assets/Emberdelve/Runtime/Flow/EcsLoadoutSnapshot.cs", "Assets/Emberdelve/ECS/App/EcsLoadoutSnapshot.cs",
                   "Assets/Emberdelve/Editor/StartingInventoryImporter.cs",
                   "Assets/Emberdelve/Runtime/Rules/InventoryGridRules.cs",
                   "Assets/Emberdelve/ECS/Components/InventoryComponents.cs",
                   "Assets/Emberdelve/ECS/Simulation/Player/InteractionSystems.cs") or (
                p.startswith("Assets/Emberdelve/ECS/Simulation/Items/") and p.endswith(".cs")):
            gates, why = ["NetEcsItems"], "two clients, private bags, chest race, retries and disconnection"
        elif p in ("Assets/Emberdelve/Editor/EmberdelveNetEcsSliceGate.cs",
                   "Assets/Emberdelve/Editor/EmberdelveEcsSliceBuilder.cs", "Assets/Emberdelve/Editor/SliceRoute.cs",
                   "Assets/Emberdelve/Editor/EcsCombatReplay.cs", "Assets/Emberdelve/Editor/EcsBattlePlayback.cs",
                   "Assets/Emberdelve/Editor/EcsRosterReplay.cs",
                   "Assets/Emberdelve/Editor/CombatProfileImporter.cs",
                   "Assets/Emberdelve/Runtime/Rules/CombatMath.cs") or (
                p.startswith("Assets/Emberdelve/ECS/") and Path(p).name in {
                    "NetworkSlice.unity", "SliceRoom.unity", "SliceWarrior.prefab", "SliceAxeman.prefab",
                    "SliceInputSystems.cs", "SliceLauncher.cs", "SliceActorAuthoring.cs", "SliceRoomAuthoring.cs",
                    "SliceComponents.cs", "SliceConnectionSystems.cs", "SliceCombatSystems.cs", "SliceSpawnSystems.cs",
                    "MovementSystems.cs", "CharacterMoveSystem.cs", "SliceWorldSystems.cs", "SliceViewSystems.cs",
                    "CombatComponents.cs", "CombatTrace.cs", "MeleeSweepSystem.cs", "HitResolveSystem.cs",
                    "SkillSystems.cs", "DamageSystems.cs", "RangedSystems.cs", "VitalsRegenSystem.cs",
                    "FootstepSystem.cs"}):
            gates, why = ["NetEcsSlice"], "two UDP clients, movement, historical combat, guard, projectiles and skills"
        elif p in ("Assets/Emberdelve/Editor/EcsCueFight.csv", "Assets/Emberdelve/Editor/EmberdelveEcsCuesGate.cs"):
            gates, why = ["EcsCues"], "recorded fight and cue window"
        elif p in ("Assets/Emberdelve/ECS/Components/CueEvent.cs", "Assets/Emberdelve/ECS/Net/CueSystems.cs",
                   "Assets/Emberdelve/Runtime/Core/SceneAudio.cs", "Assets/Emberdelve/ECS/View/SceneAudio.cs", "Assets/Emberdelve/ECS/Audio/CueAudioSystems.cs", "Assets/Emberdelve/ECS/View/CombatFxSystem.cs"):
            gates, why, file_edit = ["EcsCues"], "local and snapshot reaction delivery", True
            fixture = "AudioTests"
        elif p in ("Assets/Emberdelve/ECS/Components/CollisionLayers.cs",
                   "Assets/Emberdelve/Editor/EmberdelveEcsCollisionGate.cs"):
            gates, why = ["EcsCollision"], "legacy collider inventory and ECS layer pairs"
        elif p in ("Assets/Emberdelve/ECS/Scenes/GameTables.unity",
                   "Assets/Emberdelve/Editor/GameTablesSceneBuilder.cs"):
            gates, why = ["EcsCollision", "EcsTables"], "catalog asset and room selection"
        elif (p in ("Assets/Emberdelve/ECS/App/WorldSetupSystem.cs",
                    "Assets/Emberdelve/ECS/Authoring/GameTablesAuthoring.cs",
                    "Assets/Emberdelve/Editor/EmberdelveEcsTablesGate.cs",
                    "Assets/Emberdelve/Editor/LegacyRoomNavigation.cs",
                    "Assets/Emberdelve/Editor/LegacyRuleTables.cs") or
              p.startswith("Assets/Emberdelve/Editor/LegacyTable") or
              (p.startswith("Assets/Emberdelve/ECS/Components/") and
               Path(p).stem in ("ContentBlobs", "RuleBlobs", "TableCatalogs", "BakedTables"))):
            gates, why = ["EcsTables"], "streamed ECS tables against authored values"
        elif (p.startswith("Assets/Emberdelve/ECS/Scenes/") or
              p in ("Assets/Emberdelve/ECS/App/EcsWorldProbe.cs",
                    "Assets/Emberdelve/ECS/Authoring/BootstrapProbeAuthoring.cs",
                    "Assets/Emberdelve/ECS/Components/BootstrapProbe.cs",
                    "Assets/Emberdelve/ECS/Net/ProbeJoinSystem.cs",
                    "Assets/Emberdelve/Editor/EmberdelveEcsProbeBuilder.cs",
                    "Assets/Emberdelve/Editor/EmberdelveEcsWorldGates.cs")):
            gates, why = ["ecs"], "isolated SubScene, local world and loopback in Editor and Windows"
        elif p.startswith("Assets/Emberdelve/Tests/") and p.endswith(".cs"):
            file_edit, why = True, "EditMode tests changed; no automatic gameplay replay"
            if p in ("Assets/Emberdelve/Tests/EditMode/Visual/GameAudioTests.cs", "Assets/Emberdelve/Tests/EditMode/Visual/SpatialAudioTests.cs"):
                fixture = "AudioTests"
            else:
                fixture = test_fixture(p)
        elif p == "Tools/Run-EmberdelveEditModeTests.ps1":
            harness_tests, file_edit, why = True, True, "EditMode runner: verify batched filters and result XML"
            fixture = "Emberdelve.Tests.LaunchTests"
            required_filters.add("Emberdelve.Tests.NetInventory.EcsRequestTests")
        elif p in ("Tools/Run-All.ps1", "Tools/MirrorGuard.ps1", "Tools/Run-GatesAfterEditorExit.ps1",
                   "Tools/Run-EmberdelveGates.ps1",
                   "Tools/net/Build-NetPlayable.bat", "Tools/gate-sets.json") or p.startswith("Assets/Emberdelve/Editor/EmberdelvePlayerBuildCache"):
            gates, why, file_edit, harness_tests = ["NetEcsPlayer", "NetEcsRaid"], "runner/cache: focused real-process smoke", True, True
            fixture = "Emberdelve.Tests.LaunchTests"
        elif p in ("Assets/Emberdelve/Runtime/Interaction/WorldLightInteractable.cs",
                   "Assets/Emberdelve/ECS/View/WorldLightInteractable.cs"):
            gates, why, file_edit = ["NetEcsFloor", "NetEcsEscape", "Visual"], "world-light interaction, authority and late join; focused light tests also required", True
        elif p in ("Assets/Emberdelve/ECS/View/WorldLightAppearance.cs", "Assets/Emberdelve/ECS/View/MoonlitRuinsEnvironment.cs",
                   "Assets/Emberdelve/Runtime/Feedback/WorldLightAppearance.cs", "Assets/Emberdelve/Resources/Emberdelve/LocalLightHaze.shader", "Assets/Emberdelve/Runtime/Level/MoonlitRuinsEnvironment.cs"):
            gates, why, file_edit = ["Visual", "NetEcsEscape"], "lighting presentation and player/late-join camera setup", True
        elif p in ("Assets/Emberdelve/ECS/Audio/WorldAudio.cs", "Assets/Emberdelve/ECS/Audio/WorldFootsteps.cs",
                   "Assets/Emberdelve/ECS/Audio/DungeonAmbience.cs", "Assets/Emberdelve/Runtime/Feedback/WorldAudio.cs", "Assets/Emberdelve/Runtime/Feedback/WorldFootsteps.cs", "Assets/Emberdelve/Runtime/Feedback/FlameAudio.cs", "Assets/Emberdelve/Runtime/Feedback/DungeonAmbience.cs", "Assets/Emberdelve/Runtime/Feedback/ProceduralAudio.cs", "Assets/Emberdelve/Runtime/Feedback/FeedbackDirector.cs"):
            gates, why, file_edit = ["NetEcsSlice", "NetEcsFloor", "NetEcsEscape", "Visual"], "spatial audio, combat presentation and lit/covered room state; audio fixtures also required", True
        elif p in ("Assets/Emberdelve/Runtime/Feedback/PlayerActionAudio.cs", "Assets/Emberdelve/ECS/Audio/PlayerActionAudio.cs",
                   "Assets/Emberdelve/Runtime/Flow/PreviewAudio.cs", "Assets/Emberdelve/Editor/Inspection/Flow/PreviewAudio.cs", "Assets/Emberdelve/ECS/Audio/PreviewAudioInputs.cs"):
            gates, why, file_edit = ["NetEcsSlice", "NetEcsItems", "NetEcsRaid"], "weapon actions, equipment and floor transitions", True
            fixture = "AudioTests"
        elif p in ("Assets/Emberdelve/Runtime/Feedback/SoundEventWindow.cs", "Assets/Emberdelve/ECS/Audio/SoundEventWindow.cs"):
            gates, why, file_edit = ["NetEcsSlice"], "deduplicating replicated hit sounds", True
            fixture = "AudioTests"
        elif p in ("Assets/Emberdelve/ECS/UI/UiSoundFeedback.cs", "Assets/Emberdelve/ECS/Audio/UiSoundFeedback.cs", "Assets/Emberdelve/ECS/Audio/LocalGameAudio.cs",
                   "Assets/Emberdelve/Runtime/UI/UiSoundFeedback.cs", "Assets/Emberdelve/Runtime/Feedback/LocalGameAudio.cs"):
            gates, why, file_edit = ["Visual", "NetEcsItems"], "local UI and inventory feedback", True
            fixture = "AudioTests"
        elif (p in ("Assets/Emberdelve/Runtime/Feedback/GameSoundBank.cs", "Assets/Emberdelve/ECS/Audio/GameSoundBank.cs")
              or p.startswith("Assets/Emberdelve/Resources/Emberdelve/Audio/Sfx/") and (p.endswith(".wav") or p.endswith("/manifest.json"))
              or p in ("Tools/Audio/SynthesizeGameSfx.cjs", "Tools/Audio/BuildRecordedFoley.py")):
            gates, why, file_edit = ["NetEcsSlice", "NetEcsFloor", "NetEcsItems"], "shared cue bank, audio fixture and affected emitters", True
            fixture = "AudioTests"
        elif p in ("Assets/Emberdelve/ECS/View/ImpactFlash.cs", "Assets/Emberdelve/Resources/Emberdelve/ImpactFlash.shader", "Assets/Emberdelve/Runtime/Feedback/ImpactFlash.cs", "Assets/Emberdelve/Runtime/Feedback/WallStopFeedback.cs"):
            gates, why, file_edit = ["Visual", "NetEcsSlice", "CombatFlow"], "retained impact shader and contact presentation", True
        elif p in ("Assets/Emberdelve/Runtime/Level/DungeonWayfinding.cs",
                   "Assets/Emberdelve/Editor/Inspection/Level/DungeonWayfinding.cs"):
            gates, why, file_edit = ["CombatHud", "NetEcsEscape"], "read-only occupied-room navigation; no geometry or placement mutation", True
        elif p.startswith("Assets/Emberdelve/Editor/Inspection/"):
            # Scene fixtures are also compiled for development players.
            gates, why, file_edit = ["Emberdelve.EditorTools.R8aSavedSerializationGate.Run"], "inspection scenes and serialized components", True
            if "/Combat/" in p or "/Player/" in p or "/Skills/" in p:
                gates += ["CombatFlow", "Hands"]
            elif "/Items/" in p or "/Interaction/" in p:
                gates += ["LootPipeline"]
            elif "/AI/" in p:
                gates += ["EnemySweep"]
        elif p.startswith("Assets/Emberdelve/Editor/"):
            name = Path(p).stem
            match = re.fullmatch(r"Emberdelve(.+)Gate", name)
            if name == "EmberdelveEcsIterationGate":
                gates, why = ["EcsIteration"], "time a combat edit and Play Mode entry in a disposable mirror"
            elif name == "R8aSavedSerializationGate":
                gates, why = ["Emberdelve.EditorTools.R8aSavedSerializationGate.Run"], "saved scripts after assembly changes"
            elif name == "EmberdelveEcsBaselineGate":
                gates, why = ["EcsBaseline", "LootGoldenCapture"], "migration fixtures: replay seeds and verify saved loot"
            elif match and match[1] in sets["all"]:
                gates, why = [match[1]], "only this scenario implementation changed"
            elif name == "EmberdelveRuntimeSmokeTest":
                gates, why = ["RuntimeSmokeTest.RunCombatFlow"], "only combat smoke fixture changed"
            elif name == "EmberdelveWindowsBuild":
                gates, why, file_edit = ["NetEcsPlayer", "NetEcsRaid", "NetEcsEscape"], "both player build profiles changed", True
            else:
                gates, why, file_edit, broad = ["all"], "shared editor/build infrastructure: conservative full coverage", True, True
        elif p.startswith("Assets/Emberdelve/Runtime/Player/") and Path(p).stem in ("FirstPersonArmsDriver", "WeaponVisualRig"):
            gates, why, file_edit = ["Hands", "Visual", "NetEcsSlice", "ProjectileBlock", "SweptMelee"], "hands and gameplay guard geometry", True
        elif p.startswith("Assets/Emberdelve/Runtime/Level/"):
            gates, why, file_edit = ["NetEcsSlice", "NetEcsEscape", "NetEcsFloor", "NetEcsItems", "NetEcsRaid", "RuntimeSmokeTest.RunCombatFlow"], "level geometry, authoritative placement and three-floor handoffs", True
        elif p.startswith("Assets/Emberdelve/Runtime/Items/"):
            gates, why, file_edit = ["combat", "NetEcsItems", "NetEcsEscape", "NetEcsSlice"], "inventory/equipment affects stats, ownership and outcomes", True
        elif p.startswith("Assets/Emberdelve/Runtime/Rules/NetRules/"):
            name = Path(p).stem
            if name == "BloodHitWindow":
                gates, why = ["EcsCues", "NetEcsSlice", "Visual"], "hit presentation"
            elif name in ("CombatNetLimits", "ServerDrawTimer"):
                gates, why = ["NetEcsSlice", "DrawSpeed", "ProjectileBlock"], "bow timing and guard"
            elif name == "SkillNetLimits":
                gates, why = ["NetEcsSlice", "NetEcsRaid", "NetEcsEscape"], "skill choice, spawn and handoff"
            elif name in ("MoveInputFrame", "MoveParamsData"):
                gates, why = ["NetEcsSlice", "MovementLifecycle"], "movement"
            elif name in ("ChestHoldWindow", "ExtractionHoldWindow"):
                gates, why = ["NetEcsItems", "NetEcsEscape"], "interactions and extraction"
            else:
                gates, why = ["net"], "shared connection settings"
            file_edit = True
        elif p.startswith("Assets/Emberdelve/ECS/Net/"):
            gates, why, file_edit = ["net"], "shared NetCode systems", True
        elif p.startswith(("Assets/DakaDakaTestKit/", "Assets/Emberdelve/ECS/App/Review/")):
            gates, why, file_edit = ["NetEcsSlice", "NetEcsItems", "NetEcsEscape"], "review tools and local owner", True
        elif p.startswith("Assets/Emberdelve/Runtime/AI/"):
            gates, why, file_edit = ["EnemySweep", "NetEcsSlice", "NetEcsFloor", "Visual", "RuntimeSmokeTest.RunCombatFlow"], "AI, telegraphs and doors", True
        else:
            gates, why, file_edit, broad = ["all"], "unmapped/shared input: do not silently omit coverage", True, True
        if p in ("Assets/Emberdelve/ECS/Audio/WorldAudio.cs", "Assets/Emberdelve/ECS/Audio/GameSoundBank.cs",
                 "Assets/Emberdelve/ECS/View/ImpactFlash.cs",
                 "Assets/Emberdelve/Runtime/Feedback/FeedbackDirector.cs"):
            gates = [*gates, "EcsCues"]
        if file_edit:
            required_filters.add(fixture)
        add(gates)
        reasons.append({"path": raw, "reason": why, "gates": gates})
    # Stable suite order and no duplicate subsets.
    ordered = [x for x in sets["all"] if x in selected]
    ordered += sorted(selected - set(ordered))
    edit_filter = "Emberdelve" if required_filters else None
    if required_filters == {"AudioTests"}:
        edit_filter = "AudioTests"
    elif required_filters and required_filters.isdisjoint({"Emberdelve", "AudioTests"}):
        edit_filter = ";".join(sorted(required_filters))
    if len(player_checks) > 1:
        player_checks.discard(CHANGED_SAMPLE)
    return {"schema": 1, "files": sorted(set(paths)), "gates": ordered, "editMode": bool(required_filters),
            "editModeFilter": edit_filter, "playerBuild": player_build, "playerChecks": sorted(player_checks),
            "harnessTests": harness_tests, "requiresFullApproval": broad or len(ordered) == len(sets["all"]),
            "reasons": reasons, "note": "Heuristic routing, not a coverage proof. No passing test result is reused."}


def runner_command(plan, evidence, no_build_cache):
    command = ["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "Tools/Run-All.ps1"]
    command += ["-Set", ",".join(plan["gates"])] if plan["gates"] else ["-SkipGates"]
    if plan["editMode"]:
        command += ["-EditMode", "-EditModeFilter", plan["editModeFilter"]]
    if plan["playerBuild"]:
        command.append("-Build")
    if no_build_cache:
        command.append("-NoBuildCache")
    return command + ["-SelectionPlan", str(evidence)]


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)
    check = sub.add_parser("checkpoint")
    check.add_argument("output", type=Path)
    for command in ("plan", "run"):
        p = sub.add_parser(command)
        p.add_argument("--since", default="HEAD", help="Git commit or content checkpoint JSON")
        p.add_argument("--files", nargs="+", help="Explicit slice (does NOT claim all worktree changes are covered)")
        p.add_argument("--json", action="store_true")
        p.add_argument("--allow-full", action="store_true", help="Explicitly permit conservative all-suite selection")
        p.add_argument("--no-build-cache", action="store_true")
        p.add_argument("--parallel", action="store_true", help="Separate network, EditMode and local gates on registered test mirrors")
    args = parser.parse_args(argv)
    if args.command == "checkpoint":
        if args.output.exists():
            raise ValueError("Checkpoint exists; choose a new path")
        data = snapshot(ROOT)  # capture before creating output
        args.output.parent.mkdir(parents=True, exist_ok=True)
        args.output.write_text(json.dumps(data, indent=2), encoding="utf-8")
        print("Comparison checkpoint written (not acceptance):", args.output)
        return 0
    sets = json.loads((ROOT / "Tools/gate-sets.json").read_text(encoding="utf-8-sig"))["sets"]
    plan = select(args.files if args.files is not None else changed(ROOT, args.since), sets)
    plan["scope"] = "explicit-files" if args.files is not None else args.since
    if args.parallel:
        if __name__ == "__main__":
            import parallel_checks
        else:
            from Tools import parallel_checks
        plan["parallelJobs"] = parallel_checks.partition(
            plan, ROOT.parent / "DakaDaka_ci", parallel_checks.ready_tests(ROOT), sets)
        if not args.json:
            for job in plan["parallelJobs"]:
                target = job.get("mirror") or "first free: " + " | ".join(job["eligibleMirrors"])
                print(target, "EditMode" if job["editMode"] else "", ",".join(job["gates"]),
                      "Build" if job["playerBuild"] else "", flush=True)
    if not args.json and plan["playerChecks"]:
        print("Development player:", "build once" if plan["playerBuild"] else "use a compatible build")
        print("Separate proof required via Tools/Run-RaidComparison.ps1 -BuildRun <stamp>:",
              " / ".join(plan["playerChecks"]), flush=True)
    if not args.json and plan["editMode"]:
        print("EditMode filter:", plan["editModeFilter"])
    print(json.dumps(plan, indent=2) if args.json else
          f"Files={len(plan['files'])}; EditMode={plan['editMode']}; gates={len(plan['gates'])}; harnessTests={plan['harnessTests']}\n" +
          ", ".join(plan["gates"][:12]) + (" ... (use --json for all)" if len(plan["gates"]) > 12 else "") + ("\nFull selection: run requires --allow-full." if plan["requiresFullApproval"] else ""), flush=True)
    if args.command == "plan":
        return 0
    if plan["requiresFullApproval"] and not args.allow_full:
        print("No tests launched. Inspect plan --json; use --allow-full only when intended.", file=sys.stderr)
        return 2
    evidence = ROOT / "Logs/harness" / (dt.datetime.now().strftime("%Y%m%d-%H%M%S-%f") + "-plan.json")
    evidence.parent.mkdir(parents=True, exist_ok=True)
    evidence.write_text(json.dumps(plan, indent=2), encoding="utf-8")
    if plan["harnessTests"]:
        subprocess.run([sys.executable, "-m", "unittest", "discover", "-s", "Tools/tests", "-v"], cwd=ROOT, check=True)
    if not plan["editMode"] and not plan["gates"] and not plan["playerBuild"]:
        if plan["harnessTests"]:
            subprocess.run([sys.executable, "-B", "Tools/Architecture/check_layers.py"], cwd=ROOT, check=True)
        print("No Editor run required. Plan:", evidence)
        return 0
    if args.parallel:
        return parallel_checks.execute(ROOT, plan, evidence, args.no_build_cache, runner_command)
    result = subprocess.run(runner_command(plan, evidence, args.no_build_cache), cwd=ROOT)
    if result.returncode == 0 and plan["playerChecks"]:
        print("Player measurements are still pending:", " / ".join(plan["playerChecks"]))
    return result.returncode


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (ValueError, OSError, subprocess.CalledProcessError) as exc:
        print(str(exc), file=sys.stderr)
        sys.exit(2)
