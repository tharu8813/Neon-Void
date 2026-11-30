"""Mocked orchestration and evidence rejection tests; no licensed Unity execution."""
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import run_integrated_qa as qa
from test_verify_unity_results import report
from test_verify_balance_trials import fixture
from verify_balance_trials import EXPORT_TEST, SCENARIOS, write_comparison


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

    def test_execution_identity_guard_rejects_wrong_checkout_before_any_stage(self):
        with patch.object(qa.unity, "git", side_effect=self.git), patch.object(
                qa, "repository_checks") as repository, patch.object(
                qa.unity, "run_verification") as native:
            for kwargs, message in (
                    ({"expected_head": "a" * 39}, "invalid expected Git HEAD"),
                    ({"expected_head": "b" * 40}, "checkout does not match reviewed HEAD"),
                    ({"expected_head": self.head, "expected_editor_version": "6000.6.10f1"},
                     "project Editor version does not match reviewed version")):
                with self.subTest(kwargs=kwargs), self.assertRaisesRegex(ValueError, message):
                    qa.run(self.root, None, Path("Unity.exe"), "0.0.0-qa", **kwargs)
            repository.assert_not_called()
            native.assert_not_called()
        self.assertFalse((self.root / "unity/Logs").exists())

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

    def synthetic_success(self, tamper=False):
        def stage(*args, evidence_dir):
            evidence_dir.mkdir()
            (evidence_dir / "summary.json").write_text("{}")
            return True

        def last_stage(*args, evidence_dir):
            stage(*args, evidence_dir=evidence_dir)
            if tamper:
                (evidence_dir.parent / "repository/checks.log").write_text("changed later")
            return True

        with patch.object(qa.unity, "git", side_effect=self.git), patch.object(
                qa, "repository_checks", side_effect=self.repo), patch.object(
                qa.unity, "run_verification", side_effect=stage), patch.object(
                qa.balance, "run", side_effect=stage), patch.object(
                qa.windows, "run", side_effect=last_stage), patch.object(
                qa, "verify_stage", return_value={}):
            return qa.run(self.root, "unity", Path("Unity.exe"), "0.0.0-qa")

    def test_later_stage_cannot_invalidate_earlier_evidence_and_still_pass(self):
        self.assertFalse(self.synthetic_success(tamper=True))
        result = self.result()
        self.assertEqual("failed", result["automated_status"])
        self.assertIn("digest mismatch", result["error"])
        self.assertEqual("blocked", result["release_status"])

    def test_offline_verifier_rejects_wrong_identity_and_changed_stage_summary(self):
        self.assertTrue(self.synthetic_success())
        directory = next(self.root.glob("unity/Logs/integrated-qa/*/*/summary.json")).parent
        with patch.object(qa, "verify_stage", return_value={}):
            result = qa.verify_integrated_evidence(directory, self.head, "0.0.0-qa", "6000.3.24f1")
            self.assertEqual("blocked", result["release_status"])
            for head, version, editor in (
                    ("b" * 40, "0.0.0-qa", "6000.3.24f1"),
                    (self.head, "0.0.0-qa.1", "6000.3.24f1"),
                    (self.head, "0.0.0-qa", "6000.6.10f1")):
                with self.assertRaisesRegex(ValueError, "identity mismatch"):
                    qa.verify_integrated_evidence(directory, head, version, editor)
            (directory / "unity/summary.json").write_text('{"changed":true}')
            with self.assertRaisesRegex(ValueError, "digest mismatch"):
                qa.verify_integrated_evidence(directory, self.head, "0.0.0-qa", "6000.3.24f1")

    def test_offline_verifier_rejects_malformed_expected_identity(self):
        self.assertTrue(self.synthetic_success())
        directory = next(self.root.glob("unity/Logs/integrated-qa/*/*/summary.json")).parent
        for head, version in (
                ("a" * 39, "0.0.0-qa"),
                (self.head, "0.0.0-other")):
            with patch.object(qa, "verify_stage") as verify_stage:
                with self.assertRaisesRegex(ValueError, "Invalid expected head or QA version"):
                    qa.verify_integrated_evidence(directory, head, version, "6000.3.24f1")
                verify_stage.assert_not_called()

    def test_offline_verifier_rejects_forged_approval_and_missing_stage(self):
        self.assertTrue(self.synthetic_success())
        directory = next(self.root.glob("unity/Logs/integrated-qa/*/*/summary.json")).parent
        summary_path = directory / "summary.json"
        original = self.result()
        for change, message in (
                ({"release_status": "approved"}, "must not approve"),
                ({"manual_gates": {}}, "must not approve"),
                ({"stages": {"repository": original["stages"]["repository"]}}, "stage set mismatch"),
                ({"automated_status": "failed"}, "not passed")):
            summary_path.write_text(json.dumps({**original, **change}))
            with patch.object(qa, "verify_stage", return_value={}):
                with self.assertRaisesRegex(ValueError, message):
                    qa.verify_integrated_evidence(directory, self.head, "0.0.0-qa", "6000.3.24f1")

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

    def test_balance_comparison_must_match_validated_json_even_with_matching_digest(self):
        native = self.root / "results.xml"
        native.write_text(
            f'<test-run result="Passed" total="1" passed="1" failed="0" skipped="0" inconclusive="0">'
            f'<test-case fullname="{EXPORT_TEST}" result="Passed"/></test-run>', encoding="utf-8")
        reports = [fixture(name) for name in SCENARIOS]
        for data in reports:
            (self.root / f'trial-{data["scenario"]}.json').write_text(json.dumps(data))
        (self.root / "unity.log").write_text("Initialize engine version: 6000.3.24f1 (fixture)\n")
        output = self.root / "comparison.csv"
        write_comparison(reports, output)

        def summarize():
            names = ["results.xml", "unity.log", "comparison.csv"] + [
                f"trial-{name}.json" for name in SCENARIOS]
            (self.root / "summary.json").write_text(json.dumps(
                dict(head=self.head, status="passed", unity_version="6000.3.24f1",
                     actual_editor_version="6000.3.24f1",
                     exit_code=0, scenarios=len(reports), hashes={
                         name: qa.windows.digest(self.root / name) for name in names})))

        summarize()
        self.assertEqual(len(reports), qa.verify_stage("balance", self.root, self.head,
                         "0.0.0-qa", "6000.3.24f1")["scenarios"])
        log = self.root / "unity.log"
        for wrong in ("synthetic log", "Initialize engine version: 6000.6.10f1 (fixture)\n"):
            log.write_text(wrong)
            summarize()  # a matching digest is not sufficient for version identity
            with self.assertRaisesRegex(ValueError, "version mismatch"):
                qa.verify_stage("balance", self.root, self.head, "0.0.0-qa", "6000.3.24f1")
        log.write_text("Initialize engine version: 6000.3.24f1 (fixture)\n")
        summarize()
        original = output.read_text()
        for change in (original.replace("baseline,", "wrong,", 1),
                       original.splitlines()[0] + "\n", original + "extra,row\n"):
            with self.subTest(change=change[:70]):
                output.write_text(change)
                summarize()  # deliberately recompute the hash of inconsistent content
                with self.assertRaisesRegex(ValueError, "comparison CSV disagrees"):
                    qa.verify_stage("balance", self.root, self.head, "0.0.0-qa", "6000.3.24f1")

    def test_windows_summary_cannot_bypass_archive_digest(self):
        native = self.root / "build-report.json"
        native.write_text("{}")
        for value in (None, "", "x" * 64, 123):
            (self.root / "summary.json").write_text(json.dumps(
                dict(head=self.head, status="passed", version="0.0.0-qa", exit_code=0,
                     archive=f"NeonVoid-0.0.0-qa-win-x64-{self.head[:12]}.zip",
                     report_sha256=qa.windows.digest(native), archive_sha256=value)))
            with self.subTest(value=value), patch.object(qa.windows, "validate_report"), patch.object(
                    qa.windows, "verify_archive") as archive:
                with self.assertRaisesRegex(ValueError, "archive digest"):
                    qa.verify_stage("windows", self.root, self.head, "0.0.0-qa", "6000.3.24f1")
                archive.assert_not_called()

    def test_editor_native_evidence_requires_log_and_matching_counts(self):
        modes = {}
        for mode in ("EditMode", "PlayMode"):
            prefix = mode.lower()
            native = self.root / (prefix + "-results.xml")
            log = self.root / (prefix + "-editor.log")
            native.write_bytes(report(["Passed"]))
            log.write_text("Initialize engine version: 6000.3.24f1 (fixture)\n")
            modes[mode] = dict(status="passed", exit_code=0, counts=qa.verify(native),
                               report_sha256=qa.windows.digest(native),
                               actual_editor_version="6000.3.24f1",
                               editor_log_sha256=qa.windows.digest(log))
        (self.root / "summary.json").write_text(json.dumps(
            dict(head=self.head, status="passed", runner="editor", modes=modes)))
        result = qa.verify_stage("unity", self.root, self.head, "0.0.0-qa", "6000.3.24f1")
        self.assertEqual("editor", result["runner"])
        self.assertEqual(1, result["counts"]["EditMode"]["passed"])
        (self.root / "playmode-editor.log").write_text("different log")
        with self.assertRaisesRegex(ValueError, "digest mismatch"):
            qa.verify_stage("unity", self.root, self.head, "0.0.0-qa", "6000.3.24f1")

    def test_editor_log_version_must_match_even_if_digest_and_summary_are_updated(self):
        modes = {}
        for mode in ("EditMode", "PlayMode"):
            prefix = mode.lower()
            native = self.root / (prefix + "-results.xml")
            log = self.root / (prefix + "-editor.log")
            native.write_bytes(report(["Passed"]))
            version = "6000.3.24f1" if mode == "EditMode" else "6000.6.10f1"
            log.write_text(f"Initialize engine version: {version} (fixture)\n")
            modes[mode] = dict(status="passed", exit_code=0, counts=qa.verify(native),
                               report_sha256=qa.windows.digest(native),
                               actual_editor_version="6000.3.24f1",
                               editor_log_sha256=qa.windows.digest(log))
        (self.root / "summary.json").write_text(json.dumps(
            dict(head=self.head, status="passed", runner="editor", modes=modes)))
        with self.assertRaisesRegex(ValueError, "version mismatch"):
            qa.verify_stage("unity", self.root, self.head, "0.0.0-qa", "6000.3.24f1")
