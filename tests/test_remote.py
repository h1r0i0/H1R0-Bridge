import http.client
import sys
import threading
import unittest
from pathlib import Path
from http.server import ThreadingHTTPServer
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'remote'))
from server import Session,make_handler

class RemoteTests(unittest.TestCase):
    def setUp(self):
        self.s=Session(); self.http=ThreadingHTTPServer(('127.0.0.1',0),make_handler(self.s,0)); self.port=self.http.server_port; self.http.RequestHandlerClass=make_handler(self.s,self.port)
        self.thread=threading.Thread(target=self.http.serve_forever,kwargs={'poll_interval':.02},daemon=True); self.thread.start()
    def tearDown(self): self.http.shutdown();self.http.server_close();self.thread.join()
    def request(self,path,token=None,method='GET',host=None,origin=None):
        headers={};
        if token is not None: headers['Authorization']='Bearer '+token
        if host is not None: headers['Host']=host
        if origin is not None: headers['Origin']=origin
        conn=http.client.HTTPConnection('127.0.0.1',self.port,timeout=2)
        try:
            conn.request(method,path,headers=headers);r=conn.getresponse();return r.status,r.read(),dict(r.getheaders())
        finally: conn.close()
    def test_denies_unauthenticated(self): self.assertEqual(self.request('/api/status')[0],401)
    def test_denies_wrong_token(self): self.assertEqual(self.request('/api/status','bad')[0],401)
    def test_status(self):
        status,body,headers=self.request('/api/status',self.s.token);self.assertEqual(status,200);self.assertIn(b'read-only-loopback',body);self.assertEqual(headers['Cache-Control'],'no-store')
    def test_revocation(self):
        token=self.s.token;self.assertEqual(self.request('/api/revoke',token,'POST')[0],200);self.assertEqual(self.request('/api/status',token)[0],401)
    def test_host_rebinding(self): self.assertEqual(self.request('/api/status',self.s.token,host='evil.test')[0],403)
    def test_origin(self): self.assertEqual(self.request('/api/revoke',self.s.token,'POST',origin='https://evil.test')[0],403)
    def test_no_command_endpoint(self): self.assertEqual(self.request('/api/execute',self.s.token,'POST')[0],404)
    def test_no_traversal(self): self.assertEqual(self.request('/../AGENTS.md',self.s.token)[0],404)
    def test_csp(self): self.assertIn("frame-ancestors 'none'",self.request('/')[2]['Content-Security-Policy'])
    def test_expiry(self):
        now=[0]; s=Session(lambda:now[0]); token='Bearer '+s.token;self.assertTrue(s.authorized(token));now[0]=900;self.assertFalse(s.authorized(token))
    def test_unauthorized_cannot_revoke(self): self.assertEqual(self.request('/api/revoke','bad','POST')[0],401);self.assertTrue(self.s.authorized('Bearer '+self.s.token))

    def test_remaining(self):
        import json
        status,body,_=self.request('/api/status',self.s.token); self.assertEqual(status,200); self.assertIn(json.loads(body)['remaining_seconds'],range(901))
    def test_remaining_expiry(self):
        now=[0]; s=Session(lambda:now[0]); token='Bearer '+s.token; self.assertEqual(s.remaining(token),900);now[0]=899;self.assertEqual(s.remaining(token),1);now[0]=900;self.assertIsNone(s.remaining(token))

    def raw_request(self, path, headers, method='GET'):
        conn=http.client.HTTPConnection('127.0.0.1',self.port,timeout=2)
        try:
            conn.putrequest(method,path)
            for k,v in headers: conn.putheader(k,v)
            conn.endheaders(); r=conn.getresponse(); r.read(); return r.status
        finally: conn.close()
    def test_duplicate_auth_denied(self):
        auth='Bearer '+self.s.token
        self.assertEqual(self.raw_request('/api/status',[('Authorization',auth),('Authorization','Bearer bad')]),401)
    def test_duplicate_origin_denied(self):
        auth='Bearer '+self.s.token
        self.assertEqual(self.raw_request('/api/revoke',[('Authorization',auth),('Origin',f'http://127.0.0.1:{self.port}'),('Origin','https://evil.test')],'POST'),403)
        self.assertTrue(self.s.authorized(auth))
    def test_duplicate_content_length_denied(self):
        auth='Bearer '+self.s.token
        self.assertEqual(self.raw_request('/api/revoke',[('Authorization',auth),('Content-Length','0'),('Content-Length','0')],'POST'),400)
        self.assertTrue(self.s.authorized(auth))
    def test_cross_origin_get_denied(self):
        self.assertEqual(self.request('/api/status',self.s.token,origin='https://evil.test')[0],403)
