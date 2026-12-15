'use strict';
function takeFragment(){
 const fragment=location.hash;
 if(fragment)history.replaceState(null,'',location.pathname);
 return fragment;
}
let initialFragment=takeFragment();
const $=s=>document.querySelector(s);

const symbols={
grid:'<rect x="3" y="3" width="7" height="7" rx="1.5"/><rect x="14" y="3" width="7" height="7" rx="1.5"/><rect x="3" y="14" width="7" height="7" rx="1.5"/><rect x="14" y="14" width="7" height="7" rx="1.5"/>',
device:'<rect x="5" y="2" width="14" height="20" rx="3"/><path d="M10 18h4M9 6v7m3-7v7m3-7v7"/>',
qr:'<path d="M3 3h6v6H3zM15 3h6v6h-6zM3 15h6v6H3zM15 15h2v2h-2zM21 15v3m-6 3h3m3 0h.1"/>',
pulse:'<path d="M2 12h5l3-9 4 18 3-9h5"/>',
cloud:'<path d="M6 18a5 5 0 0 1-1-9.9A7.5 7.5 0 0 1 19.5 10a4.1 4.1 0 0 1-1.5 8M12 21V11m-4 4 4-4 4 4"/>',
upload:'<path d="M12 15V3m-5 5 5-5 5 5M4 14v5a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-5"/>',
server:'<rect x="2" y="3" width="20" height="7" rx="2"/><rect x="2" y="14" width="20" height="7" rx="2"/><path d="M6 6.5h1m-1 11h1"/>',
panel:'<rect x="2.5" y="4" width="19" height="16" rx="2"/><path d="M9 4v16"/>',
bell:'<path d="M6 9a6 6 0 0 1 12 0c0 5 2 6 2.5 8h-17C4 15 6 14 6 9M10 20a2.4 2.4 0 0 0 4 0"/>',
chevron:'<path d="m9 6 6 6-6 6"/>',back:'<path d="m15 6-6 6 6 6"/>',down:'<path d="m6 9 6 6 6-6"/>',right:'<path d="M4 12h16m-6-6 6 6-6 6"/>',arrow:'<path d="M5 19 19 5M6 5h13v13"/>',
refresh:'<path d="M20 5v5h-5M4 19v-5h5M19.5 9A8 8 0 0 0 5 8m-.5 7A8 8 0 0 0 19 16"/>',
search:'<circle cx="10.5" cy="10.5" r="7.5"/><path d="m16 16 5 5"/>',
filter:'<path d="M3 7h4m4 0h10M3 17h10m4 0h4"/><circle cx="9" cy="7" r="2"/><circle cx="15" cy="17" r="2"/>',
sort:'<path d="M8 20V4L4 8m12-4v16l4-4"/>',
more:'<g fill="currentColor" stroke="none"><circle cx="5" cy="12" r="1.7"/><circle cx="12" cy="12" r="1.7"/><circle cx="19" cy="12" r="1.7"/></g>',
frame:'<path d="M3 9V5a2 2 0 0 1 2-2h4m6 0h4a2 2 0 0 1 2 2v4m0 6v4a2 2 0 0 1-2 2h-4m-6 0H5a2 2 0 0 1-2-2v-4"/>',
scan:'<path d="M3 8V3h5m8 0h5v5m0 8v5h-5m-8 0H3v-5M7 8v8m3-8v8m3-8v8m4-8v8"/>',
check:'<path d="m4 12 5 5L20 6"/>',x:'<path d="M6 6l12 12M18 6 6 18"/>',clock:'<circle cx="12" cy="12" r="9"/><path d="M12 7v5l4 2"/>',
info:'<circle cx="12" cy="12" r="9"/><path d="M12 11v5m0-9v.1"/>',shield:'<path d="m12 2 8 3v6c0 6-8 11-8 11S4 17 4 11V5z"/><path d="m9 11 2 2 4-4"/>',
settings:'<path d="m10 3 .5-1h3L14 4l2 .8 2.1-1 2.2 2.3-1 2.1.8 2 2 .7v3l-2 .7-.8 2 1 2.1-2.2 2.2-2.1-1-2 .8-.5 1.3h-3L10 20l-2-.8-2.1 1-2.2-2.3 1-2.1-.8-2-2-.7v-3l2-.7.8-2-1-2.1L6 3l2 1 2-.7Z"/><circle cx="12" cy="12" r="3.3"/>',
box:'<path d="m12 2 9 5v10l-9 5-9-5V7zM3 7l9 5 9-5m-9 5v10M7.5 4.5l9 5"/>'
};
function icon(key){return '<svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">'+symbols[key]+'</svg>'}
document.querySelectorAll('[data-icon]').forEach(e=>e.innerHTML=icon(e.dataset.icon));
function esc(value){return String(value).replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;').replaceAll("'","&#39;")}
const button=(label,action,cls='btn',symbol='')=>'<button class="'+cls+'" data-action="'+action+'">'+(symbol?icon(symbol):'')+label+'</button>';
const iconBtn=(label,action,key)=>'<button aria-label="'+label+'" class="iconbtn" data-action="'+action+'">'+icon(key)+'</button>';
const note=t=>'<div class="note">'+icon('info')+'<span>'+t+'</span></div>';
const info=(a,b)=>'<div class="info"><span>'+a+'</span><strong>'+b+'</strong></div>';
const sections={overview:['Overview','grid'],devices:['Devices','device'],updates:['OTA updates','cloud'],activation:['QR activation','qr'],history:['Activity log','pulse'],settings:['Settings','settings']};

const areas=['Production','W/H','QA'], statuses={current:'Up to date',due:'Update due',unknown:'No build'},colors={current:'#1c65ed',due:'#ffb332',unknown:'#ced8e6'};
const modal=$('#modal'),scannerNetwork='10.20.4.0/22';
const codeDialog=document.createElement('dialog');
codeDialog.setAttribute('aria-labelledby','codeTitle');
let page='overview',query='',status='',area='',sortKey='name',direction=1,offset=0,rows=6,toastTimeout;
let state=null,busy=false,refreshOp=null,sequence=0,lastRead='',draft='',chosen=null,active=null,timer=null;
let accessMode='plain',session='',sessionDeadline=0,expiryTimer=null,epoch=0;
const sessionLifetime=30*60*1000;
const canManage=()=>!!state&&state.canManage!==false&&!!state.csrf;
const writeActions=new Set(['activate','generate','replace','confirmRevoke','revoke','review','publish']);
$('.right').insertAdjacentHTML('afterbegin','<span id="roleBadge" hidden>View only</span>');
const getStatus=d=>!d.build?'unknown':d.build>=state.build?'current':'due';
const chip=k=>'<span class="chip '+k+'"><i class="dot"></i>'+statuses[k]+'</span>';
const size=bytes=>Number.isSafeInteger(bytes)&&bytes>0?(bytes/1048576).toFixed(1)+' MB':'—';
const date=(iso,withTime=false)=>!iso||Number.isNaN(Date.parse(iso))?'—':new Date(iso).toLocaleString('en-GB',{
 day:'2-digit',month:'short',year:'numeric',...(withTime?{hour:'2-digit',minute:'2-digit'}:{})
});
const pending=()=>state.pending.find(p=>p.ip===scannerNetwork);
function nextName(){
 const taken=new Set([...state.devices,...state.pending].map(d=>d.name));
 let i=1;
 while(taken.has('BT-A500-'+String(i).padStart(2,'0')))i++;
 return 'BT-A500-'+String(i).padStart(2,'0');
}
function toast(text){
 clearTimeout(toastTimeout);$('#toast').textContent=text;$('#toast').className='visible';
 toastTimeout=setTimeout(()=>$('#toast').className='',3500);
}
function warn(text=''){
 $('#warning').textContent=text;$('#warning').hidden=!text;
 document.body.classList.toggle('stale',!!text);
}
function block(message){
 state=null;closeModal();warn();document.body.classList.add('connecting');
 $('#nav').replaceChildren();$('#breadcrumb').textContent='';
 $('#view').innerHTML='<section class="card pad"><h2>Dashboard unavailable</h2><p class="sub">'+esc(message)+'</p><br>'+button('Try again','refresh','btn primary')+'</section>';
}
function resetAccess(mode){
 clearTimeout(expiryTimer);epoch++;sequence++;
 session='';sessionDeadline=0;accessMode=mode;
 refreshOp=null;busy=false;draft='';page='overview';query='';status='';area='';offset=0;
 block('');$('#view').replaceChildren();$('#roleBadge').hidden=true;
 $('.refresh').disabled=mode!=='active';
}
function lockAccess(expired){
 resetAccess('locked');
 const heading=expired?'Management session expired':'Management link unavailable';
 const text=expired?'Reopen your private management link to continue.':'Check your connection and reopen the complete management link. Ask your administrator for a new link if needed.';
 $('#view').innerHTML='<section class="card pad"><h2>'+heading+'</h2><p class="sub">'+text+'</p></section>';
}
function ready(){
 if(accessMode==='active'&&Date.now()>=sessionDeadline)lockAccess(true);
 return accessMode==='plain'||accessMode==='active';
}
async function openLink(fragment){
 resetAccess('opening');
 $('#view').textContent='Opening management session…';
 const attempt=epoch,started=Date.now();
 if(!/^#access=[0-9A-F]{64}$/.test(fragment)||location.protocol!=='https:')return lockAccess(false);
 try{
  const exchange=fetch('auth/link',{
   method:'POST',cache:'no-store',credentials:'same-origin',mode:'same-origin',redirect:'error',
   headers:{'Content-Type':'application/json'},signal:AbortSignal.timeout(12000),
   body:JSON.stringify({access:fragment.slice(8)})
  });
  fragment='';
  const response=await exchange;
  const grant=response.status===200?await response.json():null;
  if(epoch!==attempt)return;
  if(typeof grant?.session!=='string'||!/^[0-9A-F]{64}$/.test(grant.session))return lockAccess(false);
  session=grant.session;accessMode='active';sessionDeadline=started+sessionLifetime;
  expiryTimer=setTimeout(()=>lockAccess(true),Math.max(0,sessionDeadline-Date.now()));
  refresh();
 }catch{if(epoch===attempt)lockAccess(false)}
}
async function request(path,payload){
 if(!ready())throw new Error('Session unavailable.');
 if((payload||path!=='state')&&!canManage())throw new Error('View only');
 const opts={cache:'no-store',credentials:'same-origin',mode:'same-origin',redirect:'error',signal:AbortSignal.timeout(payload?60000:12000)};
 if(payload){
  const input=codeDialog.querySelector('input');
  if(state.requireCode&&(!codeDialog.open||!input||!/^\d{4}$/.test(input.value)))throw new Error('Enter the four-digit admin code.');
  const body=state.requireCode?JSON.stringify({...payload,adminCode:input.value}):JSON.stringify(payload);
  if(input)input.value='';
  Object.assign(opts,{method:'POST',headers:{'Content-Type':'application/json','X-Tokin-CSRF':state.csrf},body});
 }
 if(session)opts.headers={...opts.headers,'X-Tokin-Session':session};
 let response;
 try{response=await fetch('api/'+path,opts)}
 catch{throw new Error('Connection lost. Refresh to check the latest status before trying again.')}
 const result=await response.json().catch(()=>null);
 if(!response.ok||!result){
  const denied=[401,403].includes(response.status);
  const msg=denied?'Reopen NextGen Admin to sign in.':typeof result?.error==='string'?result.error:'Server error. Refresh and try again.';
  throw Object.assign(new Error(msg),{denied});
 }
 return result;
}
function valid(data){
 const validRole=data.canManage===false?data.csrf==='':(data.canManage===true||data.canManage===undefined)&&typeof data.csrf==='string'&&!!data.csrf;
 return validRole&&typeof data.user==='string'&&typeof data.profileReady==='boolean'&&
  Number.isSafeInteger(data.build)&&['devices','releases','events','staged','pending'].every(k=>Array.isArray(data[k]))&&
  [...data.releases,...data.staged].every(a=>Number.isSafeInteger(a.build))&&
  data.devices.every(d=>typeof d.name==='string'&&(!d.build||Number.isSafeInteger(d.build)));
}
function refresh(manual=false){
 if(!ready()||busy||refreshOp)return refreshOp;
 const id=++sequence;
 $('.refresh').disabled=true;
 refreshOp=request('state').then(data=>{
  if(id!==sequence||!ready())return;
  if(accessMode==='active'&&data.canManage===false)return lockAccess(false);
  if(!valid(data))throw new Error('Unexpected server response. Check the dashboard version.');
  if(state&&(state.canManage!==false)!==(data.canManage!==false)){
   closeModal();draft='';
  }
  state=data;
  warn();document.body.classList.remove('connecting');
  render();
  if(active)updateActivation();
  if(manual)toast('Refreshed');
 }).catch(err=>{
  if(id!==sequence)return;
  if(accessMode==='active'&&(!state||err.denied))return lockAccess(!!err.denied);
  if(!state||err.denied)block(err.message);
  else warn('Showing the last known status. '+err.message);
 }).finally(()=>{
  if(id===sequence){refreshOp=null;$('.refresh').disabled=false}
 });
 return refreshOp;
}
function dismissCode(){
 const input=codeDialog.querySelector('input');
 if(input)input.value='';
 if(codeDialog.open)codeDialog.close();
 codeDialog.replaceChildren();
 codeDialog.remove();
}
function promptCode(path,payload,success){
 if(codeDialog.open)return;
 const titles={publish:'Publish build '+payload.build,issue:'Issue QR code',revoke:'Revoke QR code'};
 codeDialog.innerHTML='<div class="modalHead"><h2 id="codeTitle">'+titles[path]+'</h2></div>'+
  '<div class="modalMain"><label class="field">Admin code<input class="control" type="password" inputmode="numeric" autocomplete="off" maxlength="4" aria-describedby="codeHint" required></label>'+
  '<small id="codeHint">Enter your four-digit admin code to continue.</small></div>'+
  '<div class="errorText" role="alert"></div><div class="modalEnd"><button class="btn">Cancel</button><button class="btn primary">Confirm</button></div>';
 const input=codeDialog.querySelector('input');
 const confirm=()=>{
  if(busy||!ready()||!canManage())return;
  if(!/^\d{4}$/.test(input.value)){
   codeDialog.querySelector('.errorText').textContent='Enter four digits.';input.focus();return;
  }
  submitAction(path,payload,success);
 };
 input.addEventListener('keydown',e=>{if(e.key==='Enter'){e.preventDefault();confirm()}});
 codeDialog.querySelector('.btn').addEventListener('click',dismissCode);
 codeDialog.querySelector('.primary').addEventListener('click',confirm);
 document.body.append(codeDialog);
 codeDialog.showModal();
 input.focus();
}
codeDialog.addEventListener('cancel',event=>{event.preventDefault();if(!busy)dismissCode()});
function send(path,payload,success){
 if(!ready()||!canManage()||busy)return;
 if(state.requireCode===true)return promptCode(path,payload,success);
 return submitAction(path,payload,success);
}
async function submitAction(path,payload,success){
 if(!ready()||!canManage()||busy)return;
 const attempt=epoch;
 busy=true;sequence++;refreshOp=null;
 const locked=[...document.querySelectorAll('button:enabled')];
 locked.forEach(b=>b.disabled=true);
 const target=codeDialog.open?codeDialog.querySelector('.errorText'):modal.open?$('#dialogError'):$('#nameError');
 const codeField=codeDialog.querySelector('input');
 if(codeField)codeField.readOnly=true;
 if(target)target.textContent='';
 try{
  const started=Date.now();
  const result=await request(path,payload);
  if(epoch!==attempt||!ready())return;
  if(path!=='issue'&&result.ok!==true)throw new Error('Check the latest status before retrying.');
  dismissCode();
  success(result,started);
 }catch(err){
  if(epoch!==attempt||!ready())return;
  if(err.denied&&accessMode==='active')lockAccess(true);
  else if(err.denied)block(err.message);
  else if(target?.isConnected)target.textContent=err.message;
  else warn(err.message);
 }finally{
  if(epoch===attempt){
   if(codeField?.isConnected){codeField.readOnly=false;codeField.focus()}
   busy=false;locked.forEach(b=>b.disabled=false);$('.refresh').disabled=false;
  }
 }
 if(!state||target?.textContent)return;
 await refresh();
}
function go(key,filter=''){
 page=key;offset=0;query='';status=filter;area='';sortKey='name';direction=1;rows=page==='devices'?10:6;draft='';
 document.body.classList.remove('showMenu');closeModal();render();window.scrollTo(0,0);
}
function title(text,buttons=''){return '<div class="title"><h1>'+text+'</h1><div class="actions">'+buttons+'</div></div>'}
const activateBtn=()=>canManage()?button('Activate device','activate','btn primary','qr'):'';
const updatesBtn=()=>button('OTA updates','nav:updates','btn','cloud');

function hero(){
 const {build,releases}=state,idx=releases.findIndex(r=>r.build===build),r=releases[idx];
 return '<section class="hero"><div class="etch"></div><div class="heroText"><div class="releaseName">'+icon('scan')+'Tokin NextGen</div><h2>Build '+build+'</h2><div class="meta"><span>Published '+date(r?.published)+'</span><i></i><span>'+size(r?.size)+'</span></div>'+(r?button('View release '+icon('right'),'release:'+idx,'btn ghost'):'')+'</div><div class="art" aria-hidden="true"><div class="scope"></div><div class="ticks"></div><div class="unit"><div class="screen">'+icon('frame')+'</div></div></div></section>'
}
function chart(){
 const {devices}=state;
 let seg=devices.length?'':'<circle fill="none" stroke="#e7edf4" stroke-width="13" cx="60" cy="60" r="52"/>',labels='',start=0;
 for(const k of Object.keys(statuses)){
 const n=devices.filter(d=>getStatus(d)===k).length,part=100*n/(devices.length||1);
 if(n)seg+='<circle fill="none" stroke="'+colors[k]+'" stroke-width="13" cx="60" cy="60" r="52" pathLength="100" stroke-dasharray="'+Math.max(.01,part-.85)+' 100" stroke-dashoffset="'+(-start)+'"/>';
 start+=part;labels+=button('<i class="dot" style="--dot:'+colors[k]+'"></i>'+statuses[k]+'<strong>'+n+'</strong>','segment:'+k,'')
 }
 return '<section class="statusCard card"><div class="cardHead"><h2>Device status</h2>'+button('View all '+icon('chevron'),'nav:devices','textBtn')+'</div><div class="chartBody"><div class="ring"><svg viewBox="0 0 120 120" aria-hidden="true">'+seg+'</svg><div><strong>'+devices.length+'</strong><small>Devices</small></div></div><div class="legend">'+labels+'</div></div></section>'
}
function table(){
 return '<section class="card"><div class="row listHead"><div class="left"><h2>'+(page==='devices'?'All devices':'Devices')+'</h2><span class="count" id="count"></span></div><div class="tableTools"><label class="search">'+icon('search')+'<input aria-label="Search devices" id="search" type="search" placeholder="Search devices" value="'+esc(query)+'"></label>'+button('Filter'+(status||area?' · '+[status,area].filter(Boolean).length:''),'filter','btn filter'+(status||area?' active':''),'filter')+'</div></div><div id="deviceTable"></div></section>'
}
function renderTable(){
 const result=state.devices.filter(d=>(!area||d.area===area)&&(!status||getStatus(d)===status)&&[d.name,d.area,'Build '+d.build].join(' ').toLowerCase().includes(query.toLowerCase().trim()));
 result.sort((a,b)=>direction*String(a[sortKey]).localeCompare(String(b[sortKey]),'en',{numeric:true}));
 $('#count').textContent=result.length;
 if(offset>=result.length)offset=0;
 const label=(text,key)=>button(text+' '+icon('sort'),'sort:'+key,'');
 let html='<div class="tableWrap"><table class="deviceTable"><thead><tr><th>'+label('Device name','name')+'</th><th class="optional">'+label('Work area','area')+'</th><th class="buildCol">'+label('App build','build')+'</th><th>Status</th><th class="optional">Last seen</th><th aria-label="Actions"></th></tr></thead><tbody>';
 for(const d of result.slice(offset,offset+rows)){
  const action='details:'+state.devices.indexOf(d);
  html+='<tr class="clickable" data-action="'+action+'"><td><div class="device"><span class="thumbnail" aria-hidden="true"></span><strong>'+esc(d.name)+'</strong></div></td><td class="optional">'+esc(d.area||'—')+'</td><td class="buildCol">'+(d.build?'Build '+d.build:'—')+'</td><td>'+chip(getStatus(d))+'</td><td class="optional">'+date(d.lastSeen,true)+'</td><td>'+iconBtn('Details for '+esc(d.name),action,'more')+'</td></tr>';
 }
 html+='</tbody></table></div>';
 if(!state.devices.length)html+='<div class="plain">Devices appear here after QR activation and their first check-in.</div>';
 else if(!result.length)html+='<div class="plain">No devices match. '+button('Clear filters','clear','textBtn')+'</div>';
 else{
 const pages=Math.ceil(result.length/rows);
 html+='<div class="pagination"><span>'+(offset+1)+'–'+Math.min(offset+rows,result.length)+' of '+result.length+' devices</span><div class="pageButtons"><button aria-label="Previous page" data-action="turn:-1" '+(!offset?'disabled':'')+'>'+icon('back')+'</button>';
 for(let i=Math.max(0,offset/rows-2);i<Math.min(pages,offset/rows+3);i++)html+=button(i+1,'page:'+i,i*rows===offset?'selected':'');
 html+='<button aria-label="Next page" data-action="turn:1" '+(offset+rows>=result.length?'disabled':'')+'>'+icon('chevron')+'</button></div></div>';
 }
 $('#deviceTable').innerHTML=html;
}


const row=(iconName,head,body,action='')=>'<div class="listRow"><span class="iconbox">'+icon(iconName)+'</span><div><strong>'+esc(head)+'</strong><small>'+esc(body)+'</small></div>'+action+'</div>';
function eventRows(list){
 return list.map(e=>row(e.action.startsWith('QR')?'qr':e.action.startsWith('Build')?'cloud':'device',e.action,e.detail,'<small>'+date(e.time,true)+'</small>')).join('')||'<p class="plain">No activity yet.</p>';
}
function staged(){
 if(!canManage()&&!state.staged.length)return '';
 const items=state.staged.map((r,i)=>row('box','Build '+r.build,size(r.size),canManage()?button('Review update','review:'+i,'btn primary'):'')).join('');
 return '<section class="card pad stage"><h2>Staged updates</h2>'+(items||'<p class="sub">No updates ready for review. Stage a signed NextGen build over SFTP.</p>')+'</section>';
}
function releaseList(){
 const items=state.releases.map((r,i)=>row('box','Build '+r.build,date(r.published,true)+' · '+size(r.size),button('View release '+icon('chevron'),'release:'+i,'textBtn'))).join('');
 return '<section class="card pad"><h2>Release history</h2>'+(items||'<p class="sub">No published releases.</p>')+'</section>';
}
function serverInfo(){
 return info('Server','10.20.10.10')+info('Connection','Private HTTPS')+info('Port','8443')+info('Channel','Regular NextGen')+info(canManage()?'Admin profile':'Profile',esc(state.user))+info('Last refreshed',date(state.serverTime,true));
}
function settings(){
 return title('Settings')+'<div class="split"><section class="card pad"><h2>OTA server</h2>'+serverInfo()+'</section><section class="card pad"><h2>QR activation</h2>'+info('Database profile',canManage()?(state.profileReady?'Ready':'Setup required'):'Private')+info('Code validity','5 minutes')+info('Uses per code','One')+info('Device model','KEYENCE BT-A500')+(canManage()?info('Scanner network',scannerNetwork):'')+'<br>'+note('The server manages database settings. The QR contains a one-time code.')+'</section></div>';
}
function render(){
 const admin=canManage();
 $('#roleBadge').hidden=admin;
 $('.account strong').textContent=admin?'Administrator':state.user;
 $('.account .avatar').textContent=admin?'AD':'V';
 $('.account').setAttribute('aria-label',admin?'Administrator menu':'Viewer menu');
 const current=document.activeElement;
 const editing=current?.id&&['search','deviceName'].includes(current.id)&&!modal.open;
 const restore=editing?{id:current.id,start:current.selectionStart,end:current.selectionEnd}:null;
 const focused=current?.dataset?.action;
 $('#nav').innerHTML=Object.entries(sections).map(([k,[text,i]])=>(k==='history'?'<div class="spacer"></div>':'')+button(text,'nav:'+k,k===page?'active':'',i)).join('');
 $('#breadcrumb').textContent=sections[page][0];
 $('.bell').classList.toggle('read',!state.events.length||state.events[0].time===lastRead);
 let body='';
 const summary=()=>'<div class="grid">'+hero()+chart()+'</div>';
 if(page==='overview')body=title('Fleet overview',updatesBtn()+activateBtn())+summary()+(state.staged.length?staged():'')+table();
 if(page==='devices')body=title('Devices',activateBtn())+table();
 if(page==='updates')body=title('OTA updates')+summary()+staged()+releaseList();
 if(page==='activation'){
  const form=admin?'<section class="card pad"><h2>Activate device</h2><p class="sub">Create a single-use code for a new BT-A500.</p><br>'+qrFields(true)+'</section>':'';
  body=title('QR activation')+'<div class="'+(admin?'split':'')+'">'+form+'<section class="card pad"><h2>Activation activity</h2>'+eventRows(state.events.filter(e=>e.action.startsWith('QR')||e.action==='Device activated').slice(0,8))+'</section></div>';
 }
 if(page==='history')body=title('Activity log')+'<section class="card pad">'+eventRows(state.events)+'</section>';
 if(page==='settings')body=settings();
 $('#view').innerHTML=body;
 if($('#deviceTable'))renderTable();
 if(restore){
  const input=document.getElementById(restore.id);
  input?.focus({preventScroll:true});input?.setSelectionRange(restore.start,restore.end);
 }else if(focused&&!modal.open&&!current.isConnected){
  Array.from(document.querySelectorAll('[data-action]')).find(el=>el.dataset.action===focused)?.focus({preventScroll:true});
 }
}
function closeModal(){
 dismissCode();
 clearInterval(timer);timer=null;active=null;chosen=null;
 if(modal.open)modal.close();
 modal.replaceChildren();
}
function show(heading,content,foot=''){
 dismissCode();
 clearInterval(timer);
 modal.innerHTML='<div class="modalHead"><h2 id="dialog-title">'+heading+'</h2>'+iconBtn('Close','close','x')+'</div><div class="modalMain">'+content+'</div><div id="dialogError" class="errorText" role="alert"></div>'+(foot?'<div class="modalEnd">'+foot+'</div>':'');
 if(!modal.open)modal.showModal();
 else modal.querySelector('button')?.focus();
 modal.scrollTop=0;
}
const cancel=()=>button('Cancel','close');
const done=()=>button('Done','close','btn primary');
const select=(text,id,items,value)=>'<label class="field">'+text+'<select class="control" id="'+id+'">'+items.map(([key,name])=>'<option value="'+esc(key)+'" '+(key===value?'selected':'')+'>'+esc(name)+'</option>').join('')+'</select></label>';
const digest=r=>'<small>SHA-256</small><div class="hash">'+esc(r.sha256||'Unavailable')+'</div>';
function review(i){
 const r=state.staged[i];if(!r)return;
 chosen={build:r.build,sha256:r.sha256};
 show('Review update',info('Application','Tokin NextGen')+info('Channel','Regular')+info('Update','Build '+state.build+' → '+r.build)+info('File size',size(r.size))+'<br>'+digest(r)+note('Check the hash against the signed APK. Publishing makes this build available to all regular NextGen scanners.'),cancel()+button('Publish build '+r.build,'publish','btn primary','cloud'));
}
function publish(){
 if(!chosen)return;
 if(!state.staged.some(s=>s.build===chosen.build&&s.sha256===chosen.sha256)){
  $('#dialogError').textContent='The staged files changed. Close this window and review the build again.';return;
 }
 send('publish',chosen,result=>{
  const build=chosen.build;go('updates');
  if(result.warning)show('Build '+build+' published',note(esc(result.warning)),done());
  else toast('Build '+build+' published');
 });
}
function release(i){
 const r=state.releases[i];if(!r)return;
 show('Release details','<div class="flex"><span class="iconbox">'+icon('box')+'</span><div><h2>Build '+r.build+'</h2><small>Tokin NextGen</small></div></div><br>'+info('Published',date(r.published,true))+info('Channel','Regular')+info('Size',size(r.size))+info('Reported installs',state.devices.filter(d=>d.build===r.build).length)+'<br>'+digest(r),done());
}
function details(i){
 const d=state.devices[i];if(!d)return;
 show(esc(d.name),'<div class="flex"><span class="thumbnail" style="display:block"></span><strong>KEYENCE BT-A500</strong><span class="push">'+chip(getStatus(d))+'</span></div>'+info('Work area',esc(d.area||'—'))+info('App build',d.build?'Build '+d.build:'—')+info('Latest release','Build '+state.build)+info('Last seen',date(d.lastSeen,true))+(canManage()?info('IP address',esc(d.ip))+info('Device ID',esc(d.deviceId)):''),done());
}


const generateBtn=()=>'<button class="btn primary" data-action="generate" '+(state.profileReady?'':'disabled')+'>'+icon('qr')+'Generate QR code</button>';
function qrFields(inline){
 const p=pending();
 const old=p?'<div class="note"><span>Code pending for '+esc(p.name)+' until '+date(p.expires,true)+'.</span>'+button('Revoke code','confirmRevoke','textBtn danger')+'</div><br>':'';
 const guidance=state.profileReady?'Only one code can be active on the scanner network. Scan it in NextGen setup and keep it private.':'Ask the server administrator to configure the database profile first.';
 return old+'<label class="field">Device name<input class="control" id="deviceName" value="'+esc(draft||nextName())+'" maxlength="48" autocomplete="off"></label>'+info('Scanner network',scannerNetwork)+'<div id="nameError" class="errorText" role="alert"></div><br>'+note(guidance)+(inline?'<div class="inlineBtns">'+generateBtn()+'</div>':'');
}
function activate(){
 draft='';show('Activate device',qrFields(false),cancel()+generateBtn());
}
function generate(){
 if(!state.profileReady)return;
 const name=$('#deviceName').value.trim();
 if(!/^[\p{L}\p{M}\p{Nd} ._-]{1,48}$/u.test(name)||!/[\p{L}\p{Nd}]/u.test(name)){
  $('#nameError').textContent='Use letters, numbers, spaces, periods, hyphens or underscores. Include a letter or number.';return;
 }
 draft=name;
 const p=pending();
 if(p){
  chosen={name,ticketId:p.ticketId};
  show('Replace active code?',info('Existing code',esc(p.name))+info('New code',esc(name))+info('Scanner network',scannerNetwork)+'<br>'+note('The existing QR code will stop working immediately.'),cancel()+button('Replace code','replace','btn primary'));
 }else issue(name);
}
function issue(name,ticketId=''){
 send('issue',{name,ip:scannerNetwork,ticketId},(data,start)=>{
  if(!/^TNG1[A-F0-9]{64}$/.test(data.token)||!/^[A-F0-9]{32}$/.test(data.ticketId)||!Number.isInteger(data.seconds)||data.seconds<=0||data.seconds>300||!Date.parse(data.expires)){
   throw new Error('Invalid code response. Refresh and revoke any pending code.');
  }
  active={name,expires:data.expires,start,seconds:data.seconds,ticketId:data.ticketId};
  state={...state,pending:[{name,ip:scannerNetwork,expires:data.expires,ticketId:data.ticketId}]};
  draft='';
  const graphic=qrImage(data.token);
  show('QR activation','<div class="center"><h2>Waiting for scan</h2><p class="sub">'+esc(name)+' · '+scannerNetwork+'</p>'+graphic+'<div class="timer">'+icon('clock')+'Expires in <b id="countdown"></b></div><div class="bar"><i id="remaining"></i></div></div>'+note('Scan once in NextGen setup. Closing this window hides the code. Choose Revoke code to invalidate it.'),button('Revoke code','revoke','btn danger')+button('Hide','close','btn primary'));
  timer=setInterval(tick,400);tick();
 });
}
function qrImage(token){
 const qr=new QR(5,0);qr.addData(token);qr.make();
 let path='';
 qr.modules.forEach((row,y)=>row.forEach((bit,x)=>{if(bit)path+='M'+x+' '+y+'h1v1h-1z'}));
 const width=qr.modules.length+8;
 return '<div class="qr"><svg role="img" aria-label="Single-use activation QR code" viewBox="-4 -4 '+width+' '+width+'" shape-rendering="crispEdges"><path fill="#061e42" d="'+path+'"/></svg></div>';
}
function tick(){
 if(!active||!$('#countdown')||busy)return;
 const left=Math.ceil((active.start+active.seconds*1000-Date.now())/1000);
 if(left<=0){
  active=null;
  show('QR activation','<div class="center"><h2>Code expired</h2><p class="sub">Check the device status before generating another code.</p></div>',done());refresh();return;
 }
 $('#countdown').textContent=String(Math.floor(left/60)).padStart(2,'0')+':'+String(left%60).padStart(2,'0');
 $('#remaining').style.width=Math.min(100,left/active.seconds*100)+'%';
}
function updateActivation(){
 const p=pending();
 if(p&&p.ticketId===active.ticketId)return;
 const issued=Date.parse(active.expires)-active.seconds*1000;
 const match=e=>e.detail===active.name&&e.deviceId&&Date.parse(e.time)>=issued;
 const redeemed=state.events.find(e=>match(e)&&e.action==='QR redeemed'&&(!active.deviceId||e.deviceId===active.deviceId));
 const deviceId=active.deviceId||redeemed?.deviceId;
 const activated=state.events.find(e=>match(e)&&e.action==='Device activated'&&(!deviceId||e.deviceId===deviceId)&&(!redeemed||Date.parse(e.time)>=Date.parse(redeemed.time)));
 const device=activated&&state.devices.find(d=>d.name===active.name&&d.deviceId===activated.deviceId);
 if(device){
  active=null;
  show('QR activation','<div class="center"><div class="iconbox ok">'+icon('check')+'</div><h2>Device activated</h2></div><br>'+info('Device',esc(device.name))+info('Work area',esc(device.area||'—'))+info('App build',device.build?'Build '+device.build:'—'),done());return;
 }
 if(!p&&redeemed){
  if(Date.parse(state.serverTime)-Date.parse(redeemed.time)>=15*60000){
   active=null;
   show('QR activation',note('No confirmation yet. Check the scanner and activity log before issuing another code.'),done());return;
  }
  if(!active.waiting){
   active={...active,waiting:true,deviceId:redeemed.deviceId};
   show('QR activation','<h2>Code scanned</h2><p class="sub">Waiting for '+esc(active.name)+' to finish setup. Check the scanner for any errors.</p>',done());
  }
  return;
 }
 active=null;show('QR activation',note('This code is no longer active. Check the activation activity for details.'),done());
}
function confirmRevoke(){
 const p=pending();if(!p)return;
 chosen={ticketId:p.ticketId};
 show('Revoke code?',info('Device',esc(p.name))+info('Scanner network',scannerNetwork),cancel()+button('Revoke code','revoke','btn danger'));
}
function currentCode(){
 if(!pending()||pending().ticketId!==(active||chosen)?.ticketId){
  $('#dialogError').textContent='The pending code changed. Refresh and try again.';return false;
 }
 return true;
}
function revoke(){
 if(currentCode())send('revoke',{ip:scannerNetwork,ticketId:(active||chosen).ticketId},()=>{closeModal();toast('Code revoked')});
}

function filter(){
 show('Filter devices',select('Device status','stateSelect',[['','All statuses'],...Object.entries(statuses)],status)+select('Work area','areaSelect',[['','All work areas'],...areas.map(a=>[a,a])],area),button('Reset','clear')+button('Apply filters','apply','btn primary'));
}
const actions={
 nav:go,close:closeModal,menu:()=>document.body.classList.toggle(matchMedia('(max-width:960px)').matches?'showMenu':'compact'),

 refresh:()=>refresh(true),account:()=>show(canManage()?'Administrator':'Viewer',info(canManage()?'Admin profile':'Profile',esc(state.user))+button('Settings'+icon('chevron'),'nav:settings','plainBtn'),done()),
 server:()=>show('OTA server',serverInfo(),done()),
 notifications:()=>{lastRead=state.events[0]?.time;$('.bell').classList.add('read');show('Notifications',eventRows(state.events.slice(0,4)),button('View activity log','nav:history','btn primary'))},
 activate,generate,confirmRevoke,revoke,replace:()=>{if(currentCode())issue(chosen.name,chosen.ticketId)},review,publish,details,filter,release,
 apply:()=>{status=$('#stateSelect').value;area=$('#areaSelect').value;offset=0;closeModal();render()},
 clear:()=>go(page),segment:k=>go('devices',k),
 sort:key=>{direction=sortKey===key?-direction:1;sortKey=key;offset=0;renderTable()},
 page:i=>{offset=Number(i)*rows;renderTable()},turn:i=>{offset+=Number(i)*rows;renderTable()}
};

document.addEventListener('click',event=>{
 const el=event.target.closest('[data-action]');
 if(!ready()||!el||el.disabled||busy)return;
 const [key,value]=el.dataset.action.split(':');
 if(writeActions.has(key)&&!canManage())return;
 if((state||key==='refresh'||key==='menu')&&Object.hasOwn(actions,key))actions[key](value);
});
document.addEventListener('input',event=>{
 if(event.target.id==='search'){query=event.target.value;offset=0;renderTable()}
 if(event.target.id==='deviceName'){draft=event.target.value;$('#nameError').textContent=''}
});
document.addEventListener('keydown',e=>{if(e.key==='Escape')document.body.classList.remove('showMenu')});
modal.addEventListener('cancel',e=>{e.preventDefault();if(!busy)closeModal()});
modal.addEventListener('click',e=>{
 if(e.target!==modal||busy)return;
 const r=modal.getBoundingClientRect();if(e.clientX<r.left||e.clientX>r.right||e.clientY<r.top||e.clientY>r.bottom)closeModal();
});
document.addEventListener('visibilitychange',()=>{if(!document.hidden&&ready()&&state){tick();refresh()}});
window.addEventListener('pagehide',()=>{if(accessMode==='plain')closeModal();else lockAccess(true)});
window.addEventListener('pageshow',e=>{if(e.persisted)refresh()});
window.addEventListener('hashchange',()=>{if(location.hash)openLink(takeFragment())});
if(initialFragment)openLink(initialFragment);
else refresh();
initialFragment='';
let lastPoll=Date.now();
setInterval(()=>{
 if(!state||document.hidden||busy||Date.now()-lastPoll<(active?3000:30000))return;
 lastPoll=Date.now();refresh();
},1000);
