import json
import sys
import tempfile
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT / 'tools'))
from release_gate import check, IDS
class GateTests(unittest.TestCase):
    def data(self):
        return {'milestones':[{'id':i,'criteria':[{'id':i,'state':'verified','evidence':'proof.txt'}]} for i in IDS]}
    def test_pass_evidence(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d); (p/'proof.txt').write_text('test fixture')
            self.assertEqual(check(self.data(),'0.9',p),[])
            self.assertTrue(check(self.data(),'1.0',p))
    def test_missing_evidence(self):
        with tempfile.TemporaryDirectory() as d:
            self.assertEqual(len(check(self.data(),'0.1',Path(d))),1)
    def test_blocked(self):
        d=self.data(); d['milestones'][0]['criteria'][0]['state']='blocked'
        self.assertIn(('0.1','0.1','blocked'),check(d,'0.1'))
    def test_no_skipping(self):
        d=self.data(); d['milestones'].pop(0)
        with self.assertRaises(ValueError): check(d,'1.0')
    def test_scope(self):
        with tempfile.TemporaryDirectory() as d:
            p=Path(d); (p/'proof.txt').write_text('fixture')
            data=self.data(); data['milestones'][1]['criteria'][0]['state']='pending'
            self.assertEqual(check(data,'0.1',p),[])
            self.assertTrue(check(data,'0.2',p))
    def test_real_gate_fails(self):
        data=json.loads((ROOT/'docs/RELEASE_GATE.json').read_text())
        self.assertTrue(check(data,'1.0'))
