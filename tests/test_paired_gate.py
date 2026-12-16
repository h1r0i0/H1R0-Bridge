import hashlib,json,sys,tempfile,unittest
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tools'))
from paired_gate import paired_failures
from dual_qa_compare import digest
from full_acceptance import ENV
from performance_gate import BUDGETS
from release_gate import check,IDS

class PairedGateTests(unittest.TestCase):
    def setUp(self):
        tmp=tempfile.TemporaryDirectory();self.addCleanup(tmp.cleanup);self.root=Path(tmp.name)
        self.sha='a'*64
        self.f=dict(build_sha256=self.sha,inventory=['control'],pair_inventory=[dict(test_id='control',environment_id=e) for e in sorted(ENV)],events=[])
        env=sorted(ENV)
        self.p=dict(build_sha256=self.sha,pair_inventory=[dict(test_id=k,environment_id=env[i%len(env)]) for i,k in enumerate(BUDGETS)],events=[])
        self.data=dict(full_acceptance=self.f,performance_acceptance=self.p)
        for domain,policy in (('functional',self.f),('performance',self.p)):
            for i in range(10):policy['events'].append(self.cycle(domain,policy,str(i)))
    def put(self,name,value):
        f=self.root/name
        f.write_text(json.dumps(value,ensure_ascii=False,sort_keys=True),encoding='utf-8')
        return dict(evidence=name,evidence_sha256=hashlib.sha256(f.read_bytes()).hexdigest())
    def cycle(self,domain,policy,ident):
        inv=policy['pair_inventory'];pre=domain+'-'+ident
        reports=[]
        for role in ('a','b'):
            rows=[]
            for j,item in enumerate(inv):
                row=dict(item,result='pass',**self.put(f'{pre}-{role}-{j}.json',{'fixture':f'{pre}-{role}-{j}'}))
                if domain=='performance':row['measurement']=BUDGETS[item['test_id']]
                rows.append(row)
            reports.append(self.put(f'{pre}-{role}.json',dict(tester='qa-independent-'+role,run_id=pre+'-'+role,cycle_id=ident,domain=domain,build_sha256=self.sha,inventory_sha256=digest(inv),results=rows)))
        reviews=[self.put(f'{pre}-review-{role}.json',dict(controller='qa-controller-'+role,cycle_id=ident,domain=domain,build_sha256=self.sha,inventory_sha256=digest(inv),report_a_sha256=reports[0]['evidence_sha256'],report_b_sha256=reports[1]['evidence_sha256'],decision='accepted')) for role in ('a','b')]
        e=dict(id=ident,kind='cycle',result='pass',build_sha256=self.sha,pair=dict(reports=reports,reviews=reviews))
        if domain=='performance':e['measurements']=dict(BUDGETS)
        return e
    def check(self):return paired_failures(self.data,self.root)
    def test_synthetic_complete_pairs(self):self.assertEqual(self.check(),[])
    def test_single_report_missing(self):self.f['events'][-1]['pair']['reports'].pop();self.assertTrue(self.check())
    def test_single_review_missing(self):self.f['events'][-1]['pair']['reviews'].pop();self.assertTrue(self.check())
    def test_unpaired_cycles_never_pass(self):
        for e in self.f['events']:e.pop('pair')
        self.assertTrue(any('functional: 0/10' in x for x in self.check()))
    def test_reused_pair_evidence(self):self.f['events'][-1]['pair']=self.f['events'][0]['pair'];self.assertTrue(self.check())
    def test_tampered_raw_evidence(self):
        (self.root/'functional-9-a-0.json').write_text('tampered');self.assertTrue(self.check())
    def test_review_wrong_hash(self):
        ref=self.f['events'][-1]['pair']['reviews'][0]
        v=json.loads((self.root/ref['evidence']).read_text());v['report_b_sha256']='f'*64
        self.f['events'][-1]['pair']['reviews'][0]=self.put('wrong-review.json',v)
        self.assertTrue(self.check())
    def test_aggregate_mismatch(self):self.p['events'][-1]['measurements']['idle.cpu_pct']=0;self.assertTrue(self.check())
    def test_missing_environment(self):self.f['pair_inventory'].pop();self.assertTrue(self.check())
    def test_defect_resets_after_ten(self):
        self.f['events'].append(dict(kind='defect',defect_id='bug'));self.assertTrue(any('functional: 0/10' in x for x in self.check()))
    def test_nine_after_resolution(self):
        self.f['events']+= [dict(kind='defect',defect_id='bug'),dict(kind='resolved',defect_id='bug')]
        for i in range(9):self.f['events'].append(self.cycle('functional',self.f,'new'+str(i)))
        self.assertTrue(any('functional: 9/10' in x for x in self.check()))
        self.f['events'].append(self.cycle('functional',self.f,'new9'));self.assertEqual(self.check(),[])
    def test_individual_over_budget_despite_valid_summary(self):
        pair=self.p['events'][-1]['pair']
        a=json.loads((self.root/pair['reports'][0]['evidence']).read_text())
        a['results'][0]['measurement']=BUDGETS[a['results'][0]['test_id']]+1
        pair['reports'][0]=self.put('overbudget-report.json',a)
        for i,role in enumerate(('a','b')):
            v=json.loads((self.root/pair['reviews'][i]['evidence']).read_text());v['report_a_sha256']=pair['reports'][0]['evidence_sha256']
            pair['reviews'][i]=self.put('overbudget-review-'+role+'.json',v)
        self.assertTrue(self.check())
    def test_wrong_controller(self):
        pair=self.f['events'][-1]['pair']
        v=json.loads((self.root/pair['reviews'][1]['evidence']).read_text());v['controller']='qa-controller-a'
        pair['reviews'][1]=self.put('wrong-controller.json',v)
        self.assertTrue(self.check())
    def test_no_raw_evidence_path(self):
        pair=self.f['events'][-1]['pair']
        a=json.loads((self.root/pair['reports'][0]['evidence']).read_text());a['results'][0].pop('evidence')
        pair['reports'][0]=self.put('no-raw-evidence.json',a)
        self.assertTrue(self.check())
    def test_real_gate_includes_pair_checker(self):
        d={'milestones':[dict(id=i,criteria=[dict(id=i,state='verified',evidence='no.txt')]) for i in IDS]}
        self.assertTrue(any(row[1]=='paired-acceptance' for row in check(d,'1.0',self.root)))
