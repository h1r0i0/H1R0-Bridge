import json
import subprocess
import sys
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[1]

def req(i, method, params=None):
    return {"jsonrpc": "2.0", "id": i, "method": method, "params": params or {}}

INIT = req(1, "initialize", {"protocolVersion": "2025-11-25", "capabilities": {}, "clientInfo": {"name": "test", "version": "1"}})
READY = {"jsonrpc": "2.0", "method": "notifications/initialized"}

def run(*msgs):
    lines = "\n".join(m if isinstance(m, str) else json.dumps(m) for m in msgs) + "\n"
    proc = subprocess.run([sys.executable, str(ROOT / "server/probe.py")], input=lines, capture_output=True, text=True, timeout=5, check=True)
    assert proc.stderr == "", proc.stderr
    return [json.loads(x) for x in proc.stdout.splitlines()]

class ProbeTests(unittest.TestCase):
    def test_initialization_and_list(self):
        a, b = run(INIT, READY, req(2, "tools/list"))
        self.assertEqual(a["result"]["protocolVersion"], "2025-11-25")
        self.assertEqual({t["name"] for t in b["result"]["tools"]}, {"bridge_ping", "bridge_system_summary"})
        self.assertTrue(all(t["annotations"]["readOnlyHint"] for t in b["result"]["tools"]))
    def test_ping(self):
        a, b, c = run(INIT, READY, req(2, "tools/call", {"name":"bridge_ping"}), req(3, "tools/call", {"name":"bridge_ping"}))
        self.assertEqual(b["result"], c["result"])
        self.assertEqual(json.loads(b["result"]["content"][0]["text"])["status"], "ok")
    def test_system_minimal(self):
        _, b = run(INIT, READY, req(2, "tools/call", {"name":"bridge_system_summary"}))
        self.assertEqual(set(json.loads(b["result"]["content"][0]["text"])), {"os","release","architecture","mode"})
    def test_unknown_tool_denied(self):
        _, b = run(INIT, READY, req(2, "tools/call", {"name":"execute_shell", "arguments": {}}))
        self.assertEqual(b["error"]["code"], -32602)
    def test_no_arguments(self):
        _, b = run(INIT, READY, req(2, "tools/call", {"name":"bridge_ping", "arguments":{"command":"test"}}))
        self.assertEqual(b["error"]["code"], -32602)
    def test_initialization_required(self):
        a, = run(req(1, "tools/list"))
        self.assertIn("error", a)
    def test_invalid_json_recovery(self):
        a,b = run("{", req(2, "ping"))
        self.assertEqual(a["error"]["code"], -32700)
        self.assertEqual(b["result"], {})
    def test_oversized_frame_recovery(self):
        # A JSON suffix inside the rejected frame must not execute.
        suffix = json.dumps(req(77, "ping"))
        a, b = run("x" * (65536 * 3) + suffix, req(2, "ping"))
        self.assertEqual(a["error"]["code"], -32600)
        self.assertIsNone(a["id"])
        self.assertEqual(b["id"], 2)
        self.assertEqual(b["result"], {})
    def test_oversized_frame_at_eof(self):
        proc = subprocess.run([sys.executable, str(ROOT / "server/probe.py")],
                              input="x" * 70000, capture_output=True, text=True,
                              timeout=5, check=True)
        self.assertEqual(len(proc.stdout.splitlines()), 1)
        self.assertEqual(json.loads(proc.stdout)["error"]["code"], -32600)
    def test_manifest(self):
        p = json.loads((ROOT / "plugin.json").read_text(encoding='utf-8'))
        c = json.loads((ROOT / "mcp.json").read_text(encoding='utf-8'))
        self.assertEqual(p["name"], "h1r0-bridge-probe")
        server = c["mcpServers"][p["name"]]
        self.assertEqual(server["type"], "stdio")
        self.assertTrue((ROOT / "server/probe.py").is_file())
    def test_unknown_method(self):
        a, = run(req(1, "server/unknown"))
        self.assertEqual(a["error"]["code"], -32601)

if __name__ == "__main__":
    unittest.main()
