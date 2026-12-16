'use strict';
const $=id=>document.getElementById(id);let token='',phase='idle',deadline=0,wallDeadline=0,generation=0,active=null;const media=matchMedia('(prefers-color-scheme: dark)');const tabs=['home','settings','history'];let events=[];
const mins=s=>/^([01]\d|2[0-3]):[0-5]\d$/.test(s)?Number(s.slice(0,2))*60+Number(s.slice(3)):null;
let cfg={mode:'system',start:'08:00',end:'20:00'};
try{const v=JSON.parse(localStorage.getItem('bridge-theme')||'null');if(v&&['system','light','dark','schedule'].includes(v.mode)&&mins(v.start)!==null&&mins(v.end)!==null&&v.start!==v.end)cfg=v;}catch{}
let themeFrame=0;
function apply(){const now=new Date(),m=now.getHours()*60+now.getMinutes(),a=mins(cfg.start),b=mins(cfg.end),light=a<b?m>=a&&m<b:m>=a||m<b;const root=document.documentElement,next=(cfg.mode==='dark'||(cfg.mode==='system'&&media.matches)||(cfg.mode==='schedule'&&!light))?'dark':'light';if(root.dataset.theme!==next){root.classList.add('theme-switching');root.dataset.theme=next;cancelAnimationFrame(themeFrame);themeFrame=requestAnimationFrame(()=>{themeFrame=requestAnimationFrame(()=>root.classList.remove('theme-switching'));});}$('schedule').hidden=cfg.mode!=='schedule';}
function save(){try{localStorage.setItem('bridge-theme',JSON.stringify(cfg));$('theme-status').textContent='Настройки сохранены.';}catch{$('theme-status').textContent='Настройки действуют до закрытия вкладки.';}apply();}
$('mode').value=cfg.mode;$('start').value=cfg.start;$('end').value=cfg.end;
$('mode').onchange=()=>{cfg.mode=$('mode').value;save();};$('theme').onclick=()=>{cfg.mode=document.documentElement.dataset.theme==='dark'?'light':'dark';$('mode').value=cfg.mode;save();};function validateSchedule(){const a=$('start').value,b=$('end').value,equal=a===b,invalidA=mins(a)===null||equal,invalidB=mins(b)===null||equal;const valid=!invalidA&&!invalidB;$('start').setAttribute('aria-invalid',String(invalidA));$('end').setAttribute('aria-invalid',String(invalidB));$('save-schedule').disabled=!valid;$('theme-status').classList.toggle('invalid',!valid);$('theme-status').textContent=valid?'':'Укажите два разных времени в формате ЧЧ:ММ.';return valid;}
$('start').addEventListener('input',validateSchedule);$('end').addEventListener('input',validateSchedule);validateSchedule();$('save-schedule').onclick=()=>{if(!validateSchedule())return;cfg={mode:'schedule',start:$('start').value,end:$('end').value};save();};media.addEventListener('change',apply);setInterval(apply,15000);apply();
function navigate(name,focus=false){tabs.forEach(t=>{const selected=t===name;$(t).hidden=!selected;$('tab-'+t).setAttribute('aria-selected',String(selected));$('tab-'+t).tabIndex=selected?0:-1;});if(focus)$('tab-'+name).focus();}
tabs.forEach((name,i)=>{const t=$('tab-'+name);t.onclick=()=>navigate(name);t.onkeydown=e=>{let n;if(e.key==='ArrowRight')n=(i+1)%tabs.length;else if(e.key==='ArrowLeft')n=(i+tabs.length-1)%tabs.length;else if(e.key==='Home')n=0;else if(e.key==='End')n=tabs.length-1;else return;e.preventDefault();navigate(tabs[n],true);};});
function drawEvents(){$('events').replaceChildren();$('events').hidden=!events.length;$('empty-events').hidden=!!events.length;for(const item of events){const li=document.createElement('li'),time=document.createElement('time'),label=document.createElement('span'),mark=document.createElement('span');mark.className='event-mark';mark.setAttribute('aria-hidden','true');mark.textContent=item.kind==='error'?'!':item.kind==='success'?'✓':'·';li.dataset.kind=item.kind;time.textContent=item.time;label.textContent=item.text;li.append(mark,time,label);$('events').append(li);}}
function log(text){events.unshift({time:new Date().toLocaleTimeString('ru-RU',{hour12:false}),text,kind:text==='Ошибка подключения'||text==='Отзыв не подтверждён'?'error':text==='Связь проверена'||text==='Сессия отозвана'?'success':'info'});events=events.slice(0,30);drawEvents();}$('clear-history').onclick=()=>{events=[];drawEvents();};
// Session state is authoritative; old network responses cannot revive a stopped UI.
function setCoreState(state){$('connection-hero').dataset.state=state;$('status').dataset.state=state;}
function display(data){
  setCoreState(data?'connected':'idle');
  $('headline').textContent=data?'Связь установлена':'Ожидание связи';
  $('connection').textContent=data?'Локальная сессия':'Не подключено';
  $('dot').classList.toggle('online',!!data);
  $('os').textContent=data?data.os+' '+data.release:'—';
  $('arch').textContent=data?data.architecture:'—';
  $('lease').hidden=!data;
}
function controls(){
  $('connect').disabled=phase!=='idle';
  $('disconnect').disabled=!token||phase==='revoking';
  $('revoke').disabled=!token||phase==='revoking';
  $('token').disabled=phase!=='idle';
}
function invalidate(){
  generation++;active?.abort();active=null;phase='idle';
}
function disconnect(message,event){
  invalidate();token='';deadline=0;wallDeadline=0;$('token').value='';
  display(null);$('remaining').textContent='—';$('lease-progress').value=0;
  $('status').textContent=message;if(event)log(event);
  const state=event==='Ошибка подключения'||event==='Отзыв не подтверждён'?'error':event==='Сессия отозвана'?'revoked':event==='Срок сессии истёк'?'expired':event==='Локальное отключение'?'disconnected':'idle';
  setCoreState(state);
  const labels={error:['Ошибка подключения','Требуется действие'],revoked:['Доступ отозван','Сессия закрыта'],expired:['Срок сессии истёк','Нужен новый токен'],disconnected:['Локально отключено','Доступ не отозван']};
  if(labels[state]){ $('headline').textContent=labels[state][0];$('connection').textContent=labels[state][1];}
  if(event==='Отзыв не подтверждён'){$('headline').textContent='Отзыв не подтверждён';$('connection').textContent='Проверьте доступ';}
  controls();
}
function expired(){
  return !!deadline && Math.min(deadline-performance.now(),wallDeadline-Date.now())<=0;
}
function tick(){
  if(!deadline)return;
  const left=Math.max(0,Math.ceil(Math.min(deadline-performance.now(),wallDeadline-Date.now())/1000));
  $('remaining').textContent=`${Math.floor(left/60)}:${String(left%60).padStart(2,'0')}`;
  $('lease-progress').value=left;
  if(!left && phase!=='revoking')disconnect('Срок сессии истёк. Нужен новый токен.','Срок сессии истёк');
  else if(!left){display(null);}
}
async function request(path,method,credential,controller){
  const timeout=setTimeout(()=>controller.abort(),5000);
  try {
    const res=await fetch(path,{method,headers:{Authorization:'Bearer '+credential},cache:'no-store',redirect:'error',signal:controller.signal});
    if(!res.ok)throw Error('HTTP '+res.status);
    return method==='GET'?await res.json():null;
  } finally {clearTimeout(timeout);}
}
async function refresh(quiet=false){
  if(phase!=='idle')return;
  if(!token){$('status').textContent='Введите временный токен.';return;}
  if(expired()){tick();return;}
  const id=++generation, credential=token, controller=new AbortController();
  active=controller;phase='refreshing';controls();
  const started=performance.now(), wallStarted=Date.now();
  if(!deadline){setCoreState('checking');$('headline').textContent='Проверка связи';$('connection').textContent='Ожидаем ответ сервера';}
  if(!quiet)$('status').textContent='Проверка локальной связи...';
  try{
    const data=await request('/api/status','GET',credential,controller);
    if(id!==generation)return;
    if(expired()){disconnect('Срок сессии истёк. Нужен новый токен.','Срок сессии истёк');return;}
    if(!data||!Number.isInteger(data.remaining_seconds)||data.remaining_seconds<1||data.remaining_seconds>900||
       !['os','release','architecture'].every(key=>typeof data[key]==='string'&&data[key].length<=512))
      throw Error('Некорректный ответ сервера');
    // Count elapsed network time against the lease. A local wall-clock jump
    // may shorten a session, but cannot extend the monotonic deadline.
    const next=started+data.remaining_seconds*1000,nextWall=wallStarted+data.remaining_seconds*1000;
    deadline=deadline?Math.min(deadline,next):next;
    wallDeadline=wallDeadline?Math.min(wallDeadline,nextWall):nextWall;
    if(expired()){disconnect('Срок сессии истёк. Нужен новый токен.','Срок сессии истёк');return;}
    display(data);$('status').textContent='Проверка успешна. Только чтение.';
    if(!quiet)log('Связь проверена');
  }catch(e){
    if(id===generation){const message=e.message==='HTTP 401'?'Токен недействителен или истёк. Получите новый токен. (HTTP 401)':e.name==='AbortError'?'Сервер не ответил вовремя. Проверьте локальную связь.':'Не удалось проверить связь. Проверьте локальный сервер.';disconnect(message,'Ошибка подключения');}
  }finally{
    if(id===generation){active=null;phase='idle';controls();tick();}
  }
}
$('connect').onclick=()=>{
  if(phase!=='idle')return;
  if($('token').value){
    invalidate();token=$('token').value.trim();$('token').value='';
    deadline=0;wallDeadline=0;display(null);
  }
  refresh();
};
$('disconnect').onclick=()=>{
  if(token&&phase!=='revoking')disconnect('Отключено в этой вкладке. Токен на сервере не отозван.','Локальное отключение');
};
$('revoke').onclick=async()=>{
  if(!token||phase==='revoking')return;
  const credential=token;invalidate();
  const id=++generation,controller=new AbortController();
  active=controller;phase='revoking';controls();
  // Clear positive connection state immediately; success requires the server reply.
  display(null);setCoreState('revoking');$('headline').textContent='Отзыв доступа';$('connection').textContent='Ожидаем подтверждение';deadline=0;wallDeadline=0;$('status').textContent='Отзыв доступа...';
  try{
    await request('/api/revoke','POST',credential,controller);
    if(id===generation)disconnect('Сессия отозвана.','Сессия отозвана');
  }catch(e){
    if(id===generation)disconnect('Отзыв не подтверждён: '+e.message,'Отзыв не подтверждён');
  }finally{
    if(id===generation){active=null;phase='idle';controls();}
  }
};
controls();
setInterval(tick,1000);
setInterval(()=>{if(token&&phase==='idle'&&!document.hidden)refresh(true);},15000);
document.addEventListener('visibilitychange',()=>{if(!document.hidden){tick();if(token&&phase==='idle')refresh(true);}});
