"""Build the assignment evidence from successful isolated test output."""

import argparse
from collections import Counter
import csv
from pathlib import Path
import re
import subprocess

from test_env import ROOT


PASS_LINE = re.compile(r"^((?:T\d{2}/)*T\d{2}) PASS — (.+)$")


def observations(inputs):
    found = {}
    for path in inputs:
        for line in path.read_text(encoding="utf-8-sig").splitlines():
            match = PASS_LINE.fullmatch(line.strip())
            if match:
                identifiers, result = match.groups()
                for identifier in identifiers.split("/"):
                    found[identifier] = result
    return found


def load_cases(path):
    with path.open(encoding="utf-8-sig", newline="") as handle:
        return list(csv.DictReader(handle))


def write_evidence(log, revision):
    cases_path = ROOT / "tests/test-cases.csv"
    cases = load_cases(cases_path)
    passed = observations([log])
    identifiers = [case["Test ID"] for case in cases]
    if len(identifiers) != 48 or len(set(identifiers)) != 48 or set(identifiers) != set(passed):
        raise ValueError(f"Incomplete suite. Missing {sorted(set(identifiers)-set(passed))}, "
                         f"unexpected {sorted(set(passed)-set(identifiers))}")
    content = log.read_text(encoding="utf-8-sig")
    if "all verified on isolated PostgreSQL" not in content:
        raise ValueError("The suite has no successful termination marker.")
    out = ROOT / "evidence/test-summary.txt"
    counts = Counter(case["Category"] for case in cases)
    lines = [
        "University Records System — isolated full-suite verification",
        f"Tested revision {revision}",
        "Command: python tests/run.py --suite all",
        "PostgreSQL 16 image pinned by digest; synthetic data; actual Chromium rendering.",
        "Result: 48 PASS, 0 FAIL, 0 NOT RUN.", "",
        "Category counts: " + ", ".join(f"{key} {value}" for key, value in sorted(counts.items())),
        "",
    ]
    for case in cases:
        identifier = case["Test ID"]
        case["Actual result"] = passed[identifier]
        case["Pass or fail status"] = "PASS"
        case["Evidence"] = f"evidence/test-summary.txt · {identifier} · {revision[:12]}"
        lines.append(f"{identifier} PASS — {passed[identifier]}")
    out.write_text("\n".join(lines) + "\n", encoding="utf-8")
    with cases_path.open("w", encoding="utf-8", newline="") as handle:
        writer = csv.DictWriter(handle, fieldnames=list(cases[0]), lineterminator="\n")
        writer.writeheader()
        writer.writerows(cases)
    print("Verified 48 distinct result IDs and wrote evidence/test-summary.txt.")


def write_checkpoint():
    schedule = load_cases(ROOT / "design/test-milestones.csv")
    initial = [row["Test ID"] for row in schedule if row["25-case checkpoint"] == "Yes"]
    files = [ROOT / f"evidence/phase-4.{suffix}.txt" for suffix in (
        "2-authentication", "3-authorization", "4-input-audit")]
    passed = observations(files)
    if len(initial) != 25 or not set(initial) <= set(passed):
        raise ValueError("The preliminary checkpoint is incomplete.")
    lines = ["Phase 4.5 — preliminary 25-case checkpoint", "Consolidated from the three isolated suite runs.", ""]
    lines += [f"{identifier} PASS — {passed[identifier]}" for identifier in initial]
    (ROOT / "evidence/phase-4.5-checkpoint.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print("Verified the preliminary 25-case checkpoint.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--log", type=Path)
    args = parser.parse_args()
    if args.log:
        revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
        write_evidence(args.log, revision)
    else:
        write_checkpoint()
