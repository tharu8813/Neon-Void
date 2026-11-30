"""Build a local Windows QA ZIP from a disposable export of a clean Git commit."""
import argparse
import datetime
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import stat
import struct
import subprocess
import sys
import tempfile
import zipfile

from run_unity_local import ROOT, git

EXE = "NeonVoid-QA.exe"
DATA = "NeonVoid-QA_Data"
SCENE = "Assets/_NeonVoid/Scenes/Prototype_Loop.unity"
METHOD = "NeonVoid.EditorTools.WindowsQaBuild.Build"
VERSION = re.compile(r"[0-9]+\.[0-9]+\.[0-9]+-qa(?:\.[0-9]+)?\Z")
HEAD = re.compile(r"[0-9a-f]{40}\Z")
SHA256 = re.compile(r"[0-9a-f]{64}\Z")
REQUIRED_PLAYER = (EXE, "UnityPlayer.dll", DATA + "/globalgamemanagers",
                   DATA + "/boot.config", DATA + "/level0")
REQUIRED_METADATA = ("BUILD_REPORT.json", "THIRD_PARTY_INVENTORY.csv",
                     "RELEASE_GATES.md", "QA_README.txt")
MANIFEST = "BUILD_MANIFEST.json"
MAX_JSON_BYTES = 8 * 1024 * 1024
RESERVED_WINDOWS = {"CON", "PRN", "AUX", "NUL"} | {f"{prefix}{digit}"
                    for prefix in ("COM", "LPT") for digit in "123456789¹²³"}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(path):
    sha = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            sha.update(chunk)
    return sha.hexdigest()


def json_write(path, data):
    path.write_text(json.dumps(data, indent=2, sort_keys=True) + "\n", encoding="utf-8")


def check_pe_header(stream, name, size):
    require(stream.read(2) == b"MZ", f"{name}: missing DOS header")
    stream.seek(0x3C)
    offset = stream.read(4)
    require(len(offset) == 4, f"{name}: truncated header")
    offset = struct.unpack("<I", offset)[0]
    require(64 <= offset <= size - 6, f"{name}: invalid PE offset")
    stream.seek(offset)
    require(stream.read(6) == b"PE\0\0\x64\x86", f"{name}: not x64 PE")


def pe_x64(path):
    with path.open("rb") as stream:
        check_pe_header(stream, path.name, path.stat().st_size)


def validate_report(report, head, version, editor_version):
    require(isinstance(head, str) and HEAD.fullmatch(head), "invalid expected head")
    require(isinstance(version, str) and VERSION.fullmatch(version), "invalid expected QA version")
    require(isinstance(editor_version, str) and bool(editor_version.strip()), "missing expected Unity version")
    require(isinstance(report, dict), "missing build report")
    expected = dict(result="Succeeded", head=head, version=version,
                    unityVersion=editor_version, scene=SCENE, target="StandaloneWindows64",
                    company="NeonVoidQA", product="NeonVoid-QA")
    for key, value in expected.items():
        require(report.get(key) == value, f"build report {key} mismatch")
    require(type(report.get("errors")) is int and report["errors"] == 0, "build errors")
    require(type(report.get("warnings")) is int and report["warnings"] >= 0, "invalid warning count")
    require(report.get("sandboxOnly") is True, "QA sandbox policy not recorded")


def validate_player(player, report, head, version, editor_version):
    validate_report(report, head, version, editor_version)
    for name in REQUIRED_PLAYER:
        path = player / name
        require(path.is_file() and path.stat().st_size > 0, f"missing/empty player file: {name}")
    pe_x64(player / EXE)
    pe_x64(player / "UnityPlayer.dll")


def export_source(root, head, staging):
    # Git archive avoids local caches, dirty/untracked assets, personal files and Python legacy.
    archive = staging / "source.zip"
    subprocess.run(["git", "-C", str(root), "archive", "--format=zip",
                    "--output", str(archive), head, "unity", "third_party/manifest.csv",
                    "docs/RELEASE_GATES.md"], check=True)
    with zipfile.ZipFile(archive) as source:
        for item in source.infolist():
            name = PurePosixPath(item.filename)
            require(not name.is_absolute() and ".." not in name.parts and
                    "\\" not in item.filename and ":" not in item.filename and
                    not stat.S_ISLNK(item.external_attr >> 16), "unsafe source archive member")
        source.extractall(staging)
    archive.unlink()


def player_files(player):
    files = []
    for path in sorted(player.rglob("*")):
        require(not path.is_symlink(), f"symlink in player: {path}")
        if path.is_file():
            files.append(path)
    return files


def windows_path(name):
    """Canonical Windows-relative member; reject ambiguous extraction paths."""
    require(isinstance(name, str) and bool(name), "empty member path")
    parts = name.split("/")
    for part in parts:
        require(part not in ("", ".", "..") and not part.endswith((" ", ".")) and
                not any(ord(ch) < 32 or ch in '<>:"\\|?*' for ch in part) and
                part.split(".", 1)[0].rstrip(" ").upper() not in RESERVED_WINDOWS,
                f"unsafe Windows member: {name!r}")
    return "/".join(part.casefold() for part in parts)


def checked_members(archive):
    members, folded = {}, {}
    for info in archive.infolist():
        name = info.filename
        key = windows_path(name)
        mode = info.external_attr >> 16
        require(not info.is_dir() and (stat.S_IFMT(mode) in (0, stat.S_IFREG)) and
                not (info.flag_bits & 1), f"non-regular/encrypted ZIP member: {name}")
        require(key not in folded, f"duplicate or case-colliding member: {name}")
        folded[key] = name
        members[name] = info
    for key in folded:
        parts = key.split("/")
        require(all("/".join(parts[:i]) not in folded for i in range(1, len(parts))),
                f"file/directory collision: {folded[key]}")
    return members


def read_json_member(archive, info):
    require(0 < info.file_size <= MAX_JSON_BYTES, f"invalid metadata size: {info.filename}")
    def unique_keys(pairs):
        result = {}
        for key, value in pairs:
            require(key not in result, f"duplicate JSON key: {key}")
            result[key] = value
        return result
    return json.loads(archive.read(info).decode("utf-8"), object_pairs_hook=unique_keys)


def verify_archive(path, head, version, editor_version, expected_sha=None):
    """Verify without extracting or running anything. Not a signature or malware scan."""
    actual_sha = digest(path)
    if expected_sha is not None:
        require(isinstance(expected_sha, str) and SHA256.fullmatch(expected_sha) and
                actual_sha == expected_sha, "archive SHA-256 mismatch")
    with zipfile.ZipFile(path) as archive:
        members = checked_members(archive)
        for name in (*REQUIRED_PLAYER, *REQUIRED_METADATA, MANIFEST):
            require(name in members and members[name].file_size > 0, f"missing/empty ZIP member: {name}")
        manifest = read_json_member(archive, members[MANIFEST])
        require(isinstance(manifest, dict) and manifest.get("scope") == "internal QA" and
                manifest.get("head") == head and manifest.get("version") == version,
                "manifest identity mismatch")
        report = read_json_member(archive, members["BUILD_REPORT.json"])
        validate_report(report, head, version, editor_version)
        records = manifest.get("files")
        require(isinstance(records, list), "invalid manifest files")
        seen = set()
        for record in records:
            require(isinstance(record, dict), "invalid manifest record")
            name = record.get("path")
            windows_path(name)
            require(name != MANIFEST and name not in seen and name in members,
                    f"unexpected or duplicate manifest member: {name}")
            seen.add(name)
            info = members[name]
            size = record.get("size")
            checksum = record.get("sha256")
            require(type(size) is int and size >= 0 and size == info.file_size,
                    f"manifest size mismatch: {name}")
            require(isinstance(checksum, str) and SHA256.fullmatch(checksum),
                    f"invalid manifest SHA-256: {name}")
            sha = hashlib.sha256()
            count = 0
            with archive.open(info) as stream:
                for chunk in iter(lambda: stream.read(1024 * 1024), b""):
                    sha.update(chunk)
                    count += len(chunk)
            require(count == size and sha.hexdigest() == checksum,
                    f"manifest payload mismatch: {name}")
        require(seen == set(members) - {MANIFEST}, "unlisted ZIP members")
        for name in (EXE, "UnityPlayer.dll"):
            with archive.open(members[name]) as stream:
                check_pe_header(stream, name, members[name].file_size)
    return actual_sha


def package(player, archive, report, manifest, gates):
    require(not archive.exists(), "archive exists")
    validate_player(player, report, report["head"], report["version"], report["unityVersion"])
    require(not (player / MANIFEST).exists(), "manifest already exists")
    # No user files or raw Editor logs in distributable payload. Inventory is not license clearance.
    shutil.copyfile(manifest, player / "THIRD_PARTY_INVENTORY.csv")
    shutil.copyfile(gates, player / "RELEASE_GATES.md")
    (player / "QA_README.txt").write_text(
        "INTERNAL QA ONLY. Not approved for public release.\n"
        "Extract the entire ZIP before running NeonVoid-QA.exe.\n"
        "Separate NeonVoidQA/NeonVoid-QA Unity identity; sandbox saves only.\n"
        "No migration, license activation, signing or actual Windows play verification.\n"
        "Third-party inventory still requires redistribution review.\n", encoding="utf-8")
    json_write(player / "BUILD_REPORT.json", report)
    records = [{"path": p.relative_to(player).as_posix(), "size": p.stat().st_size,
                "sha256": digest(p)} for p in player_files(player)]
    json_write(player / "BUILD_MANIFEST.json", {"scope": "internal QA", "head": report["head"],
               "version": report["version"], "files": records})
    temporary = archive.with_suffix(".partial")
    try:
        with zipfile.ZipFile(temporary, "x", compression=zipfile.ZIP_DEFLATED,
                             compresslevel=6, allowZip64=True) as out:
            for path in player_files(player):
                # Stable path order and ZIP metadata, not a promise of bit-identical Unity output.
                info = zipfile.ZipInfo(path.relative_to(player).as_posix())
                info.compress_type = zipfile.ZIP_DEFLATED
                info.external_attr = 0o100644 << 16
                with path.open("rb") as src, out.open(info, "w", force_zip64=True) as dest:
                    shutil.copyfileobj(src, dest, length=1024 * 1024)
        sha = verify_archive(temporary, report["head"], report["version"], report["unityVersion"])
        temporary.replace(archive)
    finally:
        if temporary.exists():
            temporary.unlink()
    return sha


def run(root, editor, version, evidence_dir=None):
    require(VERSION.fullmatch(version), "use a QA version such as 0.0.0-qa or 0.0.0-qa.1")
    head = git(root, "rev-parse", "HEAD")
    require(HEAD.fullmatch(head), "invalid Git HEAD")
    require(not git(root, "status", "--porcelain", "--untracked-files=all"), "use a clean checkout")
    parent = root / "unity/Builds/WindowsQA" / head
    parent.mkdir(parents=True, exist_ok=True)
    if evidence_dir is None:
        directory = Path(tempfile.mkdtemp(prefix="build-", dir=parent))
    else:
        directory = Path(evidence_dir).resolve()
        directory.mkdir(parents=True, exist_ok=False)
    evidence = {"head": head, "version": version, "status": "failed", "scope": "internal QA only"}
    print(f"Build evidence: {directory}", flush=True)
    try:
        # Avoid long Unity/Mono import and player paths beneath nested evidence folders.
        with tempfile.TemporaryDirectory(prefix="nvqa-") as source:
            staging = Path(source)
            export_source(root, head, staging)
            project = staging / "unity"
            (project / ".neonvoid-qa-stage").write_text(head, encoding="utf-8")
            editor_version = (project / "ProjectSettings/ProjectVersion.txt").read_text(
                encoding="utf-8").splitlines()[0].split(":", 1)[1].strip()
            player = staging / "player"
            player.mkdir()
            native = directory / "build-report.json"
            env = dict(os.environ, NV_QA_PROJECT=str(project), NV_QA_EXE=str(player / EXE),
                       NV_QA_REPORT=str(native), NV_QA_VERSION=version, NV_QA_HEAD=head)
            result = subprocess.run([str(editor), "-batchmode", "-quit",
                "-projectPath", str(project), "-buildTarget", "Win64",
                "-executeMethod", METHOD, "-logFile", str(directory / "unity.log")],
                cwd=staging, env=env, timeout=7200)
            evidence["exit_code"] = result.returncode
            require(result.returncode == 0, f"Unity exited {result.returncode}")
            report = json.loads(native.read_text(encoding="utf-8-sig"))
            validate_player(player, report, head, version, editor_version)
            require(git(root, "rev-parse", "HEAD") == head and
                    not git(root, "status", "--porcelain", "--untracked-files=all"),
                    "original checkout changed during build")
            archive = directory / f"NeonVoid-{version}-win-x64-{head[:12]}.zip"
            sha = package(player, archive, report, staging / "third_party/manifest.csv",
                          staging / "docs/RELEASE_GATES.md")
            shutil.move(str(player), str(directory / "player"))
            (directory / (archive.name + ".sha256")).write_text(
                f"{sha}  {archive.name}\n", encoding="ascii")
            evidence.update(archive=archive.name, archive_sha256=sha,
                            report_sha256=digest(native), warnings=report["warnings"])
        evidence["status"] = "passed"
    except Exception as exc:
        evidence["error"] = f"{type(exc).__name__}: {exc}"
        print(evidence["error"], file=sys.stderr)
    finally:
        evidence["finished_utc"] = datetime.datetime.now(datetime.timezone.utc).isoformat()
        json_write(directory / "summary.json", evidence)
    return evidence["status"] == "passed"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--editor", required=True, type=Path)
    parser.add_argument("--version", default="0.0.0-qa")
    args = parser.parse_args()
    try:
        require(os.name == "nt", "run on a licensed Windows Unity installation")
        editor = args.editor.resolve(strict=True)
        require(editor.is_file(), "editor executable missing")
        return 0 if run(ROOT, editor, args.version) else 1
    except (OSError, ValueError, subprocess.CalledProcessError) as exc:
        parser.exit(1, f"Windows QA build blocked: {exc}\n")


if __name__ == "__main__":
    sys.exit(main())
