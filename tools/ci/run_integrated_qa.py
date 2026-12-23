"""Run the internal QA sequence on a licensed Windows machine, not a release approval."""
import argparse
import datetime
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

import build_windows_qa as windows
import run_balance_trials as balance
import run_unity_local as unity
from verify_unity_results import verify
from verify_balance_trials import SCENARIOS, validate, verify_comparison

STAGES = ("repository", "unity", "balance", "windows")
MANUAL_GATES = ("Windows actual gameplay and save fault testing",
                "performance on target hardware", "skipped test review",
                "policy decisions", "redistribution and signing review",
                "release and main merge approval")


def clean(root, head):
    if unity.git(root, "rev-parse", "HEAD") != head or unity.git(
            root, "status", "--porcelain", "--untracked-files=all"):
        raise ValueError("Checkout changed; do not mix evidence from different commits.")


def summary(directory, head):
    record = json.loads((directory / "summary.json").read_text(encoding="utf-8"))
    if record.get("head") != head or record.get("status") != "passed":
        raise ValueError("Stage summary not passed or wrong commit.")
    return record


def match_hash(path, expected):
    if not isinstance(expected, str) or windows.digest(path) != expected:
        raise ValueError(f"Evidence digest mismatch: {path.name}")


def verify_stage(stage, directory, head, version, editor_version):
    record = summary(directory, head)
    if stage == "unity":
        counts = {}
        runner = record.get("runner", "cli")  # compatibility with old CLI evidence
        if runner not in ("cli", "editor"):
            raise ValueError("Unknown Unity runner")
        for mode in ("EditMode", "PlayMode"):
            result = record["modes"][mode]
            native = directory / (mode.lower() + "-results.xml")
            junit = directory / (mode.lower() + "-junit-results.xml")
            if result["status"] != "passed" or result["exit_code"] != 0:
                raise ValueError(f"{mode} did not pass")
            match_hash(native, result["report_sha256"])
            if runner == "editor":
                log = directory / (mode.lower() + "-editor.log")
                match_hash(log, result["editor_log_sha256"])
                actual_version = unity.verify_editor_version(log, editor_version)
                if result.get("actual_editor_version") != actual_version:
                    raise ValueError("Native Editor version summary mismatch")
            else:
                if junit.stat().st_size == 0:
                    raise ValueError("JUnit report is empty")
                match_hash(junit, result["junit_sha256"])
            counts[mode] = verify(native)
            if counts[mode] != result["counts"]:
                raise ValueError(f"{mode} counts mismatch")
        return {"counts": counts, "runner": runner}
    if stage == "balance":
        if record["unity_version"] != editor_version or record["exit_code"] != 0:
            raise ValueError("Balance editor version or exit code mismatch.")
        expected = {"results.xml", "unity.log", "comparison.csv"} | {
            f"trial-{name}.json" for name in SCENARIOS}
        if set(record["hashes"]) != expected:
            raise ValueError("Balance evidence file set mismatch")
        for name in sorted(expected):
            match_hash(directory / name, record["hashes"][name])
        actual_version = unity.verify_editor_version(directory / "unity.log", editor_version)
        if record.get("actual_editor_version") != actual_version:
            raise ValueError("Balance native Editor version summary mismatch")
        reports = validate(directory, directory / "results.xml", editor_version)
        verify_comparison(reports, directory / "comparison.csv")
        if len(reports) != len(SCENARIOS) or record["scenarios"] != len(reports):
            raise ValueError("Balance scenario count mismatch")
        return {"scenarios": len(reports)}
    if stage == "windows":
        name = f"NeonVoid-{version}-win-x64-{head[:12]}.zip"
        if record["version"] != version or record["archive"] != name or record["exit_code"] != 0:
            raise ValueError("Windows build identity mismatch")
        native = directory / "build-report.json"
        match_hash(native, record["report_sha256"])
        native_report = json.loads(native.read_text(encoding="utf-8-sig"))
        windows.validate_report(native_report, head, version, editor_version)
        expected_sha = record.get("archive_sha256")
        if not isinstance(expected_sha, str) or not windows.SHA256.fullmatch(expected_sha):
            raise ValueError("Missing or invalid Windows archive digest")
        sha = windows.verify_archive(directory / name, head, version, editor_version,
                                     expected_sha)
        import zipfile
        with zipfile.ZipFile(directory / name) as archive:
            if json.loads(archive.read("BUILD_REPORT.json")) != native_report:
                raise ValueError("Packaged and native build report differ")
        return {"archive": name, "sha256": sha}
    raise ValueError("Unknown stage")


def verify_completed_stages(directory, evidence, head, version, editor_version):
    """Recheck the recorded stage identities, digests and native evidence together."""
    if not windows.HEAD.fullmatch(head) or not windows.VERSION.fullmatch(version):
        raise ValueError("Invalid expected head or QA version.")
    if (evidence.get("head"), evidence.get("version"), evidence.get("unity_version")) != (
            head, version, editor_version):
        raise ValueError("Integrated evidence identity mismatch.")
    if evidence.get("release_status") != "blocked" or evidence.get("manual_gates") != {
            gate: "not_verified" for gate in MANUAL_GATES}:
        raise ValueError("Automated evidence must not approve release or manual gates.")
    stages = evidence.get("stages")
    if not isinstance(stages, dict) or set(stages) != set(STAGES):
        raise ValueError("Integrated stage set mismatch.")
    for stage in STAGES:
        record = stages[stage]
        if record.get("status") != "passed" or record.get("directory") != stage:
            raise ValueError(f"{stage}: missing passed stage or directory mismatch.")
        dest = directory / stage
        if stage == "repository":
            log = dest / "checks.log"
            if log.stat().st_size == 0:
                raise ValueError("Repository checks log is empty.")
            match_hash(log, record.get("log_sha256"))
            details = {"log_sha256": windows.digest(log)}
        else:
            match_hash(dest / "summary.json", record.get("summary_sha256"))
            details = verify_stage(stage, dest, head, version, editor_version)
            details["summary_sha256"] = windows.digest(dest / "summary.json")
        if record != {"status": "passed", "directory": stage, **details}:
            raise ValueError(f"{stage}: aggregate details mismatch.")


def verify_integrated_evidence(directory, head, version, editor_version):
    """Offline consistency verification; neither execution nor proof of provenance."""
    evidence = json.loads((directory / "summary.json").read_text(encoding="utf-8"))
    if evidence.get("automated_status") != "passed" or "error" in evidence:
        raise ValueError("Integrated automated status is not passed.")
    verify_completed_stages(directory, evidence, head, version, editor_version)
    return evidence


def repository_checks(root, directory):
    directory.mkdir(exist_ok=False)
    commands = [
        [sys.executable, "tools/verify_package.py"],
        [sys.executable, "tools/ci/verify_project_metadata.py"],
        [sys.executable, "-m", "unittest", "discover", "-s", "tools/ci", "-p", "test_*.py", "-v"],
    ]
    with (directory / "checks.log").open("w", encoding="utf-8") as log:
        for command in commands:
            result = subprocess.run(command, cwd=root, stdout=log,
                                    stderr=subprocess.STDOUT, timeout=300)
            if result.returncode:
                return False
    return True


def run(root, cli, editor, version, *, expected_head=None, expected_editor_version=None):
    head = unity.git(root, "rev-parse", "HEAD")
    windows.require(windows.HEAD.fullmatch(head), "invalid Git HEAD")
    windows.require(windows.VERSION.fullmatch(version), "invalid QA version")
    if expected_head is not None:
        windows.require(windows.HEAD.fullmatch(expected_head), "invalid expected Git HEAD")
        windows.require(head == expected_head, "checkout does not match reviewed HEAD")
    clean(root, head)
    editor_version = (root / "unity/ProjectSettings/ProjectVersion.txt").read_text(
        encoding="utf-8").splitlines()[0].split(":", 1)[1].strip()
    if expected_editor_version is not None:
        windows.require(editor_version == expected_editor_version,
                        "project Editor version does not match reviewed version")
    parent = root / "unity/Logs/integrated-qa" / head
    parent.mkdir(parents=True, exist_ok=True)
    directory = Path(tempfile.mkdtemp(prefix="run-", dir=parent))
    evidence = {"head": head, "version": version, "unity_version": editor_version,
                "automated_status": "failed", "release_status": "blocked",
                "manual_gates": {gate: "not_verified" for gate in MANUAL_GATES},
                "stages": {stage: {"status": "not_run"} for stage in STAGES}}
    print(f"Integrated evidence: {directory}", flush=True)
    actions = {
        "repository": lambda dest: repository_checks(root, dest),
        "unity": lambda dest: (unity.run_verification(root, cli, evidence_dir=dest)
                               if cli is not None else
                               unity.run_verification(root, editor=editor, evidence_dir=dest)),
        "balance": lambda dest: balance.run(root, editor, evidence_dir=dest),
        "windows": lambda dest: windows.run(root, editor, version, evidence_dir=dest),
    }
    try:
        for stage in STAGES:
            clean(root, head)
            dest = directory / stage
            evidence["stages"][stage] = {"status": "failed", "directory": stage}
            print(f"Running {stage}", flush=True)
            if not actions[stage](dest):
                raise ValueError(f"{stage} failed; later stages not run")
            clean(root, head)
            if stage == "repository":
                details = {"log_sha256": windows.digest(dest / "checks.log")}
            else:
                details = verify_stage(stage, dest, head, version, editor_version)
                details["summary_sha256"] = windows.digest(dest / "summary.json")
            evidence["stages"][stage].update(status="passed", **details)
        # A later stage can change an earlier stage's evidence. Do not publish
        # success based only on the earlier per-stage checks.
        verify_completed_stages(directory, evidence, head, version, editor_version)
        clean(root, head)
        evidence["automated_status"] = "passed"
    except Exception as exc:
        evidence["error"] = f"{type(exc).__name__}: {exc}"
        print(evidence["error"], file=sys.stderr)
    finally:
        evidence["finished_utc"] = datetime.datetime.now(datetime.timezone.utc).isoformat()
        windows.json_write(directory / "summary.json", evidence)
    return evidence["automated_status"] == "passed"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity-cli", help="Optional official CLI; default runs the Editor directly")
    modes = parser.add_mutually_exclusive_group(required=True)
    modes.add_argument("--editor", type=Path)
    modes.add_argument("--verify-evidence", type=Path, metavar="DIRECTORY",
                       help="Offline revalidation of an existing integrated evidence directory")
    parser.add_argument("--expected-head", help="Full reviewed Git SHA (optional execution guard; required offline)")
    parser.add_argument("--expected-editor-version", help="Reviewed project Unity version (optional execution guard; required offline)")
    parser.add_argument("--version")
    args = parser.parse_args()
    if args.verify_evidence is not None:
        if not (args.expected_head and args.expected_editor_version and args.version):
            parser.error("--verify-evidence requires --expected-head, --expected-editor-version and --version")
        if args.unity_cli:
            parser.error("--unity-cli is only for execution")
        try:
            verify_integrated_evidence(args.verify_evidence, args.expected_head,
                                       args.version, args.expected_editor_version)
            print("Integrated evidence is internally consistent; release remains blocked.")
            return 0
        except Exception as exc:
            print(f"Integrated evidence rejected: {type(exc).__name__}: {exc}", file=sys.stderr)
            return 1
    try:
        windows.require(os.name == "nt", "run on a licensed Windows Unity installation")
        cli = shutil.which(args.unity_cli) if args.unity_cli else None
        if args.unity_cli:
            windows.require(cli, "requested Unity CLI not found")
        editor = args.editor.resolve(strict=True)
        windows.require(editor.is_file(), "editor executable missing")
        return 0 if run(unity.ROOT, cli, editor, args.version or "0.0.0-qa",
                        expected_head=args.expected_head,
                        expected_editor_version=args.expected_editor_version) else 1
    except (OSError, ValueError, subprocess.CalledProcessError) as exc:
        print(f"Integrated QA blocked: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
