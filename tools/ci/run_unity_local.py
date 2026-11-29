"""Run both Unity suites on an already licensed machine; never activate a license."""
import argparse
import datetime
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

from verify_unity_results import verify

ROOT = Path(__file__).resolve().parents[2]


def git(root, *args):
    return subprocess.check_output(["git", "-C", str(root), *args], text=True).strip()


def run_verification(root, cli, evidence_dir=None):
    sha = git(root, "rev-parse", "HEAD")
    if git(root, "status", "--porcelain", "--untracked-files=all"):
        raise ValueError("Commit/stash changes first; evidence must identify a clean checkout.")

    parent = root / "unity" / "Logs" / "verification" / sha
    parent.mkdir(parents=True, exist_ok=True)
    if evidence_dir is None:
        directory = Path(tempfile.mkdtemp(prefix="run-", dir=parent))
    else:
        directory = Path(evidence_dir).resolve()
        directory.mkdir(parents=True, exist_ok=False)
    evidence = {"head": sha, "environment": "local", "status": "failed", "modes": {}}
    print(f"Evidence directory: {directory}", flush=True)
    try:
        for mode in ("EditMode", "PlayMode"):
            name = mode.lower()
            native = directory / f"{name}-results.xml"
            junit = directory / f"{name}-junit-results.xml"
            log = directory / f"{name}.log"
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
                    raise ValueError(f"Unity CLI exited {completed.returncode}")
                record["counts"] = verify(native)
                if not junit.is_file():
                    raise ValueError("JUnit report missing")
                record["report_sha256"] = hashlib.sha256(native.read_bytes()).hexdigest()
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
    parser.add_argument("--unity-cli", default="unity",
                        help="Path or command for the official Unity CLI")
    args = parser.parse_args()
    cli = shutil.which(args.unity_cli)
    if not cli:
        parser.error("Unity CLI not found. Install the official CLI and activate Unity via Hub.")
    try:
        return 0 if run_verification(ROOT, cli) else 1
    except (OSError, ValueError, subprocess.CalledProcessError) as exc:
        print(f"Verification blocked: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
