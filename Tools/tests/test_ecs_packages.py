"""Coexistence checks for the temporary NGO package used during migration."""
import json
from pathlib import Path
import tarfile
import unittest

PACKAGES = Path(__file__).resolve().parents[2] / "Packages"


class NgoCompatibilityTests(unittest.TestCase):
    def test_local_ngo_keeps_runtime_identity_and_frees_editor_names(self):
        manifest = json.loads((PACKAGES / "manifest.json").read_bytes())["dependencies"]
        lock = json.loads((PACKAGES / "packages-lock.json").read_bytes())["dependencies"]
        key = "com.unity.netcode.gameobjects"
        self.assertEqual(manifest[key], lock[key]["version"])
        self.assertTrue(manifest[key].startswith("file:"))
        with tarfile.open(PACKAGES / manifest[key][5:]) as archive:
            def data(name):
                return archive.extractfile("package/" + name).read()

            package = json.loads(data("package.json"))
            self.assertEqual((package["name"], package["version"]), (key, "2.7.0"))
            self.assertTrue(data("LICENSE.md"))
            definitions = [json.loads(archive.extractfile(f).read()) for f in archive.getnames()
                           if f.endswith(".asmdef")]
            names = [d["name"].casefold() for d in definitions]
            self.assertEqual(len(names), len(set(names)))
            self.assertFalse({"unity.netcode.editor", "unity.netcode.editor.tests"} & set(names))
            runtime = json.loads(data("Runtime/Unity.Netcode.Runtime.asmdef"))
            self.assertEqual(runtime["name"], "Unity.Netcode.Runtime")
            editor = json.loads(data("Editor/Unity.Netcode.Editor.asmdef"))
            tests = json.loads(data("Tests/Editor/Unity.Netcode.Editor.Tests.asmdef"))
            self.assertIn(editor["name"], tests["references"])
            for name in (editor["name"], tests["name"]):
                self.assertIn(f'"{name}"'.encode(), data("Runtime/AssemblyInfo.cs"))
            self.assertIn(f'"{tests["name"]}"'.encode(), data("Editor/AssemblyInfo.cs"))
