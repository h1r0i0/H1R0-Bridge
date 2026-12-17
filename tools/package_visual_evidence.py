"""Package genuine visual CI artifacts as a phone-readable PDF and ZIP."""
import argparse
import hashlib
import json
import re
import zipfile
from pathlib import Path
from PIL import Image
from reportlab.lib.utils import ImageReader
from reportlab.pdfgen import canvas

def build(root, out, commit, run):
    if not re.fullmatch(r"[0-9a-f]{40}",commit) or not str(run).isdigit():
        raise ValueError("exact commit SHA and run ID required")
    out.mkdir(parents=True,exist_ok=True)
    frames=[]
    entries=[]
    for suite in ("desktop","remote"):
        folder=root/suite
        files=sorted(p for p in folder.iterdir() if p.is_file() and not p.is_symlink()
                     and p.suffix.lower() in (".png",".txt",".json"))
        images=[p for p in files if p.suffix.lower()==".png"]
        if not images or len(images)>200:
            raise ValueError("missing or excessive frame inventory: "+suite)
        for p in files:
            if p.stat().st_size>32*1024*1024:
                raise ValueError("oversized evidence file")
            rel=f"{suite}/{p.name}"
            entries.append((p,rel,hashlib.sha256(p.read_bytes()).hexdigest()))
        frames.extend((suite,p) for p in images)
    pdf=out/"Bridge-visual-report.pdf"
    doc=canvas.Canvas(str(pdf),pagesize=(595,842),pageCompression=1)
    doc.setTitle("H1R0 Bridge - visual evidence")
    doc.setFont("Helvetica-Bold",24)
    doc.drawString(36,790,"H1R0 Bridge")
    doc.setFont("Helvetica",14)
    doc.drawString(36,764,"Aura Nexus | Visual CI evidence")
    doc.setFont("Helvetica",10)
    lines=[f"Source commit: {commit}",f"GitHub Actions run: {run}",f"Frames: {len(frames)}",
           "Real WPF visual-tree renders and live Chromium screenshots.",
           "Native PrintWindow captures, if present, are separately labelled CI evidence.",
           "Not physical device, native input, DWM timing or final acceptance."
           "The ZIP also contains original PNGs, test logs and a hash manifest.",
           "Each subsequent page contains a single source image."]
    for i,line in enumerate(lines):doc.drawString(36,724-i*22,line)
    doc.showPage()
    for idx,(suite,p) in enumerate(frames,1):
        with Image.open(p) as source:
            if source.format!="PNG": raise ValueError("invalid PNG: "+p.name)
            im=source.convert("RGBA")
        # Preserve the actual image, compositing transparent pixels only.
        # WPF theme canvas is rendered in the current application; any
        # remaining transparent outer pixels are neutral, not simulated UI.
        bg=Image.new("RGBA",im.size,"#808080")
        bg.alpha_composite(im)
        rgb=bg.convert("RGB")
        iw,ih=rgb.size
        if iw<1 or ih<1:raise ValueError("invalid dimensions")
        # Wide desktop pages, portrait mobile pages, enough room for labels.
        pw,ph=(842,595) if iw>ih else (595,842)
        doc.setPageSize((pw,ph))
        doc.setFont("Helvetica-Bold",11)
        doc.drawString(22,ph-22,f"{idx}/{len(frames)}  {suite} / {p.name}"[:115])
        doc.setFont("Helvetica",8)
        doc.drawString(22,ph-36,f"{iw} x {ih} px | {commit[:12]} | run {run}")
        scale=min((pw-44)/iw,(ph-66)/ih)
        w,h=iw*scale,ih*scale
        doc.drawImage(ImageReader(rgb),(pw-w)/2,18+(ph-66-h)/2,width=w,height=h,mask=None)
        doc.showPage()
    doc.save()
    manifest={"commit":commit,"run":str(run),"frames":len(frames),"scope":"CI visual evidence only",
              "files":[{"path":rel,"sha256":sha} for _,rel,sha in entries],
              "pdf_sha256":hashlib.sha256(pdf.read_bytes()).hexdigest()}
    manifest_path=out/"manifest.json"
    manifest_path.write_text(json.dumps(manifest,indent=2),encoding="utf-8")
    archive=out/"Bridge-visual-evidence.zip"
    with zipfile.ZipFile(archive,"w",compression=zipfile.ZIP_DEFLATED) as z:
        for p,rel,_ in entries:z.write(p,rel)
        z.write(pdf,pdf.name);z.write(manifest_path,manifest_path.name)
    with zipfile.ZipFile(archive) as z:
        if z.testzip() is not None:raise ValueError("archive integrity failed")
    print(f"Packaged {len(frames)} real CI frames, PDF and ZIP")

if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("root",type=Path);parser.add_argument("output",type=Path)
    parser.add_argument("--commit",required=True);parser.add_argument("--run",required=True)
    args=parser.parse_args();build(args.root,args.output,args.commit,args.run)
