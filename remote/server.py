"""Local-only, read-only remote panel experiment. No arbitrary commands or input.
Do not expose HTTP to LAN/Internet. Future HTTPS/private network transport is separate.
"""
import argparse
import hmac
import json
import math
import platform
import secrets
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

PAGE = Path(__file__).with_name('index.html').read_bytes()

class Session:
    def __init__(self, clock=time.monotonic):
        self.clock = clock
        self.lock = threading.Lock()
        self.token = secrets.token_urlsafe(32)
        self.deadline = clock() + 900
    def _valid(self, value):
        return bool(self.token and isinstance(value, str) and value.isascii() and len(value) < 128 and self.clock() < self.deadline and hmac.compare_digest(value, 'Bearer ' + self.token))
    def remaining(self, value):
        with self.lock:
            if not self._valid(value): return None
            return max(0, math.floor(self.deadline - self.clock()))
    def authorized(self, value):
        return self.remaining(value) is not None
    def revoke(self, value):
        with self.lock:
            if not self._valid(value): return False
            self.token = ''
            return True

def make_handler(session, port):
    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *_): pass # No sensitive request logging.
        def send(self, code, body=b'', mime='application/json'):
            self.send_response(code)
            self.send_header('Content-Type', mime)
            self.send_header('Content-Length', str(len(body)))
            self.send_header('Cache-Control', 'no-store')
            self.send_header('X-Content-Type-Options', 'nosniff')
            self.send_header('Referrer-Policy', 'no-referrer')
            self.send_header('Content-Security-Policy', "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'")
            self.end_headers(); self.wfile.write(body)
        def valid_host(self):
            return self.headers.get_all('Host') == [f'127.0.0.1:{port}']
        def authorization(self):
            values = self.headers.get_all('Authorization') or []
            return values[0] if len(values) == 1 else None
        def valid_origin(self):
            values = self.headers.get_all('Origin') or []
            return values in ([], [f'http://127.0.0.1:{port}'])
        def do_GET(self):
            if not self.valid_host() or not self.valid_origin(): return self.send(403)
            if self.path == '/': return self.send(200, PAGE, 'text/html; charset=utf-8')
            if self.path in ('/app.js','/style.css'):
                name=self.path[1:]; return self.send(200,Path(__file__).with_name(name).read_bytes(),'text/javascript' if name.endswith('.js') else 'text/css')
            if self.path != '/api/status': return self.send(404)
            remaining = session.remaining(self.authorization())
            if remaining is None: return self.send(401)
            return self.send(200,json.dumps({'os':platform.system(),'release':platform.release(),'architecture':platform.machine(),'mode':'read-only-loopback-prototype','remaining_seconds':remaining}).encode())
        def do_POST(self):
            if not self.valid_host() or not self.valid_origin(): return self.send(403)
            if self.path != '/api/revoke': return self.send(404)
            if (self.headers.get_all('Content-Length') or []) not in ([], ['0']) or self.headers.get_all('Transfer-Encoding'): return self.send(400)
            return self.send(200 if session.revoke(self.authorization()) else 401)
    return Handler

def main():
    parser=argparse.ArgumentParser();parser.add_argument('--port',type=int,default=8765); args=parser.parse_args()
    if not 1024 <= args.port <= 65535: parser.error('port must be 1024–65535')
    session=Session()
    with ThreadingHTTPServer(('127.0.0.1',args.port),make_handler(session,args.port)) as server:
        print(f'http://127.0.0.1:{args.port}/\nОдноразовый на запуск токен (15 минут): {session.token}\nCtrl+C для остановки. Не публиковать в сеть.',flush=True)
        try: server.serve_forever()
        except KeyboardInterrupt: pass
if __name__=='__main__': main()
