'use strict';
const $=id=>document.getElementById(id);let token='',phase='idle',deadline=0,wallDeadline=0,generation=0,active=null;const media=matchMedia('(prefers-color-scheme: dark)');const tabs=['home','settings','history'];let events=[];
const mins=s=>/^([01]\d|2[0-3]):[0-5]\d$/.test(s)?Number(s.slice(0,2))*60+Number(s.slice(3)):null;
let cfg={mode:'schedule',start:'08:00',end:'20:00',motion:'full',effects:'core'};
try{const v=JSON.parse(localStorage.getItem('bridge-theme')||'null');if(v&&['system','light','dark','schedule'].includes(v.mode)&&mins(v.start)!==null&&mins(v.end)!==null&&v.start!==v.end)cfg={mode:v.mode,start:v.start,end:v.end,motion:['full','reduced','off'].includes(v.motion)?v.motion:'full',effects:['soft','core','pulse'].includes(v.effects)?v.effects:'core'};}catch{}
let themeFrame=0,pageMotion=null;
const reduced=matchMedia('(prefers-reduced-motion: reduce)');
function stopMotion(){pageMotion?.cancel();pageMotion=null;}
function motionAllowed(){return cfg.motion==='full'&&!reduced.matches;}
function apply(){const now=new Date(),m=now.getHours()*60+now.getMinutes(),a=mins(cfg.start),b=mins(cfg.end),light=a<b?m>=a&&m<b:m>=a||m<b;const root=document.documentElement,next=(cfg.mode==='dark'||(cfg.mode==='system'&&media.matches)||(cfg.mode==='schedule'&&!light))?'dark':'light';if(root.dataset.theme!==next){root.classList.add('theme-switching');root.dataset.theme=next;cancelAnimationFrame(themeFrame);themeFrame=requestAnimationFrame(()=>{themeFrame=requestAnimationFrame(()=>root.classList.remove('theme-switching'));});}$('schedule').hidden=cfg.mode!=='schedule';root.dataset.motion=cfg.motion;root.dataset.effects=cfg.effects;$('effects-description').textContent=({soft:'Soft — мягкий',core:'Core — основной',pulse:'Pulse — выразительный'})[cfg.effects];if(!motionAllowed())stopMotion();$('motion-status').textContent=reduced.matches?'Анимации отключены системой.':cfg.motion==='off'?'Анимации выключены.':cfg.motion==='reduced'?'Только короткие изменения цвета, без перемещения.':'Короткие эффекты включены. Отзыв доступа мгновенный.';}
function save(){try{localStorage.setItem('bridge-theme',JSON.stringify(cfg));$('theme-status').textContent='Настройки сохранены.';}catch{$('theme-status').textContent='Настройки действуют до закрытия вкладки.';}apply();}
$('mode').value=cfg.mode;$('start').value=cfg.start;$('end').value=cfg.end;$('motion').value=cfg.motion;$('effects').value=cfg.effects;
$('motion').onchange=()=>{cfg.motion=$('motion').value;stopMotion();save();};$('effects').onchange=()=>{cfg.effects=$('effects').value;save();};reduced.addEventListener('change',apply);
$('mode').onchange=()=>{cfg.mode=$('mode').value;save();};$('theme').onclick=()=>{cfg.mode=document.documentElement.dataset.theme==='dark'?'light':'dark';$('mode').value=cfg.mode;save();};function validateSchedule(){const a=$('start').value,b=$('end').value,equal=a===b,invalidA=mins(a)===null||equal,invalidB=mins(b)===null||equal;const valid=!invalidA&&!invalidB;$('start').setAttribute('aria-invalid',String(invalidA));$('end').setAttribute('aria-invalid',String(invalidB));$('save-schedule').disabled=!valid;$('theme-status').classList.toggle('invalid',!valid);$('theme-status').textContent=valid?'':'Укажите два разных времени в формате ЧЧ:ММ.';return valid;}
function formatTime(e){const input=e.target;const raw=input.value;const digits=raw.replace(/[^0-9]/g,'').slice(0,4);const deleting=e.inputType?.startsWith('delete');const formatted=digits.length>2||digits.length===2&&!deleting?digits.slice(0,2)+':'+digits.slice(2):digits;if(raw!==formatted){const before=raw.slice(0,input.selectionStart??raw.length).replace(/[^0-9]/g,'').length;input.value=formatted;const pos=Math.min(formatted.length,before+(before>=2&&formatted.includes(':')?1:0));input.setSelectionRange(pos,pos);}validateSchedule();}
$('start').addEventListener('input',formatTime);$('end').addEventListener('input',formatTime);validateSchedule();$('save-schedule').onclick=()=>{if(!validateSchedule())return;cfg={...cfg,mode:'schedule',start:$('start').value,end:$('end').value};save();};media.addEventListener('change',apply);setInterval(apply,15000);apply();
function navigate(name,focus=false){const changed=$(name).hidden;stopMotion();tabs.forEach(t=>{const selected=t===name;$(t).hidden=!selected;$('tab-'+t).setAttribute('aria-selected',String(selected));$('tab-'+t).tabIndex=selected?0:-1;});if(focus)$('tab-'+name).focus();if(changed&&motionAllowed()&&phase!=='revoking')pageMotion=$(name).animate([{transform:'translateY(4px)'},{transform:'translateY(0px)'}],{duration:parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--motion-control')),easing:'cubic-bezier(.2,.7,.25,1)'});}
tabs.forEach((name,i)=>{const t=$('tab-'+name);t.onclick=()=>navigate(name);t.onkeydown=e=>{let n;if(e.key==='ArrowRight')n=(i+1)%tabs.length;else if(e.key==='ArrowLeft')n=(i+tabs.length-1)%tabs.length;else if(e.key==='Home')n=0;else if(e.key==='End')n=tabs.length-1;else return;e.preventDefault();navigate(tabs[n],true);};});
const EVENT_TYPES=Object.freeze({
  checked:{text:'Связь проверена',kind:'success',mark:'✓'},
  error:{text:'Ошибка подключения',kind:'error',mark:'!'},
  revokeFailed:{text:'Отзыв не подтверждён',kind:'error',mark:'!'},
  revoked:{text:'Сессия отозвана',kind:'revoked',mark:'■'},
  expired:{text:'Срок сессии истёк',kind:'warning',mark:'!'},
  disconnected:{text:'Локальное отключение',kind:'info',mark:'·'}
});
function drawEvents(){$('events').replaceChildren();$('events').hidden=!events.length;$('empty-events').hidden=!!events.length;for(const item of events){const li=document.createElement('li'),time=document.createElement('time'),label=document.createElement('span'),mark=document.createElement('span'),type=EVENT_TYPES[item.type];mark.className='event-mark';mark.setAttribute('aria-hidden','true');mark.textContent=type.mark;li.dataset.kind=type.kind;time.textContent=item.time;label.textContent=type.text;li.append(mark,time,label);$('events').append(li);}}
function log(type){if(!Object.hasOwn(EVENT_TYPES,type))return;events.unshift({time:new Date().toLocaleTimeString('ru-RU',{hour12:false}),type});events=events.slice(0,30);drawEvents();}
$('clear-history').onclick=()=>{events=[];drawEvents();};
function setStatus(message,code=''){$('status-message').textContent=message;$('status-code').textContent=code;$('status-code').hidden=!code;}
// Session state is authoritative; old network responses cannot revive a stopped UI.
function setCoreState(state){$('connection-hero').dataset.state=state;$('status').dataset.state=state;$('global-session').dataset.state=state;const names={idle:'Не подключено',checking:'Проверка',connected:'Только чтение',error:'Ошибка',revoked:'Отозвана',expired:'Истекла',disconnected:'Отключена',revoking:'Ожидаем отзыв'};$('global-state').textContent=names[state]||'Не подключено';}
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
function disconnect(message,event,code=''){
  stopMotion();invalidate();token='';deadline=0;wallDeadline=0;$('token').value='';
  display(null);$('remaining').textContent='—';$('lease-progress').value=0;
  setStatus(message,code);if(event)log(event);
  const state=event==='error'||event==='revokeFailed'?'error':['revoked','expired','disconnected'].includes(event)?event:'idle';
  setCoreState(state);
  const labels={error:['Ошибка подключения','Требуется действие'],revoked:['Доступ отозван','Сессия закрыта'],expired:['Срок сессии истёк','Нужен новый токен'],disconnected:['Локально отключено','Доступ не отозван']};
  if(labels[state]){ $('headline').textContent=labels[state][0];$('connection').textContent=labels[state][1];}
  if(event==='revokeFailed'){$('headline').textContent='Отзыв не подтверждён';$('connection').textContent='Проверьте доступ';}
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
  if(!left && phase!=='revoking')disconnect('Срок сессии истёк. Нужен новый токен.','expired');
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
  if(!token){setStatus('Введите временный токен.');return;}
  if(expired()){tick();return;}
  const id=++generation, credential=token, controller=new AbortController();
  active=controller;phase='refreshing';controls();
  const started=performance.now(), wallStarted=Date.now();
  if(!deadline){setCoreState('checking');$('headline').textContent='Проверка связи';$('connection').textContent='Ожидаем ответ сервера';}
  if(!quiet)setStatus('Проверка локальной связи...');
  try{
    const data=await request('/api/status','GET',credential,controller);
    if(id!==generation)return;
    if(expired()){disconnect('Срок сессии истёк. Нужен новый токен.','expired');return;}
    if(!data||!Number.isInteger(data.remaining_seconds)||data.remaining_seconds<0||data.remaining_seconds>900||
       !['os','release','architecture'].every(key=>typeof data[key]==='string'&&data[key].length<=512))
      throw Error('Некорректный ответ сервера');
    // The authenticated server floors fractional remaining time to zero. Fail closed as expired, not as malformed data.
    if(data.remaining_seconds===0){disconnect('Срок сессии истёк. Нужен новый токен.','expired');return;}
    // Count elapsed network time against the lease. A local wall-clock jump
    // may shorten a session, but cannot extend the monotonic deadline.
    const next=started+data.remaining_seconds*1000,nextWall=wallStarted+data.remaining_seconds*1000;
    deadline=deadline?Math.min(deadline,next):next;
    wallDeadline=wallDeadline?Math.min(wallDeadline,nextWall):nextWall;
    if(expired()){disconnect('Срок сессии истёк. Нужен новый токен.','expired');return;}
    display(data);setStatus('Проверка успешна. Только чтение.');
    if(!quiet)log('checked');
  }catch(e){
    if(id===generation&&expired()){disconnect('Срок сессии истёк. Нужен новый токен.','expired');return;}
    if(id===generation){const message=e.message==='HTTP 401'?'Токен недействителен или истёк. Получите новый токен.':e.name==='AbortError'?'Сервер не ответил вовремя. Проверьте локальную связь.':'Не удалось проверить связь. Проверьте локальный сервер.';disconnect(message,'error',e.message==='HTTP 401'?'HTTP 401':'');}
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
  if(token&&phase!=='revoking')disconnect('Отключено в этой вкладке. Токен на сервере не отозван.','disconnected');
};
$('revoke').onclick=async()=>{
  if(!token||phase==='revoking')return;
  const credential=token;stopMotion();invalidate();
  const id=++generation,controller=new AbortController();
  active=controller;phase='revoking';controls();
  // Clear positive connection state immediately; success requires the server reply.
  display(null);setCoreState('revoking');$('headline').textContent='Отзыв доступа';$('connection').textContent='Ожидаем подтверждение';deadline=0;wallDeadline=0;setStatus('Отзыв доступа...');
  try{
    await request('/api/revoke','POST',credential,controller);
    if(id===generation)disconnect('Для новой связи нужен новый токен.','revoked');
  }catch(e){
    if(id===generation)disconnect('Сервер не подтвердил отзыв. Проверьте локальный сервер.','revokeFailed',/^HTTP [0-9]{3}$/.test(e.message)?e.message:'');
  }finally{
    if(id===generation){active=null;phase='idle';controls();}
  }
};
controls();
setInterval(tick,1000);
setInterval(()=>{if(token&&phase==='idle'&&!document.hidden)refresh(true);},15000);
document.addEventListener('visibilitychange',()=>{if(!document.hidden){tick();if(token&&phase==='idle')refresh(true);}});
