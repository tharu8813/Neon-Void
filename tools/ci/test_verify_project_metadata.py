import json
from pathlib import Path
import tempfile
import unittest

from verify_project_metadata import inspect, REQUIRED_ASSEMBLIES


class ProjectMetadataTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.project = Path(tmp.name)
        self.assets = self.project / "Assets"
        self.assets.mkdir()
        packages = self.project / "Packages"
        packages.mkdir()
        (packages / "manifest.json").write_text(json.dumps({"dependencies": {"x": "1.0.0"}}))
        (packages / "packages-lock.json").write_text(json.dumps(
            {"dependencies": {"x": {"version": "1.0.0", "depth": 0}}}))
        for i, name in enumerate(sorted(REQUIRED_ASSEMBLIES), 1):
            self.asset(name + ".asmdef", i, json.dumps({"name": name}))

    def asset(self, name, number, content=""):
        path = self.assets / name
        path.write_text(content)
        path.with_name(name + ".meta").write_text(f"fileFormatVersion: 2\nguid: {number:032x}\n")
        return path

    def test_valid(self):
        self.assertEqual(inspect(self.project), [])

    def test_missing_meta(self):
        (self.assets / "new.cs").write_text("")
        self.assertTrue(any("Missing meta" in x for x in inspect(self.project)))

    def test_duplicate_guid_and_orphan(self):
        self.asset("new.cs", 1)
        path = self.asset("gone.cs", 100)
        path.unlink()
        errors = inspect(self.project)
        self.assertTrue(any("Duplicate GUID" in x for x in errors))
        self.assertTrue(any("Orphan meta" in x for x in errors))

    def test_unresolved_assembly(self):
        self.asset("new.asmdef", 100, json.dumps(
            {"name": "Extra", "references": ["NeonVoid.Missing"]}))
        self.assertTrue(any("Unresolved internal assembly" in x for x in inspect(self.project)))

    def test_package_mismatch(self):
        (self.project / "Packages/packages-lock.json").write_text(json.dumps(
            {"dependencies": {"x": {"version": "2.0.0", "depth": 0}}}))
        self.assertTrue(any("Package version mismatch" in x for x in inspect(self.project)))
