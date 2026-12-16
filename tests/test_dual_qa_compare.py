import copy
import hashlib
import sys
import unittest
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"tools"))
from dual_qa_compare import digest,reconcile

class DualQATests(unittest.TestCase):
    def setUp(self):
        self.inventory=[{"test_id":"T1","environment_id":"windows"},{"test_id":"T2","environment_id":"iphone"}]
        def report(label):
            return {"tester":"qa-independent-"+label,"run_id":label+"-001","domain":"functional","build_sha256":"a"*64,"inventory_sha256":digest(self.inventory),"results":[dict(item,result="pass",evidence_sha256=hashlib.sha256((label+item["test_id"]).encode()).hexdigest()) for item in self.inventory]}
        self.a=report("a");self.b=report("b")
    def check(self): return reconcile(self.inventory,self.a,self.b)
    def test_complete_match(self): self.assertEqual(self.check(),[])
    def test_build_mismatch(self): self.b["build_sha256"]="b"*64;self.assertTrue(self.check())
    def test_missing_case(self): self.b["results"].pop();self.assertTrue(self.check())
    def test_both_fail(self):
        self.a["results"][0]["result"]=self.b["results"][0]["result"]="fail"
        self.assertTrue(self.check())
    def test_disagree(self):
        self.b["results"][0]["result"]="blocked"
        self.assertTrue(any("disagreement" in x for x in self.check()))
    def test_duplicate_run(self): self.b["run_id"]=self.a["run_id"];self.assertTrue(self.check())
    def test_reused_evidence(self): self.b["results"][0]["evidence_sha256"]=self.a["results"][0]["evidence_sha256"];self.assertTrue(self.check())
    def test_inventory_changed(self): self.inventory[0]["environment_id"]="other";self.assertTrue(self.check())
    def test_domain_mismatch(self): self.b["domain"]="performance";self.assertTrue(self.check())
    def test_duplicate_row(self): self.b["results"].append(copy.deepcopy(self.b["results"][0]));self.assertTrue(self.check())
    def test_wrong_tester(self): self.b["tester"]=self.a["tester"];self.assertTrue(self.check())
    def test_empty_inventory(self): self.assertTrue(reconcile([],self.a,self.b))
    def test_wrong_environment(self): self.b["results"][0]["environment_id"]="linux";self.assertTrue(self.check())
