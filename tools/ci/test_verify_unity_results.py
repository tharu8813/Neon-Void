import tempfile
import unittest
from pathlib import Path
import xml.etree.ElementTree as ET

from verify_unity_results import OPT_IN_PLAYMODE_TESTS, verify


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

    def test_native_ignored_root_with_opt_in_test(self):
        root = ET.fromstring(report(["Passed", "Skipped"], result="Skipped:Ignored"))
        suite = root.find("test-suite")
        suite.attrib.update(result="Skipped", label="Ignored")
        skipped = suite.findall("test-case")[1]
        skipped.attrib.update(fullname=sorted(OPT_IN_PLAYMODE_TESTS)[0], label="Ignored")
        self.assertEqual(self.check(ET.tostring(root))["passed"], 1)
        self.assertEqual(self.check(ET.tostring(root))["skipped"], 1)
        skipped.set("fullname", "UnexpectedIgnoredTest")
        with self.assertRaises(ValueError):
            self.check(ET.tostring(root))
        skipped.set("fullname", sorted(OPT_IN_PLAYMODE_TESTS)[0])
        ET.SubElement(suite, "failure")
        with self.assertRaises(ValueError):
            self.check(ET.tostring(root))

    def test_passed_root_cannot_hide_suite_or_setup_failure(self):
        for result in ("Failed", "Inconclusive"):
            root = ET.fromstring(report(["Passed"]))
            root.find("test-suite").set("result", result)
            with self.subTest(result=result), self.assertRaisesRegex(ValueError, "suite"):
                self.check(ET.tostring(root))
        root = ET.fromstring(report(["Passed"]))
        ET.SubElement(root.find("test-suite"), "failure")
        with self.assertRaisesRegex(ValueError, "failure"):
            self.check(ET.tostring(root))

    def test_missing(self):
        with self.assertRaises(OSError):
            verify(self.path)

    def test_malformed(self):
        with self.assertRaises(ET.ParseError):
            self.check(b"<test-run")

    def test_rejects_false_green(self):
        for data in (report([]), report(["Skipped"]), report(["Passed", "Failed"]),
                     report(["Skipped"], result="Skipped:Ignored"),
                     report(["Passed"], result="Skipped:Ignored"),
                     report(["Passed", "Inconclusive"]), report(["Passed"], result="Failed"),
                     report(["Passed"], total=2), report(["Skipped"], passed=1, skipped=0),
                     b"<testsuite/>", b'<test-run result="Passed"/>'):
            with self.subTest(data=data), self.assertRaises((ValueError, KeyError)):
                self.check(data)


if __name__ == "__main__":
    unittest.main()
