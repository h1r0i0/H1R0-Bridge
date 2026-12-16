import hashlib,sys,tempfile,unittest
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tools'))
from full_acceptance import acceptance_failures
class Acceptance(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup);self.root=Path(self.tmp.name)
        def put(name,content):
            p=self.root/name;p.write_text(content);return hashlib.sha256(p.read_bytes()).hexdigest()
        sha=put('build.exe','synthetic build fixture');self.data={'milestones':[{'criteria':[{'id':'one'},{'id':'ten-full-cycles'}]}],'full_acceptance':{'build_sha256':sha,'build_path':'build.exe','inventory':['one','button-a'],'events':[]}}
        self.policy=self.data['full_acceptance']
        for i in range(10):
            name=f'cycle-{i}.txt';ev=put(name,f'synthetic report fixture {i}')
            self.policy['events'].append({'kind':'cycle','id':str(i),'build_sha256':sha,'result':'pass','environments':['windows-physical','iphone-physical','chatgpt-plus-live'],'coverage':{'one':'pass','button-a':'pass'},'evidence':name,'evidence_sha256':ev})
    def check(self):return acceptance_failures(self.data,self.root)
    def test_synthetic_complete(self):self.assertEqual(self.check(),[])
    def test_nine(self):self.policy['events'].pop();self.assertTrue(self.check())
    def test_duplicate(self):self.policy['events'][1]['id']='0';self.assertTrue(self.check())
    def test_repeated_evidence(self):self.policy['events'][1]['evidence_sha256']=self.policy['events'][0]['evidence_sha256'];self.assertTrue(self.check())
    def test_changed_build(self):(self.root/'build.exe').write_text('changed');self.assertTrue(self.check())
    def test_missing_environment(self):self.policy['events'][0]['environments']=['windows-physical','iphone-physical','linux'];self.assertTrue(self.check())
    def test_missing_button(self):self.policy['events'][0]['coverage'].pop('button-a');self.assertTrue(self.check())
    def test_failed_button(self):self.policy['events'][0]['coverage']['button-a']='fail';self.assertTrue(self.check())
    def test_changed_report(self):(self.root/'cycle-0.txt').write_text('changed');self.assertTrue(self.check())
    def test_missing_inventory(self):self.policy['inventory']=['button-a'];self.assertTrue(self.check())
    def append_event(self, kind, ident, **fields):
        name=f'{ident}.txt'; p=self.root/name; p.write_text(f'fixture {ident}')
        self.policy['events'].append(dict(kind=kind,id=ident,evidence=name,evidence_sha256=hashlib.sha256(p.read_bytes()).hexdigest(),**fields))
    def append_pass(self, ident):
        self.append_event('cycle',ident,build_sha256=self.policy['build_sha256'],result='pass',environments=['windows-physical','iphone-physical','chatgpt-plus-live'],coverage={'one':'pass','button-a':'pass'})
    def test_defect_after_ten_resets(self):
        self.append_event('defect','found',defect_id='bug-1')
        self.assertIn('Full acceptance: 0/10',self.check())
        self.append_event('resolved','fixed',defect_id='bug-1')
        for i in range(9): self.append_pass(f'new-{i}')
        self.assertIn('Full acceptance: 9/10',self.check())
        self.append_pass('new-9'); self.assertEqual(self.check(),[])
    def test_unresolved_defect_blocks(self):
        self.append_event('defect','found',defect_id='bug-1')
        for i in range(10): self.append_pass(f'new-{i}')
        self.assertIn('Open defects: bug-1',self.check())
    def test_failure_after_ten_resets(self):
        self.append_event('cycle','bad-cycle',build_sha256=self.policy['build_sha256'],result='fail',environments=[],coverage={})
        self.assertIn('Full acceptance: 0/10',self.check())
    def test_malformed_event_fails_closed(self):
        self.policy['events'].append(None); self.assertTrue(self.check())
    def test_malformed_coverage_fails_closed(self):
        self.policy['events'][0]['coverage']=None; self.assertTrue(self.check())

    def test_reused_defect_resolution_evidence(self):
        self.append_event('defect','found',defect_id='bug-1')
        self.append_event('resolved','fixed',defect_id='bug-1')
        self.policy['events'][-1].update(evidence=self.policy['events'][-2]['evidence'],evidence_sha256=self.policy['events'][-2]['evidence_sha256'])
        for i in range(10): self.append_pass(f'new-{i}')
        self.assertTrue(self.check())
