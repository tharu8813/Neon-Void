"""Mocked orchestration and evidence rejection tests; no licensed Unity execution."""
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import run_integrated_qa as qa
from test_verify_unity_results import report


class IntegratedQaTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.head = "a" * 40
        settings = self.root / "unity/ProjectSettings"
        settings.mkdir(parents=True)
        (settings / "ProjectVersion.txt").write_text("m_EditorVersion: 6000.3.24f1\n")

    def git(self, root, *args):
        return self.head if args[0] == "rev-parse" else ""

    def repo(self, root, dest):
        dest.mkdir()
        (dest / "checks.log").write_text("synthetic")
        return True

    def result(self):
        return json.loads(next(self.root.glob("unity/Logs/integrated-qa/*/*/summary.json")).read_text())

    def test_success_never_approves_release(self):
        def stage(*args, evidence_dir):
            evidence_dir.mkdir()
            (evidence_dir / "summary.json").write_text("{}")
            return True
        with patch.object(qa.unity, "git", side_effect=self.git), patch.object(
                qa, "repository_checks", side_effect=self.repo), patch.object(
                qa.unity, "run_verification", side_effect=stage), patch.object(
                qa.balance, "run", side_effect=stage), patch.object(
                qa.windows, "run", side_effect=stage), patch.object(
                qa, "verify_stage", return_value={}):
            self.assertTrue(qa.run(self.root, "unity", Path("Unity.exe"), "0.0.0-qa"))
        result = self.result()
        self.assertEqual("passed", result["automated_status"])
        self.assertEqual("blocked", result["release_status"])
        self.assertTrue(all(v == "not_verified" for v in result["manual_gates"].values()))

    def test_unity_failure_stops_remaining_stages(self):
        with patch.object(qa.unity, "git", side_effect=self.git), patch.object(
                qa, "repository_checks", side_effect=self.repo), patch.object(
                qa.unity, "run_verification", return_value=False), patch.object(
                qa.balance, "run") as balance, patch.object(qa.windows, "run") as windows:
            self.assertFalse(qa.run(self.root, "unity", Path("Unity.exe"), "0.0.0-qa"))
            balance.assert_not_called()
            windows.assert_not_called()
        result = self.result()
        self.assertEqual("failed", result["stages"]["unity"]["status"])
        self.assertEqual("not_run", result["stages"]["windows"]["status"])

    def test_wrong_head_rejected(self):
        (self.root / "summary.json").write_text(json.dumps({"head": "b" * 40, "status": "passed"}))
        with self.assertRaisesRegex(ValueError, "wrong commit"):
            qa.summary(self.root, self.head)

    def test_changed_checkout_stops_before_next_stage(self):
        def repo(root, dest):
            self.repo(root, dest)
            self.head = "b" * 40
            return True
        with patch.object(qa.unity, "git", side_effect=self.git), patch.object(
                qa, "repository_checks", side_effect=repo), patch.object(
                qa.unity, "run_verification") as runtime:
            self.assertFalse(qa.run(self.root, "unity", Path("Unity.exe"), "0.0.0-qa"))
            runtime.assert_not_called()
        self.assertIn("Checkout changed", self.result()["error"])

    def test_native_report_is_revalidated_even_if_summary_claims_pass(self):
        modes = {}
        for mode in ("EditMode", "PlayMode"):
            native = self.root / (mode.lower() + "-results.xml")
            junit = self.root / (mode.lower() + "-junit-results.xml")
            native.write_bytes(report(["Passed"]))
            junit.write_text("<testsuites/>")
            modes[mode] = dict(status="passed", exit_code=0, counts=qa.verify(native),
                               report_sha256=qa.windows.digest(native), junit_sha256=qa.windows.digest(junit))
        (self.root / "summary.json").write_text(json.dumps(
            dict(head=self.head, status="passed", modes=modes)))
        self.assertEqual(1, qa.verify_stage("unity", self.root, self.head,
                         "0.0.0-qa", "6000.3.24f1")["counts"]["PlayMode"]["passed"])
        (self.root / "playmode-results.xml").write_bytes(report(["Failed"]))
        with self.assertRaisesRegex(ValueError, "digest mismatch"):
            qa.verify_stage("unity", self.root, self.head, "0.0.0-qa", "6000.3.24f1")

    def test_editor_native_evidence_requires_log_and_matching_counts(self):
        modes = {}
        for mode in ("EditMode", "PlayMode"):
            prefix = mode.lower()
            native = self.root / (prefix + "-results.xml")
            log = self.root / (prefix + "-editor.log")
            native.write_bytes(report(["Passed"]))
            log.write_text("synthetic log")
            modes[mode] = dict(status="passed", exit_code=0, counts=qa.verify(native),
                               report_sha256=qa.windows.digest(native),
                               editor_log_sha256=qa.windows.digest(log))
        (self.root / "summary.json").write_text(json.dumps(
            dict(head=self.head, status="passed", runner="editor", modes=modes)))
        result = qa.verify_stage("unity", self.root, self.head, "0.0.0-qa", "6000.3.24f1")
        self.assertEqual("editor", result["runner"])
        self.assertEqual(1, result["counts"]["EditMode"]["passed"])
        (self.root / "playmode-editor.log").write_text("different log")
        with self.assertRaisesRegex(ValueError, "digest mismatch"):
            qa.verify_stage("unity", self.root, self.head, "0.0.0-qa", "6000.3.24f1")
