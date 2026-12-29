"""Check the migration boundary without importing a Unity project."""
import json
import re
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]


class EcsPackageTests(unittest.TestCase):
    def test_only_the_entities_network_stack_is_resolved(self):
        packages = ROOT / "Packages"
        manifest = json.loads((packages / "manifest.json").read_bytes())["dependencies"]
        lock = json.loads((packages / "packages-lock.json").read_bytes())["dependencies"]
        for key in ("com.unity.netcode.gameobjects", "com.nickmaltbie.openkcc",
                    "com.hairibar.ragdoll", "com.unityessentials.humanoid.ragdollbuilder"):
            self.assertNotIn(key, manifest)
            self.assertNotIn(key, lock)
            self.assertFalse(list(packages.glob(key + "-*.tgz")))
        for key in ("com.unity.netcode", "com.unity.entities", "com.unity.physics"):
            self.assertEqual(manifest[key], lock[key]["version"])
        self.assertIn("com.unity.transport", lock)

    def test_game_assemblies_cannot_depend_on_retired_runtime(self):
        definitions = list((ROOT / "Assets").rglob("*.asmdef"))
        self.assertTrue(definitions)
        for path in definitions:
            definition = json.loads(path.read_bytes())
            with self.subTest(path=path):
                retired = {"Unity.Netcode.Runtime", "Emberdelve.Net.Legacy", "Emberdelve.Net.Managed"}
                self.assertFalse(retired.intersection(definition.get("references", ())))
                self.assertNotIn(definition["name"], retired)

    def test_player_boots_into_lobby_and_entities_floor(self):
        settings = (ROOT / "ProjectSettings/EditorBuildSettings.asset").read_text(encoding="utf-8-sig")
        enabled = re.findall(r"- enabled: 1\s+path: (.+)", settings)
        self.assertEqual(enabled, ["Assets/Emberdelve/Scenes/Lobby.unity",
                                   "Assets/Emberdelve/ECS/Scenes/NetworkFloor.unity"])
        for scene in enabled:
            self.assertTrue((ROOT / scene).is_file())

    def test_no_retired_components_in_serialized_content(self):
        # Script names are absent from most Unity YAML, so check the former identities.
        retired = {
            b"bdcf6a37fa8a4997b599651e594e7b2f": "NetPlayerRig",
            b"431ee2a730e64eeba28a1832c252f09d": "NetPrefabCatalog",
            b"1188f4fd1b76401ab8a41f02d8429428": "NetSceneRoles",
            b"3768a57d497248b8a8ceca2d4e38597f": "NetBootstrap",
            b"7b2a3d48b8248c349a0aea36e12358cf": "network boot scene",
            b"4a9a289e94f43584dab57ba4281443e7": "network catalogue",
            b"97fd2ee80a8fafe41b7afde9f62c83ba": "default network prefabs",
        }
        references = re.compile(rb"guid:\s*(" + b"|".join(retired) + rb")\b")
        for path in (ROOT / "Assets").rglob("*"):
            if path.suffix not in {".unity", ".prefab", ".asset"} or not path.is_file():
                continue
            for match in references.finditer(path.read_bytes()):
                self.fail(f"{path} still references {retired[match[1]]}")

    def test_lobby_review_tools_follow_the_entities_session(self):
        tools = [p for p in (ROOT / "Tools").rglob("*.cs")
                 if b"Lobby.unity" in p.read_bytes()]
        self.assertTrue(tools)
        for path in tools:
            with self.subTest(path=path):
                source = path.read_bytes()
                self.assertNotRegex(source, rb"\b(?:RunDirector|PlayerRig)\b")
                self.assertRegex(source, rb"\b(?:SliceLauncher|EcsReviewPlayer)\b")

    def test_retired_network_api_and_scene_cannot_return(self):
        forbidden = re.compile(rb"\b(?:Unity\.Netcode|GameServices|NetRole|Emberdelve_NetBoot)\b")
        for root in ("Assets", "Tools"):
            for path in (ROOT / root).rglob("*.cs"):
                source = path.read_bytes()
                if forbidden.search(source):
                    self.fail(f"{path} uses a retired network dependency")
