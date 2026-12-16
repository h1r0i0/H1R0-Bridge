"""Fail-closed acceptance ledger. Validates structure and hashes, not truth of reports."""
import hashlib
import re
from pathlib import Path

SHA = re.compile(r'[a-f0-9]{64}')
ENV = {'windows-physical', 'iphone-physical', 'chatgpt-plus-live'}


def acceptance_failures(data, root):
    errors = []
    policy = data.get('full_acceptance')
    if not isinstance(policy, dict):
        return ['Full acceptance policy missing']
    sha = policy.get('build_sha256')
    if not isinstance(sha, str) or not SHA.fullmatch(sha):
        return ['Final build SHA-256 missing', 'Full acceptance: 0/10']
    root = Path(root).resolve()

    def evidence(path, digest):
        if not isinstance(path, str) or not isinstance(digest, str) or not SHA.fullmatch(digest):
            return False
        try:
            p = (root / path).resolve()
            if root not in p.parents or not p.is_file():
                return False
            with p.open('rb') as f:
                return hashlib.file_digest(f, 'sha256').hexdigest() == digest
        except (OSError, ValueError, RuntimeError):
            return False

    if not evidence(policy.get('build_path'), sha):
        errors.append('Final build artifact missing or hash mismatch')
    inventory = policy.get('inventory')
    required = {c['id'] for m in data['milestones'] for c in m['criteria'] if c['id'] != 'ten-full-cycles'}
    if not isinstance(inventory, list) or not all(isinstance(x, str) and x for x in inventory) or not required.issubset(set(inventory)) or len(inventory) != len(set(inventory)):
        return errors + ['Acceptance inventory incomplete or duplicated']
    events = policy.get('events')
    if not isinstance(events, list):
        return errors + ['Chronological acceptance ledger missing']
    seen, reports, open_defects, defects = set(), set(), set(), set()
    streak = 0
    for event in events:
        if not isinstance(event, dict):
            errors.append('Invalid ledger entry'); streak = 0; continue
        ident = event.get('id')
        if not isinstance(ident, str) or not ident or ident in seen:
            errors.append('Duplicate or missing event identity'); streak = 0; continue
        seen.add(ident)
        kind = event.get('kind')
        digest = event.get('evidence_sha256')
        if not isinstance(digest, str) or digest in reports or not evidence(event.get('evidence'), digest):
            errors.append(f'{ident}: missing or repeated event evidence'); streak = 0; continue
        reports.add(digest)
        if kind == 'defect':
            defect = event.get('defect_id')
            streak = 0
            if not isinstance(defect, str) or not defect or defect in defects or not evidence(event.get('evidence'), event.get('evidence_sha256')):
                errors.append(f'{ident}: invalid defect record'); continue
            defects.add(defect); open_defects.add(defect)
        elif kind == 'resolved':
            defect = event.get('defect_id')
            if not isinstance(defect, str) or defect not in open_defects or not evidence(event.get('evidence'), event.get('evidence_sha256')):
                errors.append(f'{ident}: invalid resolution'); streak = 0; continue
            open_defects.remove(defect)
            streak = 0
        elif kind == 'cycle':
            digest = event.get('evidence_sha256')
            coverage = event.get('coverage')
            environments = event.get('environments')
            if (event.get('build_sha256') != sha or event.get('result') != 'pass' or open_defects
                or not isinstance(environments, list) or not all(isinstance(v, str) for v in environments)
                or not ENV.issubset(set(environments)) or not isinstance(coverage, dict)
                or set(coverage) != set(inventory) or any(v != 'pass' for v in coverage.values())):
                streak = 0
                continue
            streak += 1
        else:
            errors.append(f'{ident}: unknown event kind'); streak = 0
    if open_defects:
        errors.append('Open defects: ' + ', '.join(sorted(open_defects)))
    if streak < 10:
        errors.append(f'Full acceptance: {streak}/10')
    return errors
