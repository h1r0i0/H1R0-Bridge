"""Conservative milestone evidence checker. Does not verify truth of evidence by itself."""
import argparse
from full_acceptance import acceptance_failures
from performance_gate import performance_failures
from paired_gate import paired_failures
import json
from pathlib import Path
ROOT = Path(__file__).resolve().parents[1]
IDS = [f"0.{i}" for i in range(1,10)] + ["1.0"]

def check(data, target, root=ROOT):
    if target not in IDS:
        raise ValueError("Invalid target")
    milestones = data["milestones"]
    if [m["id"] for m in milestones] != IDS:
        raise ValueError("Milestones missing, duplicated or out of order")
    failures = []
    seen = set()
    for m in milestones[:IDS.index(target)+1]:
        if not m["criteria"]:
            raise ValueError("Empty criteria")
        for c in m["criteria"]:
            if c["id"] in seen:
                raise ValueError("Duplicate criterion")
            seen.add(c["id"])
            if c["state"] != "verified":
                failures.append((m["id"], c["id"], c["state"]))
                continue
            ev = c.get("evidence")
            p = (root / ev).resolve() if ev else root
            if root.resolve() not in p.parents or not p.is_file():
                failures.append((m["id"], c["id"], "missing evidence"))
    if target == "1.0":
        failures.extend(("1.0", "full-acceptance", e) for e in acceptance_failures(data, root))
        failures.extend(("1.0", "performance-acceptance", e) for e in performance_failures(data, root))
        failures.extend(("1.0", "paired-acceptance", e) for e in paired_failures(data, root))
    return failures

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--target", choices=IDS)
    args = parser.parse_args()
    data = json.loads((ROOT / "docs/RELEASE_GATE.json").read_text(encoding='utf-8'))
    target = args.target or data["target"]
    failures = check(data, target)
    for row in failures:
        print(*row, sep=" | ")
    print(f"Target {target}: {'NOT READY' if failures else 'EVIDENCE CHECK PASSED; REVIEW STILL REQUIRED'}")
    raise SystemExit(bool(failures))
