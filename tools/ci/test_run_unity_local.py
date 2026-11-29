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
