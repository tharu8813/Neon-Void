"""Independently inspect a Windows internal QA ZIP without extraction or execution."""
import argparse
from pathlib import Path
import sys
import zipfile

from build_windows_qa import verify_archive


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path)
    parser.add_argument("--head", required=True, help="Expected full reviewed commit SHA")
    parser.add_argument("--version", required=True)
    parser.add_argument("--unity-version", required=True)
    parser.add_argument("--sha256", required=True, help="Expected SHA-256 from separately retained build evidence")
    args = parser.parse_args()
    try:
        verify_archive(args.archive, args.head, args.version, args.unity_version, args.sha256)
    except (OSError, ValueError, RuntimeError, zipfile.BadZipFile, NotImplementedError) as exc:
        print(f"QA ZIP verification failed: {exc}", file=sys.stderr)
        return 1
    print("QA ZIP contents and expected digest verified; not a release approval or runtime test.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
