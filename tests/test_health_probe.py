import json
import os
import subprocess
import sys
import unittest
from pathlib import Path
from unittest.mock import patch

ROOT=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/"server"))
import health_probe as h

def call(i,method,params=None):
    return {"jsonrpc":"2.0","id":i,"method":method,"params":params or {}}

class HealthProbeTests(unittest.TestCase):
    def ready(self):
        p=h.HealthProbe()
        p.handle(call(1,"initialize",{"protocolVersion":"2025-11-25"}))
        p.handle({"jsonrpc":"2.0","method":"notifications/initialized"})
        return p
    def test_denies_before_initialization(self):
        p=h.HealthProbe()
        self.assertIn("error",p.handle(call(1,"tools/call",{"name":"bridge_local_health"})))
    def test_opt_in_only_and_no_caller_args(self):
        p=self.ready()
        self.assertEqual(len(p.handle(call(2,"tools/list"))["result"]["tools"]),3)
        with patch.object(h,"check_health") as run:
            self.assertIn("error",p.handle(call(3,"tools/call",{"name":"bridge_local_health","arguments":{"endpoint":"x"}})))
            run.assert_not_called()
    def test_invalid_configuration_never_launches(self):
        with patch.object(h.subprocess,"run") as run:
            for endpoint in ("", "evil", r"\\remote\pipe\name", "H1R0-Bridge-health-"+"F"*32):
                self.assertEqual(h.check_health(endpoint),"NotConfigured")
            run.assert_not_called()
    def test_mcp_response_minimal(self):
        p=self.ready()
        with patch.object(h,"check_health",return_value="Healthy"):
            result=p.handle(call(3,"tools/call",{"name":"bridge_local_health"}))["result"]
        self.assertFalse(result["isError"])
        self.assertEqual(json.loads(result["content"][0]["text"]),{"status":"Healthy","capability":"health-only","mode":"local-check"})
    def test_missing_endpoint_fails_closed(self):
        with patch.dict(os.environ,{"H1R0_BRIDGE_HEALTH_ENDPOINT":""}):
            p=self.ready()
        result=p.handle(call(3,"tools/call",{"name":"bridge_local_health"}))["result"]
        self.assertTrue(result["isError"])
        self.assertEqual(json.loads(result["content"][0]["text"])["status"],"NotConfigured")
