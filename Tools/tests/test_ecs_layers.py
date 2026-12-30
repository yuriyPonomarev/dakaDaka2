from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Architecture"))
try:
    import check_layers as layers
finally:
    sys.path.pop(0)


class LayerTests(unittest.TestCase):
    def setUp(self):
        self.data = {"pending": [], "names": ["Emberdelve.Runtime"] * 3,
                     "sources": ["player.cs", "combat.cs", "ui.cs"],
                     "links": [{"1": 8}, {}, {}]}
        self.baseline = {"legacy": {"player.cs": "Simulation.Player", "combat.cs": "Simulation.Combat",
                                    "ui.cs": "UI"}, "existing": {"player.cs": ["combat.cs"]}}

    def test_old_exception_list_cannot_allow_a_cross_layer_edge(self):
        self.assertEqual(["player.cs:8 -> combat.cs (Simulation.Player -> Simulation.Combat)"],
                         layers.check(self.data, self.baseline, {}))
        self.data["links"][0] = {}
        self.assertEqual([], layers.check(self.data, self.baseline, {}))
        self.data["links"][0] = {"2": 14}
        self.assertEqual(["player.cs:14 -> ui.cs (Simulation.Player -> UI)"],
                         layers.check(self.data, self.baseline, {}))

    def test_rules_and_inspection_do_not_need_a_runtime_allowlist(self):
        self.data["names"][0] = "Emberdelve.Rules"
        self.baseline["legacy"]["combat.cs"] = "Editor"
        self.assertEqual(["player.cs:8 -> combat.cs (Rules -> Editor)"],
                         layers.check(self.data, self.baseline, {}))
        self.baseline["legacy"]["combat.cs"] = "Retire"
        with self.assertRaises(ValueError):
            layers.check(self.data, self.baseline, {})

    def test_baked_layout_mismatch_is_fatal_even_with_an_accepted_graph(self):
        message = "SliceComponents.cs: ECS field layout differs between baking Editor and Release: FootstepPhase.Requests"
        self.data["links"][0] = {}
        self.data["layoutErrors"] = [message]
        self.assertEqual([message], layers.check(self.data, self.baseline, {}))

    def test_missing_compiler_inputs_or_new_unclassified_file_cannot_pass(self):
        self.data["pending"] = ["Emberdelve.Runtime"]
        with self.assertRaisesRegex(ValueError, "Missing Unity"):
            layers.check(self.data, self.baseline, {})
        self.data["pending"] = []
        self.data["sources"][0] = "unknown.cs"
        with self.assertRaisesRegex(ValueError, "unknown.cs"):
            layers.check(self.data, self.baseline, {})

    def test_assembly_reference_fails_even_without_a_source_file(self):
        assemblies = {"Emberdelve.Simulation.Combat": [layers.ECS + "Combat/Combat.asmdef",
                                                       ["Emberdelve.Rules", "Emberdelve.Simulation.World"]],
                      "Emberdelve.Rules": ["Assets/Emberdelve/Runtime/Rules/Rules.asmdef", []],
                      "Emberdelve.Simulation.World": [layers.ECS + "World/World.asmdef", []]}
        errors = list(layers.assembly_errors(assemblies))
        self.assertEqual(1, len(errors))
        self.assertIn("Emberdelve.Simulation.Combat -> Emberdelve.Simulation.World", errors[0])

    def test_reserved_names_must_belong_to_new_layers_even_before_compilation(self):
        names = {f"Emberdelve.{layer}": [layers.ECS + layer + ".asmdef", []]
                 for layer in layers.LAYERS - {"Editor", "Rules"}}
        self.assertEqual([], list(layers.layout_errors(names)))
        names["Emberdelve.Net"][0] = "Assets/Emberdelve/Net/Emberdelve.Net.asmdef"
        del names["Emberdelve.UI"]
        failures = list(layers.layout_errors(names))
        self.assertEqual(2, len(failures))
        self.assertIn("Emberdelve.Net", failures[0])
        self.assertIn("Emberdelve.UI", failures[1])

    def test_rules_are_a_leaf_and_components_only_depend_on_rules(self):
        self.assertTrue(layers.allowed("Components", "Rules"))
        self.assertFalse(layers.allowed("Rules", "Components"))
        self.assertFalse(layers.allowed("Components", "Simulation.Player"))
        self.assertTrue(layers.allowed("Simulation.Combat", "Components"))
        self.assertFalse(layers.allowed("App", "Tests"))

    def test_dependency_radius_excludes_self_and_counts_transitive_users_once(self):
        self.assertEqual((2, 1), layers.metrics("abc", [("a", "b"), ("b", "a"), ("a", "c")]))
