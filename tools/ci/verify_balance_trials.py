"""Validate controlled combat exports and write a comparison CSV (not gameplay QA)."""
import argparse
import csv
import io
import json
import math
from pathlib import Path
import sys
import xml.etree.ElementTree as ET

from verify_unity_results import verify

EXPORT_TEST = "NeonVoid.Tests.PlayModeTests.CombatBalanceTrialTests.ExportControlledCombatTrials"
SCENARIOS = {
    "baseline": set(),
    "passives": {"G06", "G04"},
    "chain_explosion": {"G10", "G17", "R06"},
    "skills_barrier": {"G07", "G14", "G10"},
    "conversion_pair": {"L01", "L02", "R06"},
    "finite_target": {"G06", "G10"},
    "max_chain_shield": {"G10", "G17", "G12", "G06", "G07", "G05"},
    "all_max": {f"G{i:02}" for i in range(1, 18)}
               | {f"R{i:02}" for i in range(1, 8)}
               | {f"L{i:02}" for i in range(1, 4)},
}
EXTREME = {"max_chain_shield", "all_max"}
SKILLS = EXTREME | {"skills_barrier", "finite_target"}
COUNTS = (
    "requestedFrames actualTicks configuredAttackInterval minimumObservedInterval "
    "minShotEventGap maxShotEventGap shotEvents landedReports projectileReports "
    "skillOriginReports otherReports criticalReports enemyDamageEvents kills "
    "castAttempts successfulCasts cooldownRefusals manaRefusals otherRefusals "
    "blockedByCooldown blockedByCycleOrLimit ownedCards peakShieldLayers"
).split()
NUMBERS = (
    "enemyHealthRemoved reportedHealthRemoved projectileReportedDamage skillOriginReportedDamage "
    "playerHealthRemoved enemyOutcomeHealingRequested manaSpent initialMana finalMana minimumMana "
    "initialHealth finalHealth peakShield primaryInitialHealth nominalBasicHit nominalBasicDps "
    "observedDamagePerSecond"
).split()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def integer(value, key, minimum=0):
    require(type(value) is int and value >= minimum, f"{key}: invalid integer")
    return value


def number(value, key):
    require(type(value) in (int, float) and math.isfinite(value) and value >= 0,
            f"{key}: invalid nonnegative finite number")
    return value


def near(a, b):
    return math.isclose(a, b, rel_tol=1e-5, abs_tol=0.01)


def read_report(path, name):
    data = json.loads(path.read_text(encoding="utf-8-sig"))
    require(isinstance(data, dict), "expected JSON object")
    require(data["schema"] == 2 and type(data["schema"]) is int, "expected schema 2")
    require(data["scenario"] == name, "scenario does not match filename")
    require(isinstance(data["unityVersion"], str) and data["unityVersion"].strip(),
            "missing Unity version")
    require(data["extremeFixture"] is (name in EXTREME), "wrong fixture type")
    for key in COUNTS:
        integer(data[key], key)
    for key in NUMBERS:
        number(data[key], key)
    require(data["requestedFrames"] == 1800 and abs(data["actualTicks"] - 1800) <= 1,
            "expected full 1800-frame trial (one boundary tick tolerance)")
    interval = data["configuredAttackInterval"]
    require(1 <= data["minimumObservedInterval"] <= interval <= 600, "invalid attack interval")
    require(data["shotEvents"] > 1 and data["enemyHealthRemoved"] > 0, "no meaningful combat")
    require(data["minShotEventGap"] <= data["maxShotEventGap"] <= data["actualTicks"],
            "invalid shot event gaps")
    require(data["landedReports"] == sum(data[k] for k in
            ("projectileReports", "skillOriginReports", "otherReports")), "hit counts disagree")
    require(data["criticalReports"] <= data["landedReports"], "critical count exceeds hits")
    require(data["enemyDamageEvents"] >= data["landedReports"] > 0,
            "landed hits exceed damage events or are absent")
    require(data["reportedHealthRemoved"] > 0, "no credited damage")
    require(data["kills"] <= data["enemyDamageEvents"], "kills exceed damage events")
    require(data["primaryInitialHealth"] == (120 if name == "finite_target" else 100000),
            "wrong primary target fixture health")
    require(data["initialHealth"] > 0 and data["initialMana"] > 0,
            "missing starting player resources")
    # Every stationary target has finite health and no regeneration in this fixture.
    # Keep a small tolerance for float arithmetic, not an arbitrary DPS threshold.
    total_target_health = data["primaryInitialHealth"] + 200000
    require(data["enemyHealthRemoved"] <= total_target_health or
            near(data["enemyHealthRemoved"], total_target_health), "damage exceeds fixture target health")
    gaps = data["shotEvents"] - 1
    require(gaps * data["minShotEventGap"] <= data["actualTicks"],
            "shot count impossible for elapsed ticks and minimum gap")
    require(data["reportedHealthRemoved"] <= data["enemyHealthRemoved"] or
            near(data["reportedHealthRemoved"], data["enemyHealthRemoved"]), "hit damage exceeds outcome damage")
    partial = data["projectileReportedDamage"] + data["skillOriginReportedDamage"]
    require(partial <= data["reportedHealthRemoved"] or near(partial, data["reportedHealthRemoved"]),
            "origin damage exceeds hit damage")
    require(near(data["observedDamagePerSecond"], data["enemyHealthRemoved"] * 60 / data["actualTicks"]),
            "DPS does not match damage and elapsed ticks")
    require(near(data["nominalBasicDps"], data["nominalBasicHit"] * 60 / interval),
            "nominal DPS does not match configured interval")
    require(data["castAttempts"] == sum(data[k] for k in
            ("successfulCasts", "cooldownRefusals", "manaRefusals", "otherRefusals")),
            "cast counts disagree")
    require(data["minimumMana"] <= min(data["initialMana"], data["finalMana"]), "invalid mana minimum")
    if name in SKILLS:
        require(data["castAttempts"] == 180 and data["successfulCasts"] > 0
                and data["manaSpent"] > 0, "missing skill workload")
    else:
        require(data["castAttempts"] == 0 and data["manaSpent"] == 0, "unexpected skill workload")
    require(data["kills"] <= 3, "more kills than stationary targets")
    for key in ("firstKillTick", "primaryKillTick"):
        value = integer(data[key], key, -1)
        require(value <= data["actualTicks"], f"{key}: outside trial")
    require((data["kills"] == 0) == (data["firstKillTick"] == -1), "kill counts disagree")
    require(data["primaryKillTick"] == -1 or
            0 <= data["firstKillTick"] <= data["primaryKillTick"], "primary kill precedes first kill")
    cards = data["grantedCards"]
    require(isinstance(cards, list) and len(cards) == len(SCENARIOS[name])
            and set(cards) == SCENARIOS[name], "wrong card set")
    require(data["ownedCards"] == len(cards), "unexpected ownership count")
    procs = data["procs"]
    require(isinstance(procs, list) and len(procs) == len(cards), "wrong proc list length")
    seen = set()
    for proc in procs:
        key = proc["id"]
        require(key in cards and key not in seen, "unknown or duplicate proc card")
        seen.add(key)
        integer(proc["effectId"], "effectId")
        integer(proc["resolved"], "resolved")
        require(integer(proc["level"], "level", 1) == (3 if name in EXTREME else 1),
                "wrong current draft card level")
    if name == "baseline":
        require(data["minShotEventGap"] == interval == data["maxShotEventGap"], "baseline cadence mismatch")
        require(data["projectileReports"] > 0 and
                near(data["enemyHealthRemoved"], data["reportedHealthRemoved"]), "baseline damage mismatch")
        require(data["landedReports"] == data["projectileReports"] and
                data["projectileReports"] <= data["shotEvents"] and
                near(data["projectileReportedDamage"], data["reportedHealthRemoved"]),
                "baseline hit origin or count mismatch")
        require(near(data["nominalBasicHit"] * data["projectileReports"],
                     data["projectileReportedDamage"]), "baseline nominal hit mismatch")
    if name == "max_chain_shield":
        require(data["minShotEventGap"] >= data["minimumObservedInterval"], "capped cadence mismatch")
        require(data["blockedByCooldown"] > 0 and data["peakShieldLayers"] > 0
                and data["enemyOutcomeHealingRequested"] > 0, "missing stress observations")
        for proc in procs:
            if proc["id"] in {"G10", "G17"}:
                require(proc["resolved"] > 0, "missing chain/explosion resolution")
    return data


def validate(directory, native_report, expected_version):
    verify(native_report)
    root = ET.parse(native_report).getroot()
    matches = [case for case in root.iter("test-case") if case.get("fullname") == EXPORT_TEST]
    require(len(matches) == 1 and matches[0].get("result") == "Passed",
            "the opt-in export test must actually pass, not be skipped")
    expected = {f"trial-{name}.json" for name in SCENARIOS}
    require({p.name for p in directory.glob("trial-*.json")} == expected, "missing or unexpected trial files")
    reports = []
    for name in SCENARIOS:
        try:
            report = read_report(directory / f"trial-{name}.json", name)
            require(report["unityVersion"] == expected_version, "Unity version mismatch")
        except (OSError, ValueError, TypeError, KeyError, OverflowError) as exc:
            raise ValueError(f"{name}: {exc}") from exc
        reports.append(report)
    return reports


def comparison_rows(reports, stream):
    fields = ["scenario", "extremeFixture", "ownedCards", "actualTicks", "shotEvents",
              "configuredAttackInterval", "minShotEventGap", "maxShotEventGap",
              "nominalBasicDps", "observedDamagePerSecond", "enemyHealthRemoved", "kills",
              "primaryKillTick", "successfulCasts", "manaSpent", "minimumMana",
              "enemyOutcomeHealingRequested", "peakShield", "peakShieldLayers",
              "blockedByCooldown", "blockedByCycleOrLimit"]
    writer = csv.DictWriter(stream, fieldnames=fields, extrasaction="ignore")
    writer.writeheader()
    writer.writerows(reports)


def write_comparison(reports, output):
    with output.open("w", encoding="utf-8", newline="") as stream:
        comparison_rows(reports, stream)


def verify_comparison(reports, path):
    """Recreate the comparison from validated JSON, rather than trust its hash alone."""
    expected = io.StringIO(newline="")
    comparison_rows(reports, expected)
    expected.seek(0)
    with path.open("r", encoding="utf-8", newline="") as stream:
        require(list(csv.reader(stream, strict=True)) == list(csv.reader(expected)),
                "comparison CSV disagrees with validated trial JSON")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--native-report", required=True, type=Path)
    parser.add_argument("--unity-version", required=True)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    try:
        # Never leave a prior successful CSV at the requested output after a failed run.
        require(not args.output.exists(), "output already exists; choose a fresh path")
        reports = validate(args.directory, args.native_report, args.unity_version)
        write_comparison(reports, args.output)
    except (OSError, ET.ParseError, ValueError, KeyError, TypeError, OverflowError) as exc:
        parser.exit(1, f"Balance trial evidence rejected: {exc}\n")
    print(f"Validated {len(reports)} controlled trials; comparison: {args.output}")
    print("Internal consistency only; not proof of provenance, gameplay balance or full Unity QA.")


if __name__ == "__main__":
    main()
