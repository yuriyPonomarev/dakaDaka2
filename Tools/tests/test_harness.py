import importlib.util
import json
from pathlib import Path
import subprocess
import tempfile
import unittest

SPEC = importlib.util.spec_from_file_location("harness", Path(__file__).resolve().parents[1] / "harness.py")
h = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(h)
SETS = json.loads((h.ROOT / "Tools/gate-sets.json").read_text())["sets"]


class SelectionTests(unittest.TestCase):
    def plan(self, *paths):
        return h.select(paths, SETS)

    def test_moved_entry_points_keep_their_coverage(self):
        for old, new in (("Runtime/Flow/EcsRaidProfile", "ECS/App/EcsRaidProfile"),
                         ("Runtime/Flow/EcsLoadoutSnapshot", "ECS/App/EcsLoadoutSnapshot"),
                         ("Runtime/Core/SceneAudio", "ECS/View/SceneAudio"),
                         ("Runtime/Flow/PreviewAudio", "Editor/Inspection/Flow/PreviewAudio"),
                         ("Runtime/Level/DungeonWayfinding", "Editor/Inspection/Level/DungeonWayfinding"),
                         ("Runtime/Interaction/WorldLightInteractable", "ECS/View/WorldLightInteractable")):
            before, after = [self.plan("Assets/Emberdelve/" + path + ".cs") for path in (old, new)]
            self.assertEqual(before["gates"], after["gates"], new)
            self.assertEqual(before["editMode"], after["editMode"], new)
        training = self.plan("Assets/Emberdelve/Editor/Inspection/Combat/MeleeCombat.cs")
        self.assertIn("CombatFlow", training["gates"])
        self.assertIn("Emberdelve.EditorTools.R8aSavedSerializationGate.Run", training["gates"])
        self.assertTrue(training["editMode"])

    def test_docs_and_empty_do_not_launch_unity(self):
        for paths in [[], ["Docs/CURRENT_WORK.md", "AGENTS.md"]]:
            p = self.plan(*paths)
            self.assertEqual(p["gates"], [])
            self.assertFalse(p["editMode"])

    def test_written_instructions_and_task_reports_do_not_schedule_unity(self):
        docs = ["Tasks/GAME_AUDIO_20261122.md", ".agents/skills/unity-3d-prompts/SKILL.md",
                ".cursor/rules/unity-visual-verification.mdc", "Tools/LocalTesting/unity-tester/references/graphical-review.md"]
        self.assertFalse(self.plan(*docs)["editMode"])
        self.assertEqual(self.plan(*docs)["gates"], [])
        for path in ["Tasks/example.cs", ".agents/skills/tool.py"]:
            self.assertTrue(self.plan(*docs, path)["requiresFullApproval"])

    def test_ecs_baseline_runs_seed_capture_and_existing_literal_check(self):
        p = self.plan("Assets/Emberdelve/Editor/EmberdelveEcsBaselineGate.cs")
        self.assertEqual(set(p["gates"]), {"EcsBaseline", "LootGoldenCapture"})
        self.assertFalse(p["requiresFullApproval"])
        self.assertTrue(self.plan("Tools/Architecture/layers.json")["harnessTests"])
        for golden in ("loot.tsv.gz", "floors.tsv.gz"):
            self.assertEqual(self.plan("Docs/ecs-migration/" + golden)["gates"], ["EcsBaseline"])

    def test_ecs_probes_are_isolated_but_default_bootstrap_affects_all_modes(self):
        for path in ("ECS/Scenes/WorldProbe.unity.meta", "ECS/Net/ProbeJoinSystem.cs",
                     "Editor/EmberdelveEcsWorldGates.cs"):
            p = self.plan("Assets/Emberdelve/" + path)
            self.assertEqual(p["gates"], ["EcsLocalWorld", "NetEcsWorld", "NetEcsPlayer"])
            self.assertFalse(p["requiresFullApproval"])
        self.assertTrue(set(SETS["ecs"]) <= set(SETS["all"]))
        self.assertTrue(self.plan("Assets/Emberdelve/ECS/App/GameBootstrap.cs")["requiresFullApproval"])
        self.assertTrue(self.plan("Assets/Emberdelve/ECS/Tests/LaunchTests.cs")["editMode"])

    def test_tables_collision_and_relocated_network_rules(self):
        root = "Assets/Emberdelve/"
        self.assertEqual(self.plan(root + "ECS/Components/CollisionLayers.cs")["gates"], ["EcsCollision"])
        self.assertEqual(self.plan(root + "Editor/LegacyTableFields.cs")["gates"], ["EcsTables"])
        tables = self.plan(root + "ECS/Scenes/GameTables.unity.meta")
        self.assertEqual(tables["gates"], ["EcsCollision", "EcsTables"])
        self.assertTrue(set(tables["gates"]) <= set(SETS["all"]))
        self.assertFalse(tables["requiresFullApproval"])
        for name, expected in (("MoveInputFrame.cs", "MovementLifecycle"), ("ServerDrawTimer.cs", "DrawSpeed"), ("SkillNetLimits.cs", "NetEcsRaid")):
            moved = self.plan(root + "Runtime/Rules/NetRules/" + name)
            self.assertIn(expected, moved["gates"])
            self.assertTrue(moved["editMode"])

    def test_ecs_cue_replay_is_selected_for_the_buffer_and_its_consumers(self):
        for file in ("Net/CueSystems", "Components/CueEvent", "Audio/CueAudioSystems", "View/CombatFxSystem"):
            plan = self.plan("Assets/Emberdelve/ECS/" + file + ".cs")
            self.assertEqual(plan["gates"], ["EcsCues"])
            self.assertEqual(plan["editModeFilter"], "AudioTests")
        self.assertIn("EcsCues", SETS["all"])
        self.assertEqual(self.plan("Assets/Emberdelve/Editor/EcsCueFight.csv")["gates"], ["EcsCues"])
        self.assertEqual(set(self.plan("Assets/Emberdelve/ECS/Audio/WorldAudio.cs")["gates"]),
                         {"EcsCues", "NetEcsSlice", "NetEcsFloor", "NetEcsEscape", "Visual"})

    def test_network_inventory_has_a_focused_gate(self):
        for path in ("ECS/Components/InventoryComponents.cs", "ECS/Simulation/Items/InventorySystems.cs",
                     "ECS/Simulation/Player/InteractionSystems.cs", "Runtime/Rules/InventoryGridRules.cs",
                     "Editor/StartingInventoryImporter.cs", "Editor/EmberdelveNetEcsItemsGate.cs",
                     "Editor/EcsLootParity.cs", "ECS/UI/InventoryWindow.cs", "Runtime/Flow/EcsLoadoutSnapshot.cs"):
            self.assertEqual(self.plan("Assets/Emberdelve/" + path)["gates"], ["NetEcsItems"])
        self.assertIn("NetEcsItems", SETS["all"])

    def test_network_slice_uses_the_two_client_gate(self):
        for path in ("ECS/Scenes/NetworkSlice.unity", "ECS/Simulation/Player/CharacterMoveSystem.cs",
                     "ECS/Scenes/SliceAxeman.prefab.meta", "Editor/SliceRoute.cs", "Editor/EcsCombatReplay.cs",
                     "ECS/Simulation/Combat/RangedSystems.cs", "Runtime/Rules/CombatMath.cs"):
            self.assertEqual(self.plan("Assets/Emberdelve/" + path)["gates"], ["NetEcsSlice"])
        self.assertIn("NetEcsSlice", SETS["all"])

    def test_network_floor_plan_has_a_focused_gate(self):
        for path in ("ECS/Components/FloorPlanCodec.cs", "ECS/Net/FloorPlanSystems.cs",
                     "Runtime/Rules/FloorLayoutRules.cs", "ECS/Simulation/World/FloorSystems.cs",
                     "ECS/Scenes/NetworkFloor.unity", "ECS/Simulation/World/FloorNavigation.cs",
                     "ECS/Net/FloorRelevancySystem.cs", "ECS/View/RoomViewSystem.cs",
                     "Editor/EmberdelveNetEcsFloorGate.cs"):
            self.assertEqual(self.plan("Assets/Emberdelve/" + path)["gates"], ["NetEcsFloor"])
        self.assertIn("NetEcsFloor", SETS["all"])

    def test_ecs_extraction(self):
        for path in ("ECS/Simulation/Raid/RaidProgressSystems.cs", "ECS/App/RaidSession.cs",
                     "Runtime/Flow/EcsRaidProfile.cs", "Editor/EmberdelveNetEcsEscapeGate.cs"):
            self.assertEqual(self.plan("Assets/Emberdelve/" + path)["gates"], ["NetEcsEscape"])
        self.assertIn("NetEcsEscape", SETS["all"])

    def test_ecs_raid(self):
        for path in ("ECS/Components/RaidComponents.cs", "ECS/Simulation/Raid/RaidSystems.cs",
                     "Editor/EmberdelveNetEcsRaidGate.cs"):
            self.assertEqual(self.plan("Assets/Emberdelve/" + path)["gates"], ["NetEcsRaid"])
        self.assertIn("NetEcsRaid", SETS["all"])

    def test_ecs_measurements_use_explicit_mirror_checks(self):
        plan = self.plan("Assets/Emberdelve/Editor/EmberdelveEcsIterationGate.cs",
                         "Assets/Emberdelve/Editor/R8aSavedSerializationGate.cs",
                         "Tools/Run-EcsBaseline.ps1", "Tools/Architecture/measure_legacy.py")
        self.assertEqual(set(plan["gates"]), {"EcsIteration", "Emberdelve.EditorTools.R8aSavedSerializationGate.Run"})
        self.assertTrue(plan["harnessTests"])
        self.assertFalse(plan["editMode"])

    def test_audio_routes_combine_with_other_changes(self):
        base = "Assets/Emberdelve/"
        player = base + "Runtime/Feedback/PlayerActionAudio.cs"
        expected = {"NetEcsSlice", "NetEcsItems", "NetEcsRaid"}
        self.assertEqual(set(self.plan(player)["gates"]), expected)
        self.assertEqual(self.plan(player)["editModeFilter"], "AudioTests")
        for path in ("ECS/Audio/PlayerActionAudio", "Runtime/Flow/PreviewAudio", "ECS/Audio/PreviewAudioInputs"):
            self.assertEqual(set(self.plan(base + path + ".cs")["gates"]), expected)
        self.assertEqual(set(self.plan(base + "ECS/UI/UiSoundFeedback.cs")["gates"]), {"Visual", "NetEcsItems"})
        self.assertEqual(self.plan(base + "Runtime/Core/SceneAudio.cs")["gates"], ["EcsCues"])
        self.assertEqual(self.plan(player, "Assets/Other/new.cs")["editModeFilter"], "Emberdelve")
        for asset in ["ArrowImpact_01.wav.meta", "manifest.json"]:
            bank = base + "Resources/Emberdelve/Audio/Sfx/" + asset
            plan = self.plan(player, bank, "Tasks/GAME_AUDIO_20261122.md")
            self.assertEqual(set(plan["gates"]), expected | {"NetEcsFloor"})
            self.assertTrue(plan["editMode"])
            self.assertFalse(plan["requiresFullApproval"])
        self.assertTrue(self.plan(player, "Packages/manifest.json")["requiresFullApproval"])

    def test_unknown_or_shared_change_fails_broad(self):
        for path in ["Packages/manifest.json", "Assets/Other/new.cs", "Assets/Emberdelve/Runtime/Player/PlayerRig.cs"]:
            p = self.plan(path)
            self.assertTrue(p["requiresFullApproval"])
            self.assertEqual(p["gates"], SETS["all"])

    def test_gate_fix_only_selects_its_gate(self):
        self.assertEqual(self.plan("Assets/Emberdelve/Editor/EmberdelveNetEcsSliceGate.cs")["gates"], ["NetEcsSlice"])

    def test_royale_is_in_network_and_full_sets_and_owns_its_gate(self):
        self.assertIn("NetEcsRaid", SETS["net"])
        self.assertIn("NetEcsRaid", SETS["all"])
        p = self.plan("Assets/Emberdelve/Editor/EmberdelveNetEcsRaidGate.cs")
        self.assertEqual(p["gates"], ["NetEcsRaid"])
        self.assertFalse(p["requiresFullApproval"])

    def test_map_change_includes_three_floor_handoff(self):
        p = self.plan("Assets/Emberdelve/Runtime/Level/RoyaleFloorCatalogs.cs")
        self.assertIn("NetEcsRaid", p["gates"])
        self.assertTrue(p["editMode"])

    def test_cache_selection_uses_existing_short_process_gates(self):
        p = self.plan("Assets/Emberdelve/Editor/EmberdelvePlayerBuildCache.cs")
        self.assertEqual(set(p["gates"]), {"NetEcsPlayer", "NetEcsRaid"})
        self.assertTrue(p["editMode"] and p["harnessTests"])

    def test_metadata_routes_like_asset_and_duplicates_removed(self):
        p = self.plan("Assets/Emberdelve/ECS/Net/Emberdelve.Net.asmdef", "Assets/Emberdelve/ECS/Net/Emberdelve.Net.asmdef.meta")
        self.assertEqual(set(p["gates"]), set(SETS["net"]))
        self.assertEqual(len(p["gates"]), len(set(p["gates"])))

    def test_test_only_uses_editmode_without_gates(self):
        p = self.plan("Assets/Emberdelve/Tests/EditMode/NetInventory/EcsRequestTests.cs")
        self.assertTrue(p["editMode"])
        self.assertEqual(p["gates"], [])

    def test_weapon_visual_change_keeps_gameplay_guard_checks(self):
        p = self.plan("Assets/Emberdelve/Runtime/Player/WeaponVisualRig.cs")
        self.assertTrue({"NetEcsSlice", "ProjectileBlock", "SweptMelee", "Visual"}.issubset(p["gates"]))

    def test_enemy_presentation_does_not_replay_inventory_and_skills(self):
        p = self.plan("Assets/Emberdelve/ECS/View/SliceViewSystems.cs")
        self.assertEqual(p["gates"], ["NetEcsSlice"])

    def test_inventory_selection_keeps_drop_and_outcome_coverage(self):
        p = self.plan("Assets/Emberdelve/Runtime/Items/Inventory.cs")
        self.assertTrue({"NetEcsItems", "NetEcsEscape", "Hands", "NetEcsSlice"}.issubset(p["gates"]))

    def test_world_lights_select_interaction_join_and_visual_checks(self):
        for path in ["Assets/Emberdelve/Runtime/Interaction/WorldLightInteractable.cs", "Assets/Emberdelve/Runtime/Interaction/WorldLightInteractable.cs.meta"]:
            p = self.plan(path)
            self.assertEqual(set(p["gates"]), {"NetEcsFloor", "NetEcsEscape", "Visual"})
            self.assertTrue(p["editMode"])
            self.assertFalse(p["requiresFullApproval"])

    def test_lighting_routes_rendering_and_player_setup(self):
        for path in ["Assets/Emberdelve/Runtime/Feedback/WorldLightAppearance.cs", "Assets/Emberdelve/Resources/Emberdelve/LocalLightHaze.shader.meta", "Assets/Emberdelve/Runtime/Level/MoonlitRuinsEnvironment.cs"]:
            self.assertEqual(set(self.plan(path)["gates"]), {"Visual", "NetEcsEscape"})

    def test_spatial_audio_keeps_combat_and_lighting_checks(self):
        for name in ["WorldAudio", "WorldFootsteps", "FlameAudio", "DungeonAmbience", "ProceduralAudio", "FeedbackDirector"]:
            p = self.plan("Assets/Emberdelve/Runtime/Feedback/" + name + ".cs")
            expected = {"NetEcsSlice", "NetEcsFloor", "NetEcsEscape", "Visual"}
            if name in ("WorldFootsteps", "DungeonAmbience"):
                self.assertEqual(set(self.plan("Assets/Emberdelve/ECS/Audio/" + name + ".cs")["gates"]), expected)
            if name == "FeedbackDirector":
                expected.add("EcsCues")
            self.assertEqual(set(p["gates"]), expected)
            self.assertTrue(p["editMode"])

    def test_impact_shader_keeps_contact_and_player_render_checks(self):
        for path in ["Resources/Emberdelve/ImpactFlash.shader", "Runtime/Feedback/ImpactFlash.cs", "Runtime/Feedback/WallStopFeedback.cs"]:
            self.assertEqual(set(self.plan("Assets/Emberdelve/" + path)["gates"]), {"Visual", "NetEcsSlice", "CombatFlow"})

    def test_wayfinding_has_no_map_mutations_but_checks_hud_and_join(self):
        p = self.plan("Assets/Emberdelve/Runtime/Level/DungeonWayfinding.cs")
        self.assertEqual(set(p["gates"]), {"CombatHud", "NetEcsEscape"})
        self.assertTrue(p["editMode"])

    def test_traversal_rejected(self):
        for path in ["../secret.cs", "/tmp/x", "C:/outside.cs"]:
            with self.assertRaises(ValueError):
                self.plan(path)


class CheckpointTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.git("init", "-q")
        self.git("config", "user.email", "harness@example.invalid")
        self.git("config", "user.name", "Harness Test")
        (self.root / "a.cs").write_text("initial")
        (self.root / "gone.cs").write_text("initial")
        self.git("add", ".")
        self.git("commit", "-qm", "fixture")

    def tearDown(self):
        self.temp.cleanup()

    def git(self, *args):
        subprocess.run(["git", "-C", str(self.root), *args], check=True, capture_output=True)

    def test_git_includes_index_worktree_untracked_delete_rename(self):
        (self.root / "a.cs").write_text("staged")
        self.git("add", "a.cs")
        (self.root / "a.cs").write_text("initial")  # staged change must still be included
        self.git("mv", "gone.cs", "renamed.cs")
        (self.root / "new space.cs").write_text("new")
        self.assertEqual(set(h.changed(self.root, "HEAD")), {"a.cs", "gone.cs", "renamed.cs", "new space.cs"})

    def test_checkpoint_detects_bytes_not_mtime_and_deletions(self):
        import os
        before = h.snapshot(self.root)
        checkpoint = Path(self.temp.name).parent / (self.root.name + "-checkpoint.json")
        try:
            checkpoint.write_text(json.dumps(before))
            stat = (self.root / "a.cs").stat()
            (self.root / "a.cs").write_text("changed")
            os.utime(self.root / "a.cs", ns=(stat.st_atime_ns, stat.st_mtime_ns))
            (self.root / "gone.cs").unlink()
            self.assertEqual(set(h.changed(self.root, str(checkpoint))), {"a.cs", "gone.cs"})
        finally:
            checkpoint.unlink(missing_ok=True)

    def test_invalid_ref_fails_instead_of_empty_plan(self):
        with self.assertRaises(subprocess.CalledProcessError):
            h.changed(self.root, "missing-reference")


if __name__ == "__main__":
    unittest.main()
