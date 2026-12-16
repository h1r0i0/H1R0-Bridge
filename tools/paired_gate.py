"""Mandatory paired QA evidence gate. Structural evidence checks, NOT proof of independence."""
import hashlib
import json
import math
from pathlib import Path
from dual_qa_compare import reconcile, digest
from full_acceptance import SHA, ENV
from performance_gate import BUDGETS

def paired_failures(data, root):
    root=Path(root).resolve()
    seen_hashes=set()
    seen_runs=set()
    errors=[]
    full=data.get('full_acceptance')
    if not isinstance(full,dict):
        return ['Paired functional: 0/10','Paired performance: 0/10']
    build=full.get('build_sha256')

    def load(ref, unique=True, parse=False):
        if not isinstance(ref,dict): raise ValueError('missing evidence reference')
        name,sha=ref.get('evidence'),ref.get('evidence_sha256')
        if not isinstance(name,str) or not isinstance(sha,str) or not SHA.fullmatch(sha):
            raise ValueError('invalid evidence reference')
        if unique:
            if sha in seen_hashes: raise ValueError('reused pair evidence')
            seen_hashes.add(sha)
        p=(root/name).resolve()
        if root not in p.parents or not p.is_file(): raise ValueError('evidence missing or outside root')
        with p.open('rb') as stream:
            if not parse:
                if hashlib.file_digest(stream,'sha256').hexdigest()!=sha: raise ValueError('evidence hash mismatch')
                return sha
            payload=stream.read(16*1024*1024+1)
        if len(payload)>16*1024*1024: raise ValueError('oversized JSON evidence')
        if hashlib.sha256(payload).hexdigest()!=sha: raise ValueError('evidence hash mismatch')
        return json.loads(payload.decode('utf-8'))

    def check_pair(event,inventory,domain):
        pair=event.get('pair')
        if not isinstance(pair,dict): raise ValueError('missing independent pair')
        reports,reviews=pair.get('reports'),pair.get('reviews')
        if not isinstance(reports,list) or len(reports)!=2 or not isinstance(reviews,list) or len(reviews)!=2:
            raise ValueError('two reports and two controller verdicts required')
        a,b=[load(r,parse=True) for r in reports]
        issues=reconcile(inventory,a,b)
        if issues: raise ValueError('report mismatch: '+issues[0])
        max_values={}
        for report in (a,b):
            if report.get('build_sha256')!=build or report.get('domain')!=domain or report.get('cycle_id')!=event.get('id'):
                raise ValueError('report belongs to a different build, domain or cycle')
            run=report['run_id']
            if run in seen_runs: raise ValueError('reused independent run')
            seen_runs.add(run)
            for row in report['results']:
                load(row)
                if domain=='performance':
                    key=row['test_id']; value=row.get('measurement')
                    if type(value) not in (int,float) or not math.isfinite(value) or not 0<=value<=BUDGETS[key]:
                        raise ValueError('individual performance measurement exceeds budget or is invalid')
                    max_values[key]=max(max_values.get(key,0),value)
        if domain=='performance' and event.get('measurements')!=max_values:
            raise ValueError('aggregate measurements do not match worst individual results')
        for index,ref in enumerate(reviews):
            verdict=load(ref,parse=True)
            expected={'controller':'qa-controller-'+('a' if index==0 else 'b'),
                'cycle_id':event['id'],'domain':domain,'build_sha256':build,
                'inventory_sha256':digest(inventory),
                'report_a_sha256':reports[0]['evidence_sha256'],
                'report_b_sha256':reports[1]['evidence_sha256'],'decision':'accepted'}
            if not isinstance(verdict,dict) or any(verdict.get(k)!=v for k,v in expected.items()):
                raise ValueError('controller verdict missing, rejected or not tied to both reports')

    for domain,key in (('functional','full_acceptance'),('performance','performance_acceptance')):
        label='Paired '+domain
        policy=data.get(key)
        streak=0; last='missing paired policy'
        if not isinstance(policy,dict) or not isinstance(build,str) or not SHA.fullmatch(build) or policy.get('build_sha256')!=build:
            errors.append(label+': 0/10 (missing final build)');continue
        inventory=policy.get('pair_inventory')
        required=full.get('inventory') if domain=='functional' else list(BUDGETS)
        if (not isinstance(required,list) or not required or not all(isinstance(v,str) and v for v in required)
            or not isinstance(inventory,list) or not inventory
            or any(not isinstance(row,dict) or not isinstance(row.get('test_id'),str) or not isinstance(row.get('environment_id'),str) for row in inventory)
            or set(row['test_id'] for row in inventory)!=set(required)
            or not ENV.issubset({row['environment_id'] for row in inventory})):
            errors.append(label+': 0/10 (missing complete paired inventory)');continue
        events=policy.get('events')
        if not isinstance(events,list):
            errors.append(label+': 0/10 (missing ledger)');continue
        opened=set()
        for event in events:
            if not isinstance(event,dict):
                streak=0;last='malformed event';continue
            kind=event.get('kind')
            if kind=='defect':
                if isinstance(event.get('defect_id'),str):opened.add(event['defect_id'])
                streak=0;last='defect';continue
            if kind=='resolved':
                if isinstance(event.get('defect_id'),str):opened.discard(event['defect_id'])
                streak=0;last='resolution';continue
            if kind!='cycle' or event.get('result')!='pass' or event.get('build_sha256')!=build or opened:
                streak=0;last='failed, blocked or wrong-build cycle';continue
            try:
                check_pair(event,inventory,domain)
            except (ValueError,OSError,RuntimeError,KeyError,TypeError,OverflowError):
                # Preserve the last failure reason without exposing local paths.
                streak=0;last='invalid or missing paired reports/reviews/evidence';continue
            streak+=1;last=''
        if streak<10 or opened:
            errors.append(f'{label}: {streak}/10'+(f' ({last or "open defects"})' if last or opened else ''))
    return errors
