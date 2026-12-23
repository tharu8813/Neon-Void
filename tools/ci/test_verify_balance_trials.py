"""Synthetic fixtures test the analyzer, never substitute for actual Unity evidence."""
import copy
import json
from pathlib import Path
import tempfile
import unittest

from verify_balance_trials import (COUNTS, NUMBERS, EXPORT_TEST, EXTREME, SKILLS,
                                   SCENARIOS, validate, write_comparison)


def fixture(name):
    data = dict.fromkeys(COUNTS + NUMBERS, 0)
    cards = sorted(SCENARIOS[name])
    data.update(schema=2, scenario=name, unityVersion="6000.3.24f1",
                extremeFixture=name in EXTREME, requestedFrames=1800, actualTicks=1800,
                configuredAttackInterval=30, minimumObservedInterval=30,
                minShotEventGap=30, maxShotEventGap=30, shotEvents=60,
                enemyHealthRemoved=300, reportedHealthRemoved=300,
                landedReports=60, projectileReports=60, projectileReportedDamage=300,
                enemyDamageEvents=60, initialHealth=1000, finalHealth=1000,
                initialMana=100, finalMana=100, minimumMana=100,
                primaryInitialHealth=120 if name == "finite_target" else 100000,
                observedDamagePerSecond=10, nominalBasicHit=5, nominalBasicDps=10,
                firstKillTick=-1, primaryKillTick=-1, ownedCards=len(cards),
                grantedCards=cards, procs=[dict(id=c, effectId=i, level=3 if name in EXTREME else 1,
                                               resolved=1) for i, c in enumerate(cards)])
    if name in SKILLS:
        data.update(castAttempts=180, successfulCasts=1, cooldownRefusals=179, manaSpent=25)
    if name == "max_chain_shield":
        data.update(blockedByCooldown=1, peakShieldLayers=1, enemyOutcomeHealingRequested=1)
    return data


class BalanceValidationTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.directory = Path(self.tmp.name)
        self.native = self.directory / "results.xml"
        self.native.write_text(
            f'<test-run result="Passed" total="1" passed="1" failed="0" skipped="0" inconclusive="0">'
            f'<test-case fullname="{EXPORT_TEST}" result="Passed"/></test-run>', encoding="utf-8")
        for name in SCENARIOS:
            self.put(name, fixture(name))

    def put(self, name, data):
        (self.directory / f"trial-{name}.json").write_text(json.dumps(data), encoding="utf-8")

    def check(self):
        return validate(self.directory, self.native, "6000.3.24f1")

    def test_complete_set_and_csv(self):
        reports = self.check()
        self.assertEqual(len(reports), 8)
        output = self.directory / "comparison.csv"
        write_comparison(reports, output)
        self.assertEqual(len(output.read_text().splitlines()), 9)

    def test_missing_or_extra_trial(self):
        (self.directory / "trial-baseline.json").unlink()
        with self.assertRaisesRegex(ValueError, "missing or unexpected"):
            self.check()
        self.put("baseline", fixture("baseline"))
        self.put("unexpected", fixture("baseline"))
        with self.assertRaisesRegex(ValueError, "missing or unexpected"):
            self.check()

    def test_skipped_export_is_not_evidence(self):
        self.native.write_text(
            f'<test-run result="Passed" total="2" passed="1" failed="0" skipped="1" inconclusive="0">'
            f'<test-case fullname="Other" result="Passed"/>'
            f'<test-case fullname="{EXPORT_TEST}" result="Skipped"/></test-run>', encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "actually pass"):
            self.check()

    def test_invalid_fields_fail_closed(self):
        for key, value in (("schema", 1), ("actualTicks", 1), ("enemyHealthRemoved", float("nan")),
                           ("shotEvents", True), ("observedDamagePerSecond", 99),
                           ("minShotEventGap", 29), ("landedReports", 61),
                           ("unityVersion", "wrong"), ("scenario", "passives")):
            with self.subTest(key=key):
                data = fixture("baseline")
                data[key] = value
                self.put("baseline", data)
                with self.assertRaises(ValueError):
                    self.check()
        self.put("baseline", fixture("baseline"))

    def test_wrong_cards_and_level_rejected(self):
        original = fixture("all_max")
        for change in ("duplicate", "level"):
            data = copy.deepcopy(original)
            if change == "duplicate":
                data["grantedCards"][0] = data["grantedCards"][1]
            else:
                data["procs"][0]["level"] = 1
            self.put("all_max", data)
            with self.assertRaises(ValueError):
                self.check()

    def test_impossible_event_counts_and_fixture_resources_rejected(self):
        for key, value, message in (
                ("enemyDamageEvents", 59, "landed hits exceed"),
                ("primaryInitialHealth", 120, "wrong primary target"),
                ("initialHealth", 0, "missing starting"),
                ("initialMana", 0, "missing starting"),
                ("shotEvents", 100, "shot count impossible")):
            with self.subTest(key=key):
                data = fixture("baseline")
                data[key] = value
                self.put("baseline", data)
                with self.assertRaisesRegex(ValueError, message):
                    self.check()

    def test_damage_cannot_exceed_stationary_target_health(self):
        data = fixture("finite_target")
        data["enemyHealthRemoved"] = 200130
        data["observedDamagePerSecond"] = data["enemyHealthRemoved"] / 30
        self.put("finite_target", data)
        with self.assertRaisesRegex(ValueError, "damage exceeds fixture target health"):
            self.check()

    def test_baseline_requires_consistent_projectile_only_hits_and_nominal_damage(self):
        for change, message in (
                ({"projectileReports": 59, "otherReports": 1}, "baseline hit origin"),
                ({"shotEvents": 59}, "baseline hit origin"),
                ({"nominalBasicHit": 6, "nominalBasicDps": 12}, "baseline nominal hit")):
            with self.subTest(change=change):
                data = fixture("baseline")
                data.update(change)
                self.put("baseline", data)
                with self.assertRaisesRegex(ValueError, message):
                    self.check()

    def test_no_stress_resolution_rejected(self):
        data = fixture("max_chain_shield")
        data["blockedByCooldown"] = 0
        self.put("max_chain_shield", data)
        with self.assertRaisesRegex(ValueError, "stress observations"):
            self.check()

    def test_uncredited_damage_allowed_without_double_counting(self):
        data = fixture("all_max")
        data["enemyHealthRemoved"] = 600
        data["observedDamagePerSecond"] = 20
        self.put("all_max", data)
        self.assertEqual(len(self.check()), 8)
