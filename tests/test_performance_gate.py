import hashlib
import sys
import tempfile
import unittest
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'tools'))
from performance_gate import BUDGETS, performance_failures
from full_acceptance import ENV

class PerformanceGateTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory(); self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.sha = self.put('build.exe', 'synthetic build, not a release')
        self.policy = dict(build_sha256=self.sha, budgets=dict(BUDGETS), budgets_approved=True, events=[])
        self.data = dict(full_acceptance=dict(build_sha256=self.sha, build_path='build.exe'), performance_acceptance=self.policy)
        for i in range(10): self.cycle(str(i))
    def put(self, name, value):
        p = self.root / name; p.write_text(value); return hashlib.sha256(p.read_bytes()).hexdigest()
    def event(self, kind, ident, **kw):
        name = f'{ident}.txt'; digest = self.put(name, f'synthetic evidence {ident}')
        e = dict(kind=kind, id=ident, evidence=name, evidence_sha256=digest, **kw)
        self.policy['events'].append(e); return e
    def cycle(self, ident):
        return self.event('cycle', ident, result='pass', build_sha256=self.sha, environments=sorted(ENV), measurements=dict(BUDGETS))
    def check(self): return performance_failures(self.data, self.root)
    def test_ten_synthetic(self): self.assertEqual(self.check(), [])
    def test_nine(self):
        self.policy['events'].pop(); self.assertIn('Optimization: 9/10', self.check())
    def test_budget_exceeded(self):
        self.policy['events'][-1]['measurements']['idle.cpu_pct'] = 1
        self.assertIn('Optimization: 0/10', self.check())
    def test_missing_metric(self):
        self.policy['events'][-1]['measurements'].pop('idle.cpu_pct')
        self.assertIn('Optimization: 0/10', self.check())
    def test_non_numeric(self):
        for value in (True, float('nan'), float('inf'), -1, '0'):
            with self.subTest(value=value):
                self.policy['events'][-1]['measurements']['idle.cpu_pct'] = value
                self.assertIn('Optimization: 0/10', self.check())
    def test_unapproved_budget(self):
        self.policy['budgets_approved'] = False; self.assertTrue(self.check())
    def test_budget_changed(self):
        self.policy['budgets']['idle.cpu_pct'] = 99; self.assertTrue(self.check())
    def test_build_changed(self):
        self.put('build.exe','new artifact'); self.assertIn('Optimization: 0/10', self.check())
    def test_other_build(self):
        self.policy['build_sha256'] = 'f'*64; self.assertTrue(self.check())
    def test_defect_after_ten(self):
        self.event('defect','found',defect_id='perf1'); self.assertIn('Optimization: 0/10',self.check())
        self.event('resolved','fixed',defect_id='perf1')
        for i in range(9): self.cycle(f'new{i}')
        self.assertIn('Optimization: 9/10',self.check())
        self.cycle('new9'); self.assertEqual(self.check(),[])
    def test_unresolved(self):
        self.event('defect','found',defect_id='perf1')
        for i in range(10): self.cycle(f'new{i}')
        self.assertIn('Open optimization defects: perf1',self.check())
    def test_reused_evidence(self):
        e = self.policy['events'][-1]; e.update({k:self.policy['events'][0][k] for k in ('evidence','evidence_sha256')})
        self.assertTrue(self.check())
    def test_missing_environment(self):
        self.policy['events'][-1]['environments'] = ['linux']; self.assertTrue(self.check())
    def test_tampered_evidence(self):
        self.put('9.txt','changed'); self.assertTrue(self.check())
    def test_missing_policy(self):
        self.data.pop('performance_acceptance'); self.assertTrue(self.check())
    def test_invalid_event(self):
        self.policy['events'].append(None); self.assertTrue(self.check())
