"""Build the opt-in probe archive from a trusted local publish output, not PATH."""
import argparse
import hashlib
import json
import zipfile
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]

def build(executable, output):
    if executable.name!="Bridge.HealthCheck.exe" or not executable.is_file() or executable.is_symlink():
        raise ValueError("Expected the explicit Bridge.HealthCheck.exe publish artifact")
    if executable.stat().st_size>100_000_000:
        raise ValueError("Health client too large")
    client=executable.read_bytes()
    if not client.startswith(b"MZ"):
        raise ValueError("Not a Windows executable")
    files={"bin/Bridge.HealthCheck.exe":client,
           "server/probe.py":(ROOT/"server/probe.py").read_bytes(),
           "server/health_probe.py":(ROOT/"server/health_probe.py").read_bytes(),
           "README.md":(ROOT/"docs/LOCAL_HEALTH_PLUGIN_PACKAGE.md").read_bytes()}
    plugin=json.loads((ROOT/"plugin.json").read_text(encoding="utf-8"))
    plugin.update(name="h1r0-bridge-health-probe",description="Opt-in health-only local connection proof, no PC control.")
    mcp=json.loads((ROOT/"mcp.json").read_text(encoding="utf-8"))
    conf=mcp["mcpServers"].pop("h1r0-bridge-probe")
    conf["args"]=["${PLUGIN_ROOT}/server/health_probe.py"]
    mcp["mcpServers"][plugin["name"]]=conf
    files["plugin.json"]=json.dumps(plugin,indent=2).encode()
    files["mcp.json"]=json.dumps(mcp,indent=2).encode()
    files["manifest.json"]=json.dumps({"scope":"experimental local health only","sha256":{n:hashlib.sha256(v).hexdigest() for n,v in sorted(files.items())}},indent=2).encode()
    output.parent.mkdir(parents=True,exist_ok=True)
    with zipfile.ZipFile(output,"w",compression=zipfile.ZIP_DEFLATED) as z:
        for name,data in sorted(files.items()):z.writestr(name,data)
    with zipfile.ZipFile(output) as z:
        if z.testzip() is not None:raise ValueError("archive integrity failure")
    print("Health-only package created; official ChatGPT client installation NOT TESTED")

if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("executable",type=Path)
    parser.add_argument("output",type=Path)
    args=parser.parse_args()
    build(args.executable,args.output)
