import tempfile
import unittest
from pathlib import Path
import xml.etree.ElementTree as ET

from verify_unity_results import verify


def report(results, *, result="Passed", **overrides):
    counts = {key: results.count(key.capitalize()) for key in
              ("passed", "failed", "skipped", "inconclusive")}
    counts.update(total=len(results))
    counts.update(overrides)
    root = ET.Element("test-run", result=result, **{k: str(v) for k, v in counts.items()})
    suite = ET.SubElement(root, "test-suite")
    for case in results:
        ET.SubElement(suite, "test-case", result=case)
    return ET.tostring(root)


class VerifyTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.path = Path(self.directory.name) / "results.xml"

    def check(self, data):
        self.path.write_bytes(data)
        return verify(self.path)

    def test_passed(self):
        self.assertEqual(self.check(report(["Passed", "Passed"]))["passed"], 2)

    def test_passed_with_skipped(self):
        self.assertEqual(self.check(report(["Passed", "Skipped"]))["skipped"], 1)

    def test_missing(self):
        with self.assertRaises(OSError):
            verify(self.path)

    def test_malformed(self):
        with self.assertRaises(ET.ParseError):
            self.check(b"<test-run")

    def test_rejects_false_green(self):
        for data in (report([]), report(["Skipped"]), report(["Passed", "Failed"]),
                     report(["Passed", "Inconclusive"]), report(["Passed"], result="Failed"),
                     report(["Passed"], total=2), report(["Skipped"], passed=1, skipped=0),
                     b"<testsuite/>", b'<test-run result="Passed"/>'):
            with self.subTest(data=data), self.assertRaises((ValueError, KeyError)):
                self.check(data)


if __name__ == "__main__":
    unittest.main()
