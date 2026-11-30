import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

from run_unity_local import run_verification
from test_verify_unity_results import report


class LocalVerificationTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.sha = "a" * 40
        settings = self.root / "unity/ProjectSettings"
        settings.mkdir(parents=True)
        (settings / "ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.24f1\n")

    def git(self, root, *args):
        return self.sha if args[0] == "rev-parse" else ""

    def fake_cli(self, command, **kwargs):
        Path(command[command.index("--output") + 1]).write_bytes(report(["Passed"]))
        Path(command[command.index("--junit-output") + 1]).write_text("<testsuites/>")
        return subprocess.CompletedProcess(command, 0)

    def summary(self):
        paths = list(self.root.glob("unity/Logs/verification/*/*/summary.json"))
        self.assertEqual(len(paths), 1)
        return json.loads(paths[0].read_text())

    def test_both_modes_pass_and_record_sha(self):
        with patch("run_unity_local.git", side_effect=self.git), patch(
                "run_unity_local.subprocess.run", side_effect=self.fake_cli) as cli:
            self.assertTrue(run_verification(self.root, "unity"))
        self.assertEqual(cli.call_count, 2)
        self.assertEqual(self.summary()["head"], self.sha)
        self.assertEqual(self.summary()["status"], "passed")

    def test_missing_report_is_failure_and_second_mode_runs(self):
        with patch("run_unity_local.git", side_effect=self.git), patch(
                "run_unity_local.subprocess.run",
                return_value=subprocess.CompletedProcess([], 0)) as cli:
            self.assertFalse(run_verification(self.root, "unity"))
        self.assertEqual(cli.call_count, 2)
        self.assertEqual(self.summary()["status"], "failed")

    def test_dirty_checkout_refused(self):
        with patch("run_unity_local.git", side_effect=[self.sha, " M file"]), patch(
                "run_unity_local.subprocess.run") as cli:
            with self.assertRaises(ValueError):
                run_verification(self.root, "unity")
        cli.assert_not_called()

    def test_changed_head_cannot_pass(self):
        with patch("run_unity_local.git", side_effect=[self.sha, "", "b" * 40]), patch(
                "run_unity_local.subprocess.run", side_effect=self.fake_cli):
            self.assertFalse(run_verification(self.root, "unity"))
        self.assertIn("changed", self.summary()["error"])

    def test_failed_cli_cannot_pass(self):
        with patch("run_unity_local.git", side_effect=self.git), patch(
                "run_unity_local.subprocess.run",
                return_value=subprocess.CompletedProcess([], 6)):
            self.assertFalse(run_verification(self.root, "unity"))
        self.assertEqual(self.summary()["modes"]["EditMode"]["exit_code"], 6)

    def fake_editor(self, command, **kwargs):
        self.assertNotIn("-quit", command)
        self.assertNotIn("-nographics", command)
        self.assertIn("-runTests", command)
        Path(command[command.index("-testResults") + 1]).write_bytes(report(["Passed"]))
        Path(command[command.index("-logFile") + 1]).write_text(
            "Initialize engine version: 6000.3.24f1 (fixture)\n")
        return subprocess.CompletedProcess(command, 0)

    def test_editor_only_runs_both_native_suites(self):
        with patch("run_unity_local.git", side_effect=self.git), patch(
                "run_unity_local.subprocess.run", side_effect=self.fake_editor) as editor:
            self.assertTrue(run_verification(self.root, editor=Path("Unity.exe")))
        self.assertEqual(editor.call_count, 2)
        self.assertEqual(self.summary()["runner"], "editor")
        for mode in ("EditMode", "PlayMode"):
            record = self.summary()["modes"][mode]
            self.assertIn("editor_log_sha256", record)
            self.assertEqual("6000.3.24f1", record["actual_editor_version"])
            self.assertNotIn("junit_sha256", record)
        self.assertEqual(editor.call_args_list[1].args[0][
            editor.call_args_list[1].args[0].index("-testPlatform") + 1], "PlayMode")

    def test_editor_without_log_cannot_pass(self):
        def incomplete(command, **kwargs):
            Path(command[command.index("-testResults") + 1]).write_bytes(report(["Passed"]))
            return subprocess.CompletedProcess(command, 0)
        with patch("run_unity_local.git", side_effect=self.git), patch(
                "run_unity_local.subprocess.run", side_effect=incomplete):
            self.assertFalse(run_verification(self.root, editor=Path("Unity.exe")))
        self.assertIn("log missing", self.summary()["modes"]["PlayMode"]["error"])

    def test_editor_wrong_missing_or_conflicting_startup_version_cannot_pass(self):
        from run_unity_local import verify_editor_version
        log = self.root / "engine.log"
        good = "Initialize engine version: 6000.3.24f1 (fixture)\n"
        for contents in ("unrelated log", "Initialize engine version: 6000.6.10f1 (fixture)\n",
                         good + "Initialize engine version: 6000.6.10f1 (fixture)\n"):
            log.write_text(contents)
            with self.subTest(contents=contents), self.assertRaisesRegex(ValueError, "version mismatch"):
                verify_editor_version(log, "6000.3.24f1")
        log.write_text(good + good)
        self.assertEqual("6000.3.24f1", verify_editor_version(log, "6000.3.24f1"))

    def test_runner_selection_is_exclusive(self):
        with self.assertRaisesRegex(ValueError, "exactly one"):
            run_verification(self.root)
        with self.assertRaisesRegex(ValueError, "exactly one"):
            run_verification(self.root, "unity", editor=Path("Unity.exe"))
