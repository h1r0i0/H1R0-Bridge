"""Fail-closed optimization ledger; validates evidence structure, not authenticity.
Budgets below are proposed Bridge acceptance targets, not measured results.
All values are maxima; units and scenarios are defined in PERFORMANCE.md.
"""
import hashlib
import math
from pathlib import Path
from full_acceptance import SHA, ENV

BUDGETS = {
    'idle.cpu_pct': 0.5, 'idle.ram_mib': 120,
    'idle.vram_mib': 32, 'idle.gpu_pct': 1,
    'idle.network_kib_min': 16, 'idle.disk_kib_min': 64,
    'startup.ready_ms': 3000, 'ui.input_p95_ms': 100,
    'ui.frame_p95_ms': 25, 'active.ram_mib': 250,
    'active.gpu_pct': 20, 'active.vram_mib': 256,
    'active.cpu_pct': 15, 'active.disk_mib_min': 60,
    'remote.rtt_p95_ms': 250, 'remote.stream_mbps': 12,
    'gaming.cpu_pct': 0.2, 'gaming.fps_loss_pct': 2,
    'gaming.low1_loss_pct': 3, 'gaming.captured_frames': 0,
    'gaming.injected_events': 0, 'soak.ram_growth_mib': 20,
    'soak.handle_growth': 20, 'soak.unexpected_exits': 0,
}

def performance_failures(data, root):
    p = data.get('performance_acceptance')
    if not isinstance(p, dict): return ['Optimization policy missing', 'Optimization: 0/10']
    full = data.get('full_acceptance')
    sha = p.get('build_sha256')
    root = Path(root).resolve()
    def evidence(path, digest):
        if not isinstance(path, str) or not isinstance(digest, str) or not SHA.fullmatch(digest): return False
        try:
            f = (root / path).resolve()
            if root not in f.parents or not f.is_file(): return False
            with f.open('rb') as stream: return hashlib.file_digest(stream, 'sha256').hexdigest() == digest
        except (OSError, ValueError, RuntimeError): return False
    if not isinstance(full,dict) or not isinstance(sha,str) or not SHA.fullmatch(sha) or sha != full.get('build_sha256') or not evidence(full.get('build_path'),sha):
        return ['Optimization must use the same verified final build artifact', 'Optimization: 0/10']
    if p.get('budgets') != BUDGETS or p.get('budgets_approved') is not True:
        return ['Optimization budgets missing, changed or not approved', 'Optimization: 0/10']
    events = p.get('events')
    if not isinstance(events,list): return ['Optimization ledger missing','Optimization: 0/10']
    errors=[]; seen=set(); reports=set(); issues=set(); opened=set(); streak=0
    for e in events:
        if not isinstance(e,dict): errors.append('Malformed optimization event'); streak=0; continue
        ident=e.get('id'); digest=e.get('evidence_sha256'); kind=e.get('kind')
        if not isinstance(ident,str) or not ident or ident in seen or not isinstance(digest,str) or digest in reports or not evidence(e.get('evidence'),digest):
            errors.append('Missing or duplicated optimization event evidence'); streak=0; continue
        seen.add(ident); reports.add(digest)
        if kind in ('defect','resolved'):
            issue=e.get('defect_id'); streak=0
            if not isinstance(issue,str) or not issue or (kind=='defect' and issue in issues) or (kind=='resolved' and issue not in opened):
                errors.append('Invalid optimization defect record'); continue
            if kind=='defect': issues.add(issue); opened.add(issue)
            else: opened.remove(issue)
        elif kind=='cycle':
            m=e.get('measurements'); env=e.get('environments')
            if (e.get('build_sha256')!=sha or e.get('result')!='pass' or opened or not isinstance(env,list) or not all(isinstance(v,str) for v in env) or not ENV.issubset(set(env)) or not isinstance(m,dict) or set(m)!=set(BUDGETS)):
                streak=0; continue
            def valid(v, limit):
                return type(v) in (float,int) and math.isfinite(v) and 0<=v<=limit
            if any(not valid(m[k],limit) for k,limit in BUDGETS.items()): streak=0; continue
            streak+=1
        else: errors.append('Unknown optimization event'); streak=0
    if opened: errors.append('Open optimization defects: '+', '.join(sorted(opened)))
    if streak<10: errors.append(f'Optimization: {streak}/10')
    return errors
