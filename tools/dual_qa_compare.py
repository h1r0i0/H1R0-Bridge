"""Compare two independent QA reports; structural checks only, never release certification."""
import hashlib
import json
import re
import sys
from pathlib import Path

SHA = re.compile(r"[0-9a-f]{64}")
def digest(value):
    return hashlib.sha256(json.dumps(value, sort_keys=True, separators=(",", ":"), ensure_ascii=False).encode()).hexdigest()

def reconcile(inventory, a, b):
    errors = []
    if not isinstance(inventory, list) or not inventory:
        return ["empty or invalid inventory"]
    expected = set()
    for item in inventory:
        if not isinstance(item, dict) or not all(isinstance(item.get(k), str) and item[k] for k in ("test_id", "environment_id")):
            return ["invalid inventory row"]
        key = (item["test_id"], item["environment_id"])
        if key in expected:
            return ["duplicate inventory row"]
        expected.add(key)
    expected_hash = digest(inventory)
    if not all(isinstance(r, dict) for r in (a,b)):
        return ["invalid report"]
    for field in ("build_sha256", "inventory_sha256"):
        values = [r.get(field) for r in (a,b)]
        if not all(isinstance(v,str) and SHA.fullmatch(v) for v in values) or values[0] != values[1]:
            errors.append(f"{field} mismatch or invalid")
    if a.get("inventory_sha256") != expected_hash:
        errors.append("inventory digest mismatch")
    if [a.get("tester"), b.get("tester")] != ["qa-independent-a", "qa-independent-b"]:
        errors.append("incorrect independent tester identities")
    if not all(isinstance(r.get("run_id"), str) and r["run_id"].strip() for r in (a,b)) or a.get("run_id") == b.get("run_id"):
        errors.append("independent run IDs required")
    if a.get("domain") not in ("functional", "performance") or a.get("domain") != b.get("domain"):
        errors.append("domain mismatch")
    evidence = set()
    maps = []
    for label, report in (("A",a),("B",b)):
        rows = report.get("results")
        found = {}
        if not isinstance(rows,list):
            errors.append(f"{label}: missing results")
            rows = []
        for row in rows:
            if not isinstance(row,dict) or not all(isinstance(row.get(k),str) and row[k] for k in ("test_id","environment_id")):
                errors.append(f"{label}: invalid result")
                continue
            key = row["test_id"],row["environment_id"]
            if key in found:
                errors.append(f"{label}: duplicate {key}")
            found[key] = row.get("result")
            if row.get("result") != "pass":
                errors.append(f"{label}: not passed {key}")
            ev = row.get("evidence_sha256")
            if not isinstance(ev,str) or not SHA.fullmatch(ev) or ev in evidence:
                errors.append(f"{label}: invalid or reused evidence {key}")
            else:
                evidence.add(ev)
        if set(found) != expected:
            errors.append(f"{label}: coverage mismatch")
        maps.append(found)
    for key in expected:
        if maps[0].get(key) != maps[1].get(key):
            errors.append(f"disagreement {key}")
    return errors

if __name__ == "__main__":
    if len(sys.argv)!=4:
        raise SystemExit("usage: dual_qa_compare.py inventory.json report_a.json report_b.json")
    data = [json.loads(Path(p).read_text(encoding="utf-8")) for p in sys.argv[1:]]
    errors = reconcile(*data)
    print(json.dumps({"structural_match": not errors,"errors":errors,"acceptance_certified":False},ensure_ascii=False,indent=2))
    raise SystemExit(bool(errors))
