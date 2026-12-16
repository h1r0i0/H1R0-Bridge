import argparse,http.client,sys,threading
from pathlib import Path
from http.server import ThreadingHTTPServer
from playwright.sync_api import sync_playwright
ROOT=Path(__file__).resolve().parents[1];sys.path.insert(0,str(ROOT/'remote'))
from server import Session,make_handler

def run(capture=None):
    s=Session();server=ThreadingHTTPServer(('127.0.0.1',0),make_handler(s,0));port=server.server_port;server.RequestHandlerClass=make_handler(s,port)
    th=threading.Thread(target=server.serve_forever,daemon=True);th.start()
    count=0
    def check(value,name):
        nonlocal count
        assert value,name
        count+=1
    def route(r):
        req=r.request;path=req.url.split('bridge.test',1)[1] or '/';h={'Host':f'127.0.0.1:{port}'}
        if req.headers.get('authorization'):h['Authorization']=req.headers['authorization']
        if req.headers.get('origin'):h['Origin']=f'http://127.0.0.1:{port}'
        conn=http.client.HTTPConnection('127.0.0.1',port,timeout=5)
        try:
            conn.request(req.method,path,headers=h);res=conn.getresponse();body=res.read();headers={k:v for k,v in res.getheaders() if k.lower() not in ('content-length','connection')};r.fulfill(status=res.status,headers=headers,body=body)
        finally:conn.close()
    try:
        with sync_playwright() as p:
            browser=p.chromium.launch(executable_path='/usr/bin/chromium',args=['--no-sandbox','--disable-dev-shm-usage']);ctx=browser.new_context(viewport={'width':390,'height':844},device_scale_factor=1,color_scheme='dark',is_mobile=True,has_touch=True)
            page=ctx.new_page();errors=[];page.on('pageerror',lambda e:errors.append(str(e)));
            # Render source offline: browser navigation restricted in this environment.
            # Mock fetch and localStorage explicitly; HTTP server separately exercised by unittest.
            markup=(ROOT/'remote/index.html').read_text(encoding='utf-8').replace('<link rel="stylesheet" href="/style.css">','<style>'+(ROOT/'remote/style.css').read_text(encoding='utf-8')+'</style>').replace('<script src="/app.js" defer></script>','')
            page.set_content(markup);page.evaluate("""(token)=>{const storage=new Map();Object.defineProperty(window,'localStorage',{value:{getItem:k=>storage.get(k)||null,setItem:(k,v)=>storage.set(k,v)}});window.testRevoked=false;window.fixtureSeconds=880;window.fetch=async(path,opts)=>{if(window.testRevoked||opts.headers.Authorization!=='Bearer '+token)return new Response('',{status:401});if(path==='/api/revoke'){window.testRevoked=true;return new Response('',{status:200});}return new Response(JSON.stringify({os:'TEST',release:'UI fixture',architecture:'x64',remaining_seconds:window.fixtureSeconds}),{status:200});};}""",s.token);page.add_script_tag(content=(ROOT/'remote/app.js').read_text(encoding='utf-8'));page.wait_for_selector('#headline')
            check(page.locator('#headline').inner_text()=='Ожидание связи','initial');check(page.locator('html').get_attribute('data-theme')=='dark','system dark');
            page.locator('#token').fill('bad');page.locator('#connect').click();page.wait_for_function("document.querySelector('#status').textContent.includes('401')");check(page.locator('#token').input_value()=='','token cleared on error')
            page.locator('#token').fill(s.token);page.locator('#connect').click();page.wait_for_function("document.querySelector('#headline').textContent==='Связь установлена'");check(page.locator('#os').inner_text()!='—','os');check(page.locator('#arch').inner_text()!='—','arch');check(page.locator('#lease').is_visible(),'lease visible');check(page.locator('#remaining').inner_text()!='—','lease countdown');check(page.locator('#disconnect').is_enabled(),'disconnect available')
            if capture: page.screenshot(path=str(capture/'remote-dark-005.png'),full_page=True)
            page.locator('#theme').click();check(page.locator('html').get_attribute('data-theme')=='light','toggle light')
            if capture: page.screenshot(path=str(capture/'remote-light-005.png'),full_page=True)
            page.locator('#tab-settings').click();check(page.locator('#settings').is_visible(),'settings');page.locator('#mode').select_option('dark');check(page.locator('html').get_attribute('data-theme')=='dark','always dark');page.locator('#mode').select_option('light');check(page.locator('html').get_attribute('data-theme')=='light','always light');page.locator('#mode').select_option('system');check(page.locator('html').get_attribute('data-theme')=='dark','system');page.locator('#mode').select_option('schedule');check(page.locator('#schedule').is_visible(),'schedule shown');page.locator('#start').fill('08:00');page.locator('#end').fill('08:00');page.locator('#save-schedule').click();check('разных' in page.locator('#theme-status').inner_text(),'equal rejected');page.locator('#start').fill('22:00');page.locator('#end').fill('06:00');page.locator('#save-schedule').click();check('сохранены' in page.locator('#theme-status').inner_text(),'overnight accepted')
            if capture: page.screenshot(path=str(capture/'remote-settings-005.png'),full_page=True)
            page.locator('#tab-history').click();check('Связь проверена' in page.locator('#events').inner_text(),'history success');check('Ошибка подключения' in page.locator('#events').inner_text(),'history error');check(s.token not in page.locator('#events').inner_text(),'no token in logs');page.locator('#clear-history').click();check('пока нет' in page.locator('#events').inner_text(),'clear logs');page.locator('#tab-history').press('Home');check(page.locator('#home').is_visible(),'keyboard tab navigation');page.locator('#disconnect').click();check(page.locator('#headline').inner_text()=='Ожидание связи','local disconnect');check(not page.evaluate('window.testRevoked'),'local disconnect does not revoke');page.locator('#token').fill(s.token);page.locator('#connect').click();page.wait_for_function("document.querySelector('#headline').textContent==='Связь установлена'");page.locator('#revoke').click();page.wait_for_function("document.querySelector('#status').textContent==='Сессия отозвана.'");check(page.locator('#headline').inner_text()=='Ожидание связи','revoked UI');check(page.evaluate('window.testRevoked'),'mock revoke');page.evaluate('window.testRevoked=false;window.fixtureSeconds=1');page.locator('#token').fill(s.token);page.locator('#connect').click();page.wait_for_function("document.querySelector('#headline').textContent==='Связь установлена'");page.wait_for_function("document.querySelector('#status').textContent.includes('Срок сессии истёк')",timeout=5000);check(page.locator('#revoke').is_disabled(),'expired revoke disabled');check(not page.locator('#lease').is_visible(),'expired countdown hidden');check(s.token not in page.evaluate("localStorage.getItem('bridge-theme')"),'token not stored');check(page.evaluate("JSON.parse(localStorage.getItem('bridge-theme')).mode")=='schedule','theme saved');check(page.evaluate("JSON.parse(localStorage.getItem('bridge-theme')).start")=='22:00','start saved');check(page.evaluate("JSON.parse(localStorage.getItem('bridge-theme')).end")=='06:00','end saved');check(page.evaluate('document.documentElement.scrollWidth <= innerWidth'),'no overflow');check(not errors,'no JS exceptions');browser.close()
    finally:server.shutdown();server.server_close();th.join()
    return count
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('--capture',type=Path);args=a.parse_args();print(f'{run(args.capture)} browser checks passed (Chromium offline UI fixture; HTTP separately tested; not physical iPhone)')
