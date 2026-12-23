"""Run both Unity suites on an already licensed machine; never activate a license."""
import argparse
import datetime
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

from verify_unity_results import verify

ROOT = Path(__file__).resolve().parents[2]


def git(root, *args):
    return subprocess.check_output(["git", "-C", str(root), *args], text=True).strip()


def verify_editor_version(log, expected):
    """Require the engine startup identity in the native Editor log, not its filename."""
    if not log.is_file() or log.stat().st_size == 0:
        raise ValueError("Native Editor log missing or empty")
    versions = set()
    with log.open("r", encoding="utf-8-sig", errors="replace") as stream:
        for line in stream:
            match = re.match(r"^\s*Initialize engine version:\s+(\S+)", line)
            if match:
                versions.add(match.group(1))
    if versions != {expected}:
        raise ValueError(f"Native Editor version mismatch or missing startup identity: "
                         f"expected {expected}, observed {sorted(versions)}")
    return expected


def run_verification(root, cli=None, evidence_dir=None, *, editor=None):
    if (cli is None) == (editor is None):
        raise ValueError("Select exactly one Unity runner: CLI or Editor.")
    runner = "editor" if editor is not None else "cli"
    sha = git(root, "rev-parse", "HEAD")
    if git(root, "status", "--porcelain", "--untracked-files=all"):
        raise ValueError("Commit/stash changes first; evidence must identify a clean checkout.")

    expected_version = None
    if editor is not None:
        expected_version = (root / "unity/ProjectSettings/ProjectVersion.txt").read_text(
            encoding="utf-8").splitlines()[0].split(":", 1)[1].strip()
        if not expected_version:
            raise ValueError("Project Editor version is empty")

    parent = root / "unity" / "Logs" / "verification" / sha
    parent.mkdir(parents=True, exist_ok=True)
    if evidence_dir is None:
        directory = Path(tempfile.mkdtemp(prefix="run-", dir=parent))
    else:
        directory = Path(evidence_dir).resolve()
        directory.mkdir(parents=True, exist_ok=False)
    evidence = {"head": sha, "environment": "local", "runner": runner,
                "status": "failed", "modes": {}}
    print(f"Evidence directory: {directory}", flush=True)
    try:
        for mode in ("EditMode", "PlayMode"):
            name = mode.lower()
            native = directory / f"{name}-results.xml"
            junit = directory / f"{name}-junit-results.xml"
            log = directory / f"{name}.log"
            if editor is not None:
                # Unity Test Framework owns editor exit; -quit can terminate tests early.
                # Keep rendering enabled for PlayMode UI/graphics coverage.
                engine_log = directory / f"{name}-editor.log"
                command = [str(editor), "-batchmode", "-projectPath", str(root / "unity"),
                           "-runTests", "-testPlatform", mode, "-testResults", str(native),
                           "-logFile", str(engine_log)]
            else:
                command = [cli, "test", str(root / "unity"), "--mode", mode,
                           "--report-format", "nunit,junit", "--output", str(native),
                           "--junit-output", str(junit), "--timeout", "1800"]
            print(f"Running {mode}; log: {log}", flush=True)
            record = {"status": "failed"}
            evidence["modes"][mode] = record
            try:
                with log.open("w", encoding="utf-8") as stream:
                    completed = subprocess.run(command, cwd=root, stdout=stream,
                                               stderr=subprocess.STDOUT, timeout=2100)
                record["exit_code"] = completed.returncode
                if completed.returncode != 0:
                    raise ValueError(f"Unity {runner} exited {completed.returncode}")
                record["counts"] = verify(native)
                record["report_sha256"] = hashlib.sha256(native.read_bytes()).hexdigest()
                if editor is not None:
                    record["actual_editor_version"] = verify_editor_version(engine_log, expected_version)
                    record["editor_log_sha256"] = hashlib.sha256(engine_log.read_bytes()).hexdigest()
                else:
                    if not junit.is_file() or junit.stat().st_size == 0:
                        raise ValueError("JUnit report missing or empty")
                    record["junit_sha256"] = hashlib.sha256(junit.read_bytes()).hexdigest()
                record["status"] = "passed"
            except (OSError, ValueError, KeyError, subprocess.TimeoutExpired) as exc:
                record["error"] = str(exc)
            except Exception as exc:
                # A malformed XML or other unexpected verifier failure is never a pass.
                record["error"] = f"{type(exc).__name__}: {exc}"
            print(f"{mode}: {record['status']}", flush=True)
        if git(root, "rev-parse", "HEAD") != sha or git(
                root, "status", "--porcelain", "--untracked-files=all"):
            evidence["error"] = "Checkout changed during verification."
        elif all(evidence["modes"][mode]["status"] == "passed"
                 for mode in ("EditMode", "PlayMode")):
            evidence["status"] = "passed"
    finally:
        evidence["finished_utc"] = datetime.datetime.now(datetime.timezone.utc).isoformat()
        (directory / "summary.json").write_text(json.dumps(evidence, indent=2) + "\n",
                                               encoding="utf-8")
    return evidence["status"] == "passed"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    runners = parser.add_mutually_exclusive_group()
    runners.add_argument("--unity-cli", help="Path or command for the official Unity CLI")
    runners.add_argument("--editor", type=Path, help="Path to Hub-activated Unity Editor")
    args = parser.parse_args()
    try:
        if args.editor is not None:
            editor = args.editor.resolve(strict=True)
            if not editor.is_file():
                raise ValueError("Editor executable missing")
            return 0 if run_verification(ROOT, editor=editor) else 1
        cli = shutil.which(args.unity_cli or "unity")
        if not cli:
            raise ValueError("Unity CLI not found. Use --editor with a Hub-activated Editor.")
        return 0 if run_verification(ROOT, cli) else 1
    except (OSError, ValueError, subprocess.CalledProcessError) as exc:
        print(f"Verification blocked: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
