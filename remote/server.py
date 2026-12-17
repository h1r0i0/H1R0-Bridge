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

class BoundedLoopbackServer(ThreadingHTTPServer):
    """Bound concurrent connections and idle sockets for the local prototype."""
    daemon_threads = True
    block_on_close = False
    request_queue_size = 8

    def __init__(self, address, handler, *, max_connections=8, socket_timeout=5.0):
        if address[0] != '127.0.0.1':
            raise ValueError('Only IPv4 loopback is supported')
        if type(max_connections) is not int or not 1 <= max_connections <= 32:
            raise ValueError('Invalid connection limit')
        if not isinstance(socket_timeout, (float, int)) or not 0 < socket_timeout <= 30:
            raise ValueError('Invalid socket timeout')
        self._slots = threading.BoundedSemaphore(max_connections)
        self.socket_timeout = socket_timeout
        super().__init__(address, handler)

    def get_request(self):
        request, address = super().get_request()
        request.settimeout(self.socket_timeout)
        return request, address

    def process_request(self, request, client_address):
        if not self._slots.acquire(blocking=False):
            self.shutdown_request(request)
            return
        try:
            super().process_request(request, client_address)
        except BaseException:
            self._slots.release()
            raise

    def process_request_thread(self, request, client_address):
        try:
            super().process_request_thread(request, client_address)
        finally:
            self._slots.release()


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
            if self.path in ('/app.js','/style.css','/tokens.css'):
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
    with BoundedLoopbackServer(('127.0.0.1',args.port),make_handler(session,args.port)) as server:
        print(f'http://127.0.0.1:{args.port}/\nОдноразовый на запуск токен (15 минут): {session.token}\nCtrl+C для остановки. Не публиковать в сеть.',flush=True)
        try: server.serve_forever()
        except KeyboardInterrupt: pass
if __name__=='__main__': main()
