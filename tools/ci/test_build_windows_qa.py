"""Synthetic PE/report fixtures; no Unity build or Windows execution takes place."""
import hashlib
import json
from pathlib import Path
import struct
import tempfile
import unittest
import zipfile

from build_windows_qa import DATA, EXE, SCENE, package, validate_player


class WindowsQaTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.player = self.root / "player"
        self.player.mkdir()
        (self.player / DATA).mkdir()
        self.head = "a" * 40
        self.version = "0.0.0-qa"
        self.editor = "6000.3.24f1"
        self.report = dict(result="Succeeded", head=self.head, version=self.version,
                           unityVersion=self.editor, scene=SCENE, target="StandaloneWindows64",
                           company="NeonVoidQA", product="NeonVoid-QA",
                           sandboxOnly=True, errors=0, warnings=0)
        pe = bytearray(70)
        pe[:2] = b"MZ"
        struct.pack_into("<I", pe, 60, 64)
        pe[64:70] = b"PE\0\0\x64\x86"
        for name in (EXE, "UnityPlayer.dll"):
            (self.player / name).write_bytes(pe)
        for name in ("globalgamemanagers", "boot.config", "level0"):
            (self.player / DATA / name).write_bytes(b"synthetic")

    def validate(self):
        validate_player(self.player, self.report, self.head, self.version, self.editor)

    def test_valid_structure(self):
        self.validate()

    def test_missing_data_fails(self):
        (self.player / DATA / "level0").unlink()
        with self.assertRaisesRegex(ValueError, "missing/empty"):
            self.validate()

    def test_wrong_architecture_fails(self):
        path = self.player / EXE
        pe = bytearray(path.read_bytes())
        pe[68:70] = b"\x4c\x01"
        path.write_bytes(pe)
        with self.assertRaisesRegex(ValueError, "not x64"):
            self.validate()

    def test_invalid_report_fails(self):
        for key, value in (("result", "Failed"), ("head", "b" * 40),
                           ("sandboxOnly", False), ("errors", 1), ("errors", False),
                           ("warnings", -1), ("unityVersion", "wrong"), ("scene", "wrong")):
            with self.subTest(key=key, value=value):
                original = self.report[key]
                self.report[key] = value
                with self.assertRaises(ValueError):
                    self.validate()
                self.report[key] = original

    def test_archive_manifest_matches_payload(self):
        inventory = self.root / "inventory.csv"
        inventory.write_text("asset,license\nexample,review\n")
        gates = self.root / "gates.md"
        gates.write_text("Internal only")
        archive = self.root / "build.zip"
        sha = package(self.player, archive, self.report, inventory, gates)
        self.assertEqual(sha, hashlib.sha256(archive.read_bytes()).hexdigest())
        with zipfile.ZipFile(archive) as contents:
            manifest = json.loads(contents.read("BUILD_MANIFEST.json"))
            self.assertEqual(manifest["head"], self.head)
            self.assertEqual(set(contents.namelist()),
                             {"BUILD_MANIFEST.json"} | {r["path"] for r in manifest["files"]})
            for record in manifest["files"]:
                blob = contents.read(record["path"])
                self.assertEqual(record["sha256"], hashlib.sha256(blob).hexdigest())
                self.assertEqual(record["size"], len(blob))
        with self.assertRaisesRegex(ValueError, "archive exists"):
            package(self.player, archive, self.report, inventory, gates)
