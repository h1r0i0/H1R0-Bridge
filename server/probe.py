"""Experimental MCP stdio probe (legacy 2025-11-25 lifecycle), not production.
No shell, network, file browsing, input automation, secrets or persistent service.
"""
import json
import platform
import secrets
import sys

VERSION = "0.0.1"
PROTOCOL = "2025-11-25"
SUPPORTED = {"2024-11-05", "2025-03-26", "2025-06-18", PROTOCOL}
NONCE = secrets.token_hex(8)
TOOLS = [
    {"name": "bridge_ping", "description": "Verify that the local H1R0 Bridge probe is running. Returns a random process identifier and version.", "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False}, "annotations": {"readOnlyHint": True, "destructiveHint": False, "idempotentHint": True, "openWorldHint": False}},
    {"name": "bridge_system_summary", "description": "Read OS family, release and CPU architecture only; no hostname, user name, files or serial numbers.", "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False}, "annotations": {"readOnlyHint": True, "destructiveHint": False, "idempotentHint": True, "openWorldHint": False}}
]

def reply(request_id, result=None, error=None):
    return {"jsonrpc": "2.0", "id": request_id, **({"error": error} if error else {"result": result})}

def err(request_id, code, message):
    return reply(request_id, error={"code": code, "message": message})

class Probe:
    def __init__(self):
        self.initialized = False
        self.ready = False

    def handle(self, msg):
        if not isinstance(msg, dict) or msg.get("jsonrpc") != "2.0" or not isinstance(msg.get("method"), str):
            return err(None, -32600, "Invalid request")
        rid = msg.get("id")
        method = msg["method"]
        p = msg.get("params", {})
        if "id" not in msg:
            if method == "notifications/initialized" and self.initialized:
                self.ready = True
            return None
        if not isinstance(p, dict):
            return err(rid, -32602, "Invalid params")
        if method == "initialize":
            requested = p.get("protocolVersion")
            if not isinstance(requested, str):
                return err(rid, -32602, "Missing protocolVersion")
            self.initialized = True
            self.ready = False
            return reply(rid, {"protocolVersion": requested if requested in SUPPORTED else PROTOCOL, "capabilities": {"tools": {"listChanged": False}}, "serverInfo": {"name": "h1r0-bridge-probe", "version": VERSION}})
        if method == "ping":
            return reply(rid, {})
        if method not in ("tools/list", "tools/call"):
            return err(rid, -32601, "Method not found")
        if not self.ready:
            return err(rid, -32000, "Initialize the MCP session first")
        if method == "tools/list":
            if p.get("cursor") not in (None, ""):
                return err(rid, -32602, "Invalid cursor")
            return reply(rid, {"tools": TOOLS})
        name = p.get("name")
        args = p.get("arguments", {})
        if not isinstance(args, dict) or args:
            return err(rid, -32602, "This probe accepts no arguments")
        if name == "bridge_ping":
            data = {"status": "ok", "version": VERSION, "process_nonce": NONCE, "mode": "read-only-probe"}
        elif name == "bridge_system_summary":
            data = {"os": platform.system(), "release": platform.release(), "architecture": platform.machine(), "mode": "read-only-probe"}
        else:
            return err(rid, -32602, "Unknown tool")
        return reply(rid, {"content": [{"type": "text", "text": json.dumps(data, ensure_ascii=False)}], "isError": False})

def main(probe=None):
    probe = probe if probe is not None else Probe()
    # Bounded reads avoid allocating an arbitrary-sized line before rejecting it.
    stream = sys.stdin.buffer
    limit = 65536
    while True:
        line = stream.readline(limit + 1)
        if not line:
            break
        if len(line) > limit:
            # Discard the remainder of this frame in bounded chunks. Never interpret
            # a suffix of an oversized request as a fresh JSON-RPC message.
            while line and not line.endswith(b"\n"):
                line = stream.readline(limit + 1)
            response = err(None, -32600, "Request too large")
        else:
            try:
                response = probe.handle(json.loads(line))
            except (ValueError, UnicodeError, RecursionError):
                response = err(None, -32700, "Parse error")
        if response is not None:
            sys.stdout.write(json.dumps(response, ensure_ascii=True) + "\n")
            sys.stdout.flush()

if __name__ == "__main__":
    main()
