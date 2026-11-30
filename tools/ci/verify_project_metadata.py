"""Read-only structural checks for Unity projects. No Editor or license needed."""
import json
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[2]
GUID = re.compile(r"^guid:\s*([0-9a-f]{32})\s*$", re.MULTILINE)
REQUIRED_ASSEMBLIES = {
    "NeonVoid.Runtime", "NeonVoid.EditModeTests", "NeonVoid.PlayModeTests",
}


def inspect(project):
    failures = []
    assets = project / "Assets"
    if not assets.is_dir():
        return ["Missing Assets directory"]
    guids = {}
    assemblies = {}
    for path in sorted(assets.rglob("*")):
        if path.name.startswith("."):
            continue
        if path.suffix != ".meta":
            if not path.with_name(path.name + ".meta").is_file():
                failures.append(f"Missing meta: {path.relative_to(project)}")
            if path.suffix == ".asmdef" and path.is_file():
                try:
                    config = json.loads(path.read_text(encoding="utf-8-sig"))
                    name = config["name"]
                    if not isinstance(name, str) or not name:
                        raise ValueError("invalid assembly name")
                    if name in assemblies:
                        failures.append(f"Duplicate assembly: {name}")
                    assemblies[name] = config
                except (OSError, ValueError, KeyError, TypeError) as exc:
                    failures.append(f"Invalid asmdef {path.name}: {exc}")
            continue
        if not path.with_suffix("").exists():
            failures.append(f"Orphan meta: {path.relative_to(project)}")
        try:
            matches = GUID.findall(path.read_text(encoding="utf-8-sig"))
            if len(matches) != 1:
                raise ValueError("expected exactly one top-level GUID")
            guid = matches[0]
            if guid in guids:
                failures.append(f"Duplicate GUID: {path.name} and {guids[guid]}")
            guids[guid] = path.relative_to(project)
        except (OSError, ValueError) as exc:
            failures.append(f"Invalid meta {path.name}: {exc}")
    for name in sorted(REQUIRED_ASSEMBLIES - assemblies.keys()):
        failures.append(f"Missing assembly: {name}")
    for name, config in assemblies.items():
        refs = config.get("references", [])
        if not isinstance(refs, list) or any(not isinstance(ref, str) for ref in refs):
            failures.append(f"Invalid assembly references: {name}")
            continue
        for ref in refs:
            if ref.startswith("NeonVoid.") and ref not in assemblies:
                failures.append(f"Unresolved internal assembly: {name} -> {ref}")
    try:
        manifest = json.loads((project / "Packages/manifest.json").read_text(encoding="utf-8"))
        lock = json.loads((project / "Packages/packages-lock.json").read_text(encoding="utf-8"))
        direct, resolved = manifest["dependencies"], lock["dependencies"]
        if not isinstance(direct, dict) or not isinstance(resolved, dict):
            raise ValueError("dependencies must be objects")
        for name, version in direct.items():
            entry = resolved.get(name)
            if not isinstance(entry, dict) or entry.get("depth") != 0:
                failures.append(f"Missing direct package lock: {name}")
            elif isinstance(version, str) and re.fullmatch(r"\d+\.\d+\.\d+(?:[-+][\w.-]+)?", version):
                if entry.get("version") != version:
                    failures.append(f"Package version mismatch: {name}")
    except (OSError, ValueError, KeyError, TypeError) as exc:
        failures.append(f"Invalid package manifest/lock: {exc}")
    return failures


def main():
    failures = inspect(ROOT / "unity")
    for failure in failures:
        print(f"FAIL: {failure}", file=sys.stderr)
    if failures:
        return 1
    print("PASS: asset metadata, GUID uniqueness, assembly definitions and package lock.")
    print("No Unity Editor, C# compilation or runtime tests were executed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
