"""Real loopback HTTP + Chromium; mobile viewport, not a physical phone."""
import argparse, sys, threading, json
from pathlib import Path
from playwright.sync_api import sync_playwright, expect
ROOT=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/'remote'))
from server import Session, BoundedLoopbackServer, make_handler

def main(out):
    out.mkdir(parents=True,exist_ok=True)
    s=Session()
    server=BoundedLoopbackServer(('127.0.0.1',0),make_handler(s,0))
    base_handler=make_handler(s,server.server_port)
    delay=threading.Event()
    entered=threading.Event()
    release=threading.Event()
    class TestHandler(base_handler):
        def do_GET(self):
            if self.path=='/api/status' and delay.is_set():
                entered.set()
                release.wait(timeout=4)
            try: super().do_GET()
            except (BrokenPipeError,ConnectionResetError):
                # The actual browser deliberately aborts a pending request.
                pass
    server.RequestHandlerClass=TestHandler
    thread=threading.Thread(target=server.serve_forever,daemon=True);thread.start()
    checks=[]
    def check(value,name):
        if not value: raise AssertionError(name)
        checks.append(name);print('PASS '+name,flush=True)
    try:
        with sync_playwright() as p:
            browser=p.chromium.launch()
            ctx=browser.new_context(viewport={'width':390,'height':844},device_scale_factor=2,color_scheme='dark',is_mobile=True,has_touch=True)
            page=ctx.new_page();errors=[];page.on('pageerror',lambda e: errors.append(str(e)))
            page.goto(f'http://127.0.0.1:{server.server_port}/')
            def shot(name): page.screenshot(path=str(out/(name+'.png')),full_page=True)
            def connect(value):
                page.locator('#token').fill(value);page.locator('#connect').click()
            def tab(name): page.locator('#tab-'+name).click()
            check(page.locator('#mode').input_value()=='schedule' and page.locator('#start').input_value()=='08:00' and page.locator('#end').input_value()=='20:00','default schedule agrees with desktop')
            tab('settings');page.locator('#mode').select_option('dark');tab('home')
            check(page.locator('#connect').evaluate("(el)=>getComputedStyle(el).transitionDuration.includes('0.18s')"),'bounded control transition')
            page.emulate_media(reduced_motion='reduce')
            check(page.locator('#connect').evaluate("(el)=>getComputedStyle(el).transitionDuration==='0s'"),'reduced motion disables transitions')
            page.emulate_media(reduced_motion='no-preference')
            check(page.locator('#lease-progress').evaluate("(el)=>getComputedStyle(el).appearance==='none'"),'custom session progress rendering')
            check(page.locator('#headline').inner_text()=='Ожидание связи','initial disconnected')
            check(page.locator('#connection-hero').get_attribute('data-state')=='idle','idle core state')
            shot('remote-disconnected')
            connect('invalid-fixture-token')
            expect(page.locator('#status')).to_contain_text('401',timeout=10000)
            check(page.locator('#token').input_value()=='' and page.locator('#headline').inner_text()=='Ошибка подключения' and page.locator('#connection-hero').get_attribute('data-state')=='error','invalid token has consistent visible error state');shot('remote-invalid-token')
            delay.set();entered.clear();release.clear()
            connect(s.token)
            check(entered.wait(timeout=3),'initial connection reaches actual server')
            expect(page.locator('#headline')).to_have_text('Проверка связи')
            check(page.locator('#connection-hero').get_attribute('data-state')=='checking','core reflects pending connection')
            check(page.locator('.orb').evaluate("(el)=>getComputedStyle(el).animationName")=='core-check','finite checking animation')
            page.emulate_media(reduced_motion='reduce')
            check(page.locator('.orb').evaluate("(el)=>getComputedStyle(el).animationName")=='none','reduced motion disables core animation')
            page.emulate_media(reduced_motion='no-preference')
            shot('remote-checking')
            release.set();delay.clear()
            expect(page.locator('#headline')).to_have_text('Связь установлена',timeout=10000)
            check(page.locator('#connection-hero').get_attribute('data-state')=='connected','core reflects real successful connection')
            check(page.locator('.orb').evaluate("(el)=>getComputedStyle(el).animationIterationCount")=='1','no endless core animation')
            page.wait_for_timeout(350)
            check(page.locator('#os').inner_text()!='—' and page.locator('#arch').inner_text()!='—','actual server diagnostics')
            check(page.locator('#lease').is_visible(),'live lease countdown')
            check(page.locator('#token').input_value()=='','valid token cleared');shot('remote-live-dark')
            page.locator('#theme').click();check(page.locator('html').get_attribute('data-theme')=='light','light toggle');expect(page.locator('html')).not_to_have_class('theme-switching');shot('remote-live-light')
            tab('settings');page.locator('#mode').select_option('dark');check(page.locator('html').get_attribute('data-theme')=='dark','dark mode')
            page.locator('#mode').select_option('system');check(page.locator('html').get_attribute('data-theme')=='dark','system dark')
            page.locator('#mode').select_option('schedule');check(page.locator('#start').get_attribute('inputmode')=='numeric','numeric schedule keyboard requested');page.locator('#start').fill('0800');check(page.locator('#start').input_value()=='08:00','24 hour input formats four digits');page.locator('#end').fill('08:00');check(page.locator('#save-schedule').is_disabled() and page.locator('#start').get_attribute('aria-invalid')=='true','invalid schedule cannot be saved')
            check('разных' in page.locator('#theme-status').inner_text(),'invalid schedule');shot('remote-invalid-schedule')
            page.locator('#start').fill('22:00');page.locator('#end').fill('06:00');page.locator('#save-schedule').click()
            check('сохранены' in page.locator('#theme-status').inner_text(),'schedule saved');shot('remote-settings')
            tab('history');check(page.locator('#revoke').is_visible() and page.locator('#revoke').is_enabled(),'session action available outside home');check('Связь проверена' in page.locator('#events').inner_text() and 'Ошибка подключения' in page.locator('#events').inner_text(),'actual session history')
            check(s.token not in page.locator('#events').inner_text(),'no token in history');shot('remote-history')
            page.locator('#clear-history').click();check(page.locator('#empty-events').is_visible() and page.locator('#events').is_hidden(),'history cleared');shot('remote-history-empty')
            tab('home');page.locator('#disconnect').click();check(s.authorized('Bearer '+s.token),'local disconnect keeps server token');shot('remote-local-disconnect')
            token=s.token;connect(token);expect(page.locator('#headline')).to_have_text('Связь установлена',timeout=10000)
            # Delay a real HTTP response, then disconnect while it is in flight.
            delay.set();entered.clear();release.clear()
            page.locator('#connect').click()
            check(entered.wait(timeout=3),'refresh really reached server')
            check(page.locator('#disconnect').is_enabled(),'disconnect available during refresh')
            page.locator('#disconnect').click()
            release.set();delay.clear()
            expect(page.locator('#headline')).to_have_text('Локально отключено')
            expect(page.locator('#status')).to_contain_text('Отключено')
            page.wait_for_timeout(200)
            check(page.locator('#headline').inner_text()=='Локально отключено','late refresh cannot revive disconnected UI')
            shot('remote-inflight-disconnect')
            connect(token);expect(page.locator('#headline')).to_have_text('Связь установлена',timeout=10000)
            # Revocation must preempt an in-flight status request as well.
            delay.set();entered.clear();release.clear()
            page.locator('#connect').click()
            check(entered.wait(timeout=3),'second refresh reached server')
            check(page.locator('#revoke').is_enabled(),'revoke available during refresh')
            tab('history');page.locator('#revoke').click()
            release.set();delay.clear()
            expect(page.locator('#status')).to_have_text('Для новой связи нужен новый токен.',timeout=10000)
            check(page.locator('#headline').inner_text()=='Доступ отозван','revocation clears connection state')
            check(page.locator('#connection-hero').get_attribute('data-state')=='revoked','revoke has distinct core state')
            check(not s.authorized('Bearer '+token),'actual server revocation');check(page.locator('#connection').is_hidden() and page.locator('#global-state').inner_text()=='Отозвана','terminal state does not repeat hero pill');check(page.locator('#events li[data-kind=revoked]').count()==1,'typed revoked history');tab('home');shot('remote-revoked')
            check(not errors,'no JS exceptions')
            check(page.evaluate('document.documentElement.scrollWidth <= innerWidth'),'no horizontal overflow')
            check(token not in (page.evaluate("localStorage.getItem('bridge-theme')") or ''),'token not persisted')
            for width in (320,430):
                page.set_viewport_size({'width':width,'height':844})
                for section in ('home','settings','history'):
                    tab(section)
                    check(page.evaluate('document.documentElement.scrollWidth <= innerWidth'),f'{section} fits {width} CSS px')
                    shot(f'remote-{section}-{width}')
            # Compare to the requested viewport: mobile Chromium can silently
            # expand innerWidth to fit overflowing content, making scrollWidth<=innerWidth pass.
            def strict_viewport(p,width):
                return p.evaluate("""width => document.documentElement.scrollWidth<=width && innerWidth<=width && document.documentElement.clientWidth<=width""",width)
            def select_labels_fit(p):
                return p.evaluate("""() => [...document.querySelectorAll('select')].every(el => {
                    const cs=getComputedStyle(el),canvas=document.createElement('canvas'),ctx=canvas.getContext('2d');
                    ctx.font=[cs.fontStyle,cs.fontWeight,cs.fontSize,cs.fontFamily].join(' ');
                    const room=el.clientWidth-parseFloat(cs.paddingLeft)-parseFloat(cs.paddingRight);
                    return [...el.options].every(opt=>ctx.measureText(opt.text).width<=room+1);
                })""")
            # Measure actual text fragments, not merely document overflow.
            def labels_fit(p):
                return p.evaluate("""() => [...document.querySelectorAll('nav button span,.actions button')].every(el => {
                    const range=document.createRange(); range.selectNodeContents(el);
                    const rects=[...range.getClientRects()].filter(r=>r.width>0);
                    const box=el.closest('button').getBoundingClientRect();
                    return rects.length===1 && rects[0].left>=box.left-1 && rects[0].right<=box.right+1;
                })""")
            # WCAG sRGB luminance contrast for the actual CSS palette tokens.
            # This does not cover every pixel of gradients or OS-rendered controls.
            ratios={}
            for mode in ('light','dark'):
                tab('settings');page.locator('#mode').select_option(mode)
                expect(page.locator('html')).not_to_have_class('theme-switching')
                values=page.evaluate("""() => {
                    const css=getComputedStyle(document.documentElement);
                    const names=['bg','panel','fg','muted','accent','on','soft','danger','control-border','focus','danger-fill','danger-text'];
                    return Object.fromEntries(names.map(n=>[n,css.getPropertyValue('--'+n).trim()]));
                }""")
                def luminance(value):
                    h=value.lstrip('#')
                    if len(h)==3:h=''.join(ch*2 for ch in h)
                    rgb=[int(h[i:i+2],16)/255 for i in (0,2,4)]
                    lin=[v/12.92 if v<=.04045 else ((v+.055)/1.055)**2.4 for v in rgb]
                    return sum(a*b for a,b in zip(lin,(.2126,.7152,.0722)))
                ratios[mode]={}
                for foreground,background in [('fg','bg'),('fg','panel'),('muted','panel'),('muted','soft'),('on','accent'),('danger','soft'),('danger','panel'),('danger-text','danger-fill')]:
                    a,b=sorted((luminance(values[foreground]),luminance(values[background])))
                    ratio=(b+.05)/(a+.05)
                    ratios[mode][foreground+'/'+background]=round(ratio,3)
                    check(ratio>=4.5,f'{mode} palette {foreground}/{background} contrast >=4.5')
                for foreground,background in [('control-border','bg'),('control-border','panel'),('control-border','soft'),('focus','bg'),('focus','panel'),('danger-fill','panel')]:
                    a,b=sorted((luminance(values[foreground]),luminance(values[background])))
                    ratio=(b+.05)/(a+.05)
                    ratios[mode][foreground+'/'+background]=round(ratio,3)
                    check(ratio>=3,f'{mode} {foreground}/{background} control contrast >=3')
                for width in (320,360,390,430):
                    page.set_viewport_size({'width':width,'height':844})
                    for section in ('home','settings','history'):
                        tab(section)
                        check(page.locator('nav svg').count()==3,f'{section} semantic navigation icons')
                        check(labels_fit(page),f'{mode} {section} {width} labels fit on one line')
                        check(strict_viewport(page,width),f'{mode} {section} fits requested {width} without viewport expansion')
                        if section=='home':
                            check(page.locator('.orbit').evaluate("el => (el.clientWidth-el.querySelector('.orb').offsetWidth)/2-12 >= 4"),f'{width} orb ring clearance')
                        shot(f'remote-{mode}-{section}-{width}')
            (out/'remote-contrast.json').write_text(json.dumps(ratios,indent=2),encoding='utf-8')
            # A distinct, real server-side short lease; no mocked fetch.
            # Fixture changes only the server's session setup under its lock.
            with s.lock:
                fresh=Session()
                s.token=fresh.token
                s.deadline=s.clock()+4.5
            page.set_viewport_size({'width':390,'height':844})
            tab('home')
            connect(s.token)
            expect(page.locator('#headline')).to_have_text('Связь установлена',timeout=5000)
            check(page.locator('#lease').is_visible(),'short actual session is shown')
            expect(page.locator('#headline')).to_have_text('Срок сессии истёк',timeout=7000)
            check(page.locator('#connection-hero').get_attribute('data-state')=='expired' and page.locator('#lease').is_hidden(),'expiry removes connected state and timer')
            check(page.locator('#disconnect').is_disabled() and page.locator('#revoke').is_disabled(),'expired session disables actions')
            shot('remote-expired')
            tab('history');check(page.locator('#events li[data-kind=warning]').count()==1,'typed expiry warning history');shot('remote-expired-history')
            # Deterministic authenticated sub-second lease: the real HTTP handler
            # reports zero because it floors seconds. Never classify it as a bad token.
            tab('home')
            original_clock=s.clock
            frozen=original_clock()
            with s.lock:
                s.token=Session().token
                s.clock=lambda: frozen
                s.deadline=frozen+0.5
            try:
                connect(s.token)
                expect(page.locator('#headline')).to_have_text('Срок сессии истёк',timeout=5000)
                tab('history');expect(page.locator('#events li[data-kind=warning]')).to_have_count(2);tab('home')
                check(page.locator('#connection-hero').get_attribute('data-state')=='expired' and page.locator('#lease').is_hidden(),'authenticated zero-second lease fails closed as expired')
                check(page.locator('#disconnect').is_disabled() and page.locator('#revoke').is_disabled(),'zero-second lease clears session controls')
            finally:
                with s.lock:
                    s.clock=original_clock
                    s.token=''
                    s.deadline=original_clock()

            tab('settings');page.locator('#motion').select_option('off');check(page.locator('#connect').evaluate("el=>getComputedStyle(el).transitionDuration==='0s'"),'explicit Off disables controls');page.locator('#effects').select_option('pulse');check(page.locator('html').get_attribute('data-effects')=='pulse','Pulse intensity applied');check(page.locator('#effects-description').inner_text()=='Pulse — выразительный','effect full description remains visible');shot('remote-motion-off');page.locator('#motion').select_option('reduced');check(page.locator('html').get_attribute('data-motion')=='reduced','explicit Reduced mode');expect(page.locator('html')).not_to_have_class('theme-switching');check(page.locator('#connect').evaluate("el=>getComputedStyle(el).transitionDuration.split(',').every(x=>parseFloat(x)>0&&parseFloat(x)<=.12)"),'Reduced uses at most 120ms colour feedback');check(page.locator('#revoke').evaluate("el=>getComputedStyle(el).transitionDuration==='0s'"),'Reduced never animates revoke');check(page.locator('#motion-status').inner_text()!='Анимации выключены.','Reduced status differs from Off');shot('remote-motion-reduced');page.emulate_media(reduced_motion='reduce');check(page.locator('#connect').evaluate("el=>getComputedStyle(el).transitionDuration==='0s'"),'OS preference overrides explicit Reduced');page.emulate_media(reduced_motion='no-preference');page.locator('#effects').select_option('soft');check(page.locator('html').get_attribute('data-effects')=='soft','Soft intensity applied');page.locator('#motion').select_option('full');page.locator('#effects').select_option('core');tab('home')
            # Capture actual browser requestAnimationFrame timing on twenty rapid palette
            # changes. This is CI timing evidence only, not physical GPU performance.
            frames=page.evaluate("""async () => {
                const samples=[];
                const target=document.getElementById('theme');
                let previous=performance.now();
                for(let i=0;i<20;i++){
                    target.click();
                    await new Promise(resolve=>requestAnimationFrame(now=>{
                        samples.push({frame:i,delta_ms:now-previous,theme:document.documentElement.dataset.theme});
                        previous=now;resolve();
                    }));
                }
                return samples;
            }""")
            check(len(frames)==20 and all(x['theme'] in ('dark','light') for x in frames),'twenty actual theme transition frame samples')
            check(all(frames[i]['theme']!=frames[i-1]['theme'] for i in range(1,len(frames))),'rapid theme toggles remain consistent')
            (out/'remote-theme-frame-trace.json').write_text(json.dumps({'scope':'Chromium CI requestAnimationFrame intervals; not device timing or contrast proof','samples':frames},indent=2),encoding='utf-8')
            check(not errors,'no JS errors after expiry and rapid theme changes')
            # Actual keyboard focus and resolved animation properties for each
            # explicit motion mode. These are browser CI samples, not device FPS.
            tab('settings')
            motion_samples=[]
            for theme in ('dark','light'):
                page.locator('#mode').select_option(theme)
                expect(page.locator('html')).not_to_have_class('theme-switching')
                page.locator('#tab-settings').focus()
                page.keyboard.press('ArrowLeft')
                check(page.locator('#tab-home').evaluate("el=>el.matches(':focus-visible')"),f'{theme} keyboard nav focus visible')
                shot(f'remote-{theme}-keyboard-nav-focus')
                page.locator('#tab-settings').click()
                for mode in ('full','reduced','off'):
                    page.locator('#motion').select_option(mode)
                    sample=page.evaluate("""() => {
                        const el=document.querySelector('#connect'),cs=getComputedStyle(el);
                        return {mode:document.documentElement.dataset.motion,properties:cs.transitionProperty,durations:cs.transitionDuration,orbAnimation:getComputedStyle(document.querySelector('.orb')).animationName,revoke:getComputedStyle(document.querySelector('#revoke')).transitionDuration};
                    }""")
                    motion_samples.append(dict(sample,theme=theme))
                    check(sample['revoke']=='0s',f'{theme} {mode} revoke instant')
            (out/'remote-motion-modes.json').write_text(json.dumps({'scope':'Actual Chromium computed styles; not physical animation timing','samples':motion_samples},indent=2),encoding='utf-8')
            page.locator('#motion').select_option('full')

            # Additional real Chromium rasterization at 3x and independent CSS text scaling.
            ctx3=browser.new_context(viewport={'width':390,'height':844},device_scale_factor=3,color_scheme='dark',is_mobile=True,has_touch=True)
            page3=ctx3.new_page();page3.goto(f'http://127.0.0.1:{server.server_port}/')
            page3.locator('#tab-settings').click();page3.locator('#mode').select_option('dark');page3.locator('#tab-home').click()
            check(page3.evaluate('devicePixelRatio')==3,'3x Chromium rasterization')
            page3.screenshot(path=str(out/'remote-dark-home-3x.png'),full_page=True)
            page3.locator('#tab-settings').click();page3.screenshot(path=str(out/'remote-dark-settings-3x.png'),full_page=True)
            page3.evaluate("document.documentElement.style.fontSize='200%'")
            check(page3.evaluate("getComputedStyle(document.body).fontSize")== '32px','actual CSS text scales to 200%')
            for theme in ('dark','light'):
                page3.locator('#tab-settings').click();page3.locator('#mode').select_option(theme)
                for width in (320,360,390,430):
                    page3.set_viewport_size({'width':width,'height':844})
                    for section in ('home','settings','history'):
                        page3.locator('#tab-'+section).click()
                        metrics=page3.evaluate("""() => ({scroll:document.documentElement.scrollWidth,inner:innerWidth,client:document.documentElement.clientWidth})""")
                        check(strict_viewport(page3,width),f'200% {theme} {section} fits requested {width}: {metrics}')
                        check(labels_fit(page3),f'200% {theme} {section} {width} labels remain intact')
                        if section=='settings':
                            check(select_labels_fit(page3),f'200% {theme} {width} all native select labels fit')
                        if width==320:
                            page3.screenshot(path=str(out/f'remote-text200-{theme}-{section}-320-3x.png'),full_page=True)
            ctx3.close()
            browser.close()
        (out/'remote-results.txt').write_text('Live localhost HTTP and actual Chromium UI in mobile viewport. Not a real iPhone. No mocked fetch.\n'+'\n'.join(checks)+'\n',encoding='utf-8')
        print('Live browser checks passed:',len(checks))
    finally: release.set();server.shutdown();server.server_close();thread.join(timeout=5)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('output',type=Path);main(a.parse_args().output)
