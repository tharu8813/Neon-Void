"""Fail closed unless a native Unity NUnit3 report proves tests ran and passed."""
import argparse
from pathlib import Path
import xml.etree.ElementTree as ET


def verify(path):
    root = ET.parse(path).getroot()
    if root.tag != "test-run" or root.get("result") != "Passed":
        raise ValueError("expected a successful NUnit3 test-run")
    counts = {key: int(root.attrib[key]) for key in
              ("total", "passed", "failed", "skipped", "inconclusive")}
    if any(value < 0 for value in counts.values()):
        raise ValueError("negative test count")
    if counts["passed"] < 1 or counts["failed"] or counts["inconclusive"]:
        raise ValueError(f"tests did not pass: {counts}")
    if counts["total"] != sum(counts[k] for k in ("passed", "failed", "skipped", "inconclusive")):
        raise ValueError(f"inconsistent totals: {counts}")
    cases = list(root.iter("test-case"))
    actual = {key: 0 for key in ("Passed", "Failed", "Skipped", "Inconclusive")}
    for case in cases:
        result = case.get("result")
        if result not in actual:
            raise ValueError(f"unknown test-case result: {result!r}")
        actual[result] += 1
    if len(cases) != counts["total"] or any(actual[key.capitalize()] != counts[key] for key in
                                                ("passed", "failed", "skipped", "inconclusive")):
        raise ValueError("test-case results disagree with report totals")
    return counts


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path)
    args = parser.parse_args()
    try:
        counts = verify(args.report)
    except (OSError, ET.ParseError, KeyError, ValueError) as exc:
        parser.exit(1, f"Unity test evidence rejected: {exc}\n")
    print(f"Verified {args.report}: {counts['passed']} passed, {counts['skipped']} skipped, "
          f"{counts['total']} total")


if __name__ == "__main__":
    main()
