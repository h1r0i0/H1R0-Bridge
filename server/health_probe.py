"""Opt-in local health-only MCP probe. No arbitrary commands or caller arguments."""
import json
import os
import re
import subprocess
from pathlib import Path
from probe import Probe, main, reply, err, TOOLS

ENDPOINT = re.compile(r"H1R0-Bridge-health-[0-9a-f]{32}", re.ASCII)
CLIENT = Path(__file__).resolve().parent.parent / "bin" / "Bridge.HealthCheck.exe"
HEALTH_TOOL = {
    "name": "bridge_local_health",
    "description": "Check the explicitly configured current-user Bridge health pipe on this PC only. No permissions or control are granted.",
    "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
    "annotations": {"readOnlyHint": True, "destructiveHint": False, "idempotentHint": True, "openWorldHint": False}
}
STATUSES = {"Healthy", "Denied", "InvalidEndpoint", "InvalidResponse", "Unavailable", "Cancelled"}

def check_health(endpoint):
    if not isinstance(endpoint, str) or not ENDPOINT.fullmatch(endpoint):
        return "NotConfigured"
    if os.name != "nt":
        return "Unavailable"
    try:
        # Fixed packaged executable and one validated argument; never PATH or shell.
        if not CLIENT.is_file() or CLIENT.is_symlink() or CLIENT.parent.is_symlink():
            return "Unavailable"
        p = subprocess.run([str(CLIENT), endpoint], shell=False, stdin=subprocess.DEVNULL,
                           capture_output=True, timeout=4, check=False,
                           cwd=str(CLIENT.parent), creationflags=subprocess.CREATE_NO_WINDOW)
        if len(p.stdout) > 1024 or p.stderr:
            return "InvalidResponse"
        data = json.loads(p.stdout)
        if not isinstance(data, dict) or set(data) != {"v", "status", "capability"}:
            return "InvalidResponse"
        if type(data["v"]) is not int or data["v"] != 1 or data["capability"] != "health-only":
            return "InvalidResponse"
        status = data["status"]
        if not isinstance(status, str) or status not in STATUSES or p.returncode != (0 if status == "Healthy" else 1):
            return "InvalidResponse"
        return status
    except (OSError, ValueError, UnicodeError, subprocess.TimeoutExpired):
        return "Unavailable"

class HealthProbe(Probe):
    def __init__(self):
        super().__init__()
        # This value is supplied by the owner at launch; never via MCP arguments.
        self.endpoint = os.environ.get("H1R0_BRIDGE_HEALTH_ENDPOINT", "")
    def handle(self, msg):
        result = super().handle(msg)
        if not self.ready or not isinstance(msg, dict) or "id" not in msg:
            return result
        p = msg.get("params", {})
        if not isinstance(p, dict):
            return result
        if msg.get("method") == "tools/list" and result and "result" in result:
            return reply(msg["id"], {"tools": [*TOOLS, HEALTH_TOOL]})
        if msg.get("jsonrpc") == "2.0" and msg.get("method") == "tools/call" and p.get("name") == HEALTH_TOOL["name"]:
            args = p.get("arguments", {})
            if not isinstance(args, dict) or args:
                return err(msg["id"], -32602, "This probe accepts no arguments")
            status = check_health(self.endpoint)
            data = {"status": status, "capability": "health-only", "mode": "local-check"}
            return reply(msg["id"], {"content": [{"type": "text", "text": json.dumps(data)}], "isError": status != "Healthy"})
        return result

if __name__ == "__main__":
    main(HealthProbe())
