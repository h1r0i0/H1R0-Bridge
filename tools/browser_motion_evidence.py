"""Timed live Chromium state/motion evidence over real loopback HTTP.
No physical FPS or video claim. Optional screencast images are genuine CI compositor
frames; measured timestamps are stored, not interpolated or labelled 60 fps.
"""
import argparse, base64, json, sys, threading, time
from pathlib import Path
from playwright.sync_api import sync_playwright, expect
ROOT=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/"remote"))
from server import Session, BoundedLoopbackServer, make_handler

def main(out):
    out.mkdir(parents=True,exist_ok=True)
    s=Session()
    server=BoundedLoopbackServer(("127.0.0.1",0),make_handler(s,0))
    handler=make_handler(s,server.server_port)
    class DelayedHandler(handler):
        def do_GET(self):
            if self.path=="/api/status": time.sleep(.28)
            super().do_GET()
        def do_POST(self):
            if self.path=="/api/revoke": time.sleep(.22)
            super().do_POST()
    server.RequestHandlerClass=DelayedHandler
    thread=threading.Thread(target=server.serve_forever,daemon=True);thread.start()
    result=[]
    try:
        with sync_playwright() as pw:
            browser=pw.chromium.launch()
            ctx=browser.new_context(viewport={"width":390,"height":844},device_scale_factor=1,is_mobile=True,has_touch=True,color_scheme="dark")
            page=ctx.new_page();page.goto(f"http://127.0.0.1:{server.server_port}/")
            page.locator("#tab-settings").click();page.locator("#mode").select_option("dark")
            expect(page.locator("html")).not_to_have_class("theme-switching")
            cdp=ctx.new_cdp_session(page)
            frames=[]
            def frame(event):
                try:
                    cdp.send("Page.screencastFrameAck",{"sessionId":event["sessionId"]})
                    if len(frames)<100:
                        frames.append((event["metadata"].get("timestamp"),event["data"]))
                except Exception:
                    pass
            cdp.on("Page.screencastFrame",frame)
            def record(name,button,ms):
                frames.clear()
                capture_error=None
                try: cdp.send("Page.startScreencast",{"format":"png","maxWidth":390,"maxHeight":844,"everyNthFrame":1})
                except Exception as exc: capture_error=type(exc).__name__
                samples=page.evaluate("""async ({button,ms}) => {
                    const samples=[],start=performance.now();
                    const sample=()=>{
                        const orb=document.querySelector('.orb'),active=document.querySelector('[role=tabpanel]:not([hidden])');
                        samples.push({ms:performance.now()-start,state:document.querySelector('.hero').dataset.state,
                          orb:getComputedStyle(orb).transform,animation:getComputedStyle(orb).animationName,
                          tab:active.id,tabTransform:getComputedStyle(active).transform,
                          revokeDisabled:document.querySelector('#revoke').disabled});
                    };
                    sample();document.getElementById(button).click();sample();
                    while(performance.now()-start<ms){await new Promise(r=>requestAnimationFrame(r));sample();}
                    return samples;
                }""",{"button":button,"ms":ms})
                if capture_error is None:
                    try: cdp.send("Page.stopScreencast")
                    except Exception as exc: capture_error=type(exc).__name__
                chosen=[]
                # Keep at most five distinct observed frames; no synthetic interpolation.
                if frames:
                    for idx in sorted(set(round((len(frames)-1)*fraction) for fraction in (0,.25,.5,.75,1))):
                        stamp,data=frames[idx];path=f"motion-{name}-observed-{idx:03d}.png"
                        (out/path).write_bytes(base64.b64decode(data))
                        chosen.append({"file":path,"observed_index":idx,"compositor_timestamp":stamp})
                result.append({"name":name,"samples":samples,"observed_frames":len(frames),"retained":chosen,"capture_error":capture_error})
                assert len(samples)>2,name
                return samples
            for mode in ("full","reduced","off"):
                page.locator("#tab-settings").click();page.locator("#motion").select_option(mode)
                samples=record("nav-"+mode,"tab-home",300)
                if mode!="full":
                    assert all(x["tabTransform"] in ("none","matrix(1, 0, 0, 1, 0, 0)") for x in samples),mode
            page.locator("#tab-settings").click();page.locator("#motion").select_option("full");page.locator("#tab-home").click()
            credential=s.token;page.locator("#token").fill(credential)
            samples=record("checking-connected","connect",800)
            assert any(x["state"]=="checking" for x in samples)
            assert samples[-1]["state"]=="connected"
            samples=record("revoke","revoke",500)
            assert samples[1]["state"]=="revoking" and samples[1]["revokeDisabled"]
            assert samples[-1]["state"]=="revoked"
            assert not s.authorized("Bearer "+credential)
            browser.close()
        (out/"remote-live-motion-trace.json").write_text(json.dumps({"scope":"Live Chromium CI rAF samples and optional observed CDP screencast PNGs; not 60 fps, physical device or GPU certification","sequences":result},indent=2),encoding="utf-8")
        print("Live motion state sequences:",len(result))
    finally:
        server.shutdown();server.server_close();thread.join(timeout=3)
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("output",type=Path);main(p.parse_args().output)
