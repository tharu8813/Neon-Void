"""Run the opt-in combat trials on an already Hub-activated Unity Editor."""
import argparse
import datetime
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile

from run_unity_local import ROOT, git, verify_editor_version
from verify_balance_trials import EXPORT_TEST, validate, write_comparison


def sha256(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def run(root, editor, evidence_dir=None):
    head = git(root, "rev-parse", "HEAD")
    if git(root, "status", "--porcelain", "--untracked-files=all"):
        raise ValueError("Use a clean checkout.")
    version = (root / "unity/ProjectSettings/ProjectVersion.txt").read_text(
        encoding="utf-8").splitlines()[0].split(":", 1)[1].strip()
    parent = root / "unity/Logs/balance-verification" / head
    parent.mkdir(parents=True, exist_ok=True)
    if evidence_dir is None:
        directory = Path(tempfile.mkdtemp(prefix="run-", dir=parent))
    else:
        directory = Path(evidence_dir).resolve()
        directory.mkdir(parents=True, exist_ok=False)
    native = directory / "results.xml"
    log = directory / "unity.log"
    evidence = {"head": head, "unity_version": version, "status": "failed",
                "scope": "controlled combat trials only"}
    print(f"Evidence directory: {directory}", flush=True)
    try:
        env = dict(os.environ, NEON_VOID_BALANCE_TRIAL="1",
                   NEON_VOID_BALANCE_OUTPUT=str(directory))
        command = [str(editor), "-batchmode", "-projectPath", str(root / "unity"),
                   "-runTests", "-testPlatform", "PlayMode", "-testFilter", EXPORT_TEST,
                   "-testResults", str(native), "-logFile", str(log)]
        result = subprocess.run(command, cwd=root, env=env, timeout=2100)
        evidence["exit_code"] = result.returncode
        if result.returncode != 0:
            raise ValueError(f"Unity exited {result.returncode}")
        evidence["actual_editor_version"] = verify_editor_version(log, version)
        reports = validate(directory, native, version)
        if git(root, "rev-parse", "HEAD") != head or git(
                root, "status", "--porcelain", "--untracked-files=all"):
            raise ValueError("Checkout changed during trial.")
        output = directory / "comparison.csv"
        write_comparison(reports, output)
        evidence["hashes"] = {path.name: sha256(path) for path in
                              [native, log, output, *sorted(directory.glob("trial-*.json"))]}
        evidence["scenarios"] = len(reports)
        evidence["status"] = "passed"
    except Exception as exc:
        evidence["error"] = f"{type(exc).__name__}: {exc}"
        print(evidence["error"], file=sys.stderr)
    finally:
        evidence["finished_utc"] = datetime.datetime.now(datetime.timezone.utc).isoformat()
        (directory / "summary.json").write_text(json.dumps(evidence, indent=2) + "\n", encoding="utf-8")
    return evidence["status"] == "passed"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--editor", type=Path, required=True, help="Path to licensed Unity Editor executable")
    args = parser.parse_args()
    try:
        editor = args.editor.resolve(strict=True)
        if not editor.is_file():
            raise ValueError("Editor path is not a file.")
        return 0 if run(ROOT, editor) else 1
    except (OSError, ValueError, subprocess.CalledProcessError) as exc:
        print(f"Balance trials blocked: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
