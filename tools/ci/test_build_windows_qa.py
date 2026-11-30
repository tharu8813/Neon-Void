"""Synthetic PE/report fixtures; no Unity build or Windows execution takes place."""
import hashlib
import json
from pathlib import Path
import struct
import tempfile
import unittest
import zipfile

from build_windows_qa import DATA, EXE, SCENE, package, validate_player, verify_archive, windows_path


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

    def make_archive(self):
        inventory = self.root / "inventory.csv"
        inventory.write_text("asset,license\nexample,review\n")
        gates = self.root / "gates.md"
        gates.write_text("Internal only")
        archive = self.root / "build.zip"
        sha = package(self.player, archive, self.report, inventory, gates)
        return archive, sha

    def inspect(self, archive, sha=None):
        return verify_archive(archive, self.head, self.version, self.editor, sha)

    def rewrite_archive(self, archive, transform):
        modified = self.root / "modified.zip"
        with zipfile.ZipFile(archive) as source, zipfile.ZipFile(modified, "w") as dest:
            for info in source.infolist():
                for name, data in transform(info.filename, source.read(info)):
                    dest.writestr(name, data)
        return modified

    def test_independent_verification_requires_matching_digest_and_identity(self):
        archive, sha = self.make_archive()
        self.assertEqual(sha, self.inspect(archive, sha))
        with self.assertRaisesRegex(ValueError, "SHA-256 mismatch"):
            self.inspect(archive, "0" * 64)
        with self.assertRaisesRegex(ValueError, "identity mismatch"):
            verify_archive(archive, "b" * 40, self.version, self.editor)

    def test_valid_crc_but_changed_payload_is_refused(self):
        archive, _ = self.make_archive()
        altered = self.rewrite_archive(archive, lambda name, data:
            [(name, b"X" + data[1:] if name == DATA + "/level0" else data)])
        with zipfile.ZipFile(altered) as check:
            self.assertIsNone(check.testzip())
        with self.assertRaisesRegex(ValueError, "payload mismatch"):
            self.inspect(altered)

    def test_unlisted_member_is_refused(self):
        archive, _ = self.make_archive()
        with zipfile.ZipFile(archive, "a") as out:
            out.writestr("unexpected.dll", b"extra")
        with self.assertRaisesRegex(ValueError, "unlisted"):
            self.inspect(archive)

    def test_case_collision_is_refused(self):
        archive, _ = self.make_archive()
        with zipfile.ZipFile(archive, "a") as out:
            out.writestr(EXE.lower(), b"extra")
        with self.assertRaisesRegex(ValueError, "case-colliding"):
            self.inspect(archive)

    def test_unsafe_windows_paths_are_refused(self):
        for name in ("../file", "/file", "C:/file", "folder\\file",
                     "a//b", "folder/NUL.txt", "CON .txt", "a/last.", "a/last ",
                     "a/file:stream", "a/COM¹.txt", "a/\x01"):
            with self.subTest(name=name), self.assertRaises(ValueError):
                windows_path(name)

    def test_missing_manifest_record_is_refused(self):
        archive, _ = self.make_archive()
        def alter(name, data):
            if name == "BUILD_MANIFEST.json":
                manifest = json.loads(data)
                manifest["files"] = [r for r in manifest["files"] if r["path"] != EXE]
                data = json.dumps(manifest).encode()
            return [(name, data)]
        altered = self.rewrite_archive(archive, alter)
        with self.assertRaisesRegex(ValueError, "unlisted"):
            self.inspect(altered)
