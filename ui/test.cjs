'use strict';
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const {chromium}=require('playwright');
const QR=require('qrcode-terminal/vendor/QRCode');
const ip='10.20.4.0/22', token='TNG1'+'AB'.repeat(32), csrf='test-csrf';
const origin='https://tokin.invalid/admin/';
const issued=new Date().toISOString();
const apk={build:5,sha256:'AB'.repeat(32),size:6543210};
const device={name:'BT-A500-01',deviceId:'42'.repeat(16),build:5,area:'Production',lastSeen:issued,ip:'10.20.7.130'};
const event={time:issued,action:'Registered',detail:'<svg onload="throw 99">test</svg>'};
let state={csrf,user:'DEV\\user',build:4,profileReady:false,devices:[],pending:[],staged:[],events:[],
 releases:[{...apk,build:4,published:issued}]};
let reject='',issuedSeconds=300,tickets=0;
const posts=[],errors=[];
async function intercept(route){
 const req=route.request(),url=req.url();
 const send=(json,status=200)=>route.fulfill({json,status});
 if(url===origin || url===origin+'bundle.js')return route.fulfill({path:path.join(__dirname,url===origin?'index.html':'bundle.js')});
 if(url===origin+'favicon.ico')return route.fulfill({status:204});
 if(!url.startsWith(origin+'api/')){errors.push(url);return route.abort()}
 if(req.method()==='GET'&&url===origin+'api/state')return reject==='auth'?send({},403):send(state);
 const action=url.slice((origin+'api/').length);
 const payload=req.postDataJSON();
 posts.push({action,payload});
 assert.equal(req.method(),'POST');
 assert.equal(req.headers()['x-tokin-csrf'],csrf);
 assert.match(req.headers()['content-type'],/^application\/json/);
 if(reject===action)return send({error:'Rejected <em>request</em>'},409);
 if(action==='issue'){
   const expires=new Date(Date.now()+issuedSeconds*1000).toISOString();
   assert.equal(payload.ticketId,state.pending[0]?.ticketId||'');
   const ticketId=(++tickets).toString(16).toUpperCase().padStart(32,'0');
   state={...state,pending:[{...payload,ticketId,expires}]};
   return send({token,ticketId,expires,seconds:issuedSeconds});
 }
 if(action==='revoke'){
  assert.equal(payload.ticketId,state.pending[0]?.ticketId);
  state={...state,pending:[]};
 }
 else if(action==='publish')state={...state,build:payload.build,staged:[],releases:[{...apk,published:issued},...state.releases]};
 else return send({},404);
 return send({ok:true});
}
(async()=>{
 const html=fs.readFileSync(path.join(__dirname,'index.html'),'utf8'),js=fs.readFileSync(path.join(__dirname,'bundle.js'),'utf8');
 assert.match(html,/script-src 'self'/);assert.match(html,/connect-src 'self'/);
 assert.doesNotMatch(html+js,/TOKIN-DEMO|Simulate scan|Use sample APK|Preview only|type="file"|eval\(/);
 const browser=await chromium.launch({channel:process.platform==='win32'?'msedge':undefined,headless:true});
 try{
 const page=await browser.newPage({viewport:{width:1440,height:958}});
 page.setDefaultTimeout(5000);
 await page.route('**/*',intercept);
 page.on('pageerror',e=>errors.push(e.message));
 page.on('console',m=>{if(/Content Security Policy/.test(m.text())||m.text().includes(token))errors.push(m.text())});
 await page.coverage.startJSCoverage({resetOnNavigation:false});
 const press=name=>page.getByRole('button',{name,exact:true}).first().click();
 const visible=text=>page.getByText(text,{exact:true}).first().waitFor({state:'visible'});
 const autoWait=async text=>page.locator('#modal').getByText(text,{exact:true}).first().waitFor({state:'visible',timeout:9000});
 const manageState=state;
 state={...state,user:'Viewer',canManage:false,csrf:'',profileReady:true,devices:[{...device,deviceId:undefined,ip:'-'}],staged:[apk],events:[event]};
 const noActions=async()=>{
  assert.equal(await page.locator('[data-action="activate"],[data-action^="review:"],[data-action="generate"],[data-action="revoke"],[data-action="publish"],#deviceName').count(),0);
 };
 await page.goto(origin);await visible('View only');await visible('Fleet overview');await visible(device.name);await noActions();
 await press('OTA updates');await visible('Release history');await noActions();
 await press('View release');await visible('Release details');await press('Done');
 await press('QR activation');await visible('Activation activity');await noActions();
 await press('Devices');await visible(device.name);await noActions();
 await press('Details for '+device.name);await visible('KEYENCE BT-A500');
 assert.doesNotMatch(await page.locator('dialog').innerText(),/Device ID|IP address|undefined/);await press('Done');
 await press('Settings');assert(!(await page.locator('#view').innerText()).includes(ip));
 await page.evaluate(()=>{
  for(const action of ['activate','generate','review:0','publish','confirmRevoke','revoke','replace']){
   const b=document.createElement('button');b.dataset.action=action;document.body.append(b);b.click();b.remove();
  }
 });
 assert.equal(await page.locator('dialog[open]').count(),0);assert.equal(posts.length,0);
 await page.setViewportSize({width:360,height:740});await visible('View only');
 assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
 await page.setViewportSize({width:1440,height:958});await press('Overview');
 state=manageState;await press('Refresh');await visible('Activate device');await visible('Build 4');
 await press('Activate device');await visible('Scanner network');await visible(ip);assert(await page.getByRole('button',{name:'Generate QR code'}).isDisabled());
 await press('Cancel');await press('OTA updates');await visible('Release history');
 assert.equal(await page.locator('input[type="file"]').count(),0);
 state={...state,profileReady:true,staged:[apk],events:[event]};
 await press('Refresh');await visible('Review update');await press('Review update');
 await visible(apk.sha256);await press('Cancel');assert.equal(posts.length,0);
 await press('Review update');reject='publish';await press('Publish build 5');
 await visible('Rejected <em>request</em>');await visible('Build 4');assert.equal(await page.locator('em').count(),0);
 reject='';await press('Cancel');await press('Review update');await press('Publish build 5');await visible('Build 5');
 assert.deepEqual(posts.at(-1),{action:'publish',payload:{build:5,sha256:apk.sha256}});
 await press('Activity log');await visible(event.detail);await press('Settings');await visible(state.user);
 await press('Overview');await press('View release');await visible('Release details');await press('Done');
 await press('Activate device');await page.locator('#deviceName').fill('<x>');await press('Generate QR code');
 assert.equal(posts.length,2);await page.locator('#deviceName').fill(device.name);await press('Generate QR code');
 await visible('Waiting for scan');assert.deepEqual(posts.at(-1),{action:'issue',payload:{name:device.name,ip,ticketId:''}});
 const qr=new QR(5,0);qr.addData(token);qr.make();
 const actual=await page.locator('.qr svg path').getAttribute('d');
 for(const [row,bits] of qr.modules.entries())for(const [col,dark] of bits.entries())assert.equal(actual.includes('M'+col+' '+row+'h1v1h-1z'),dark);
 assert(!(await page.content()).includes(token));await press('Revoke code');
 await page.locator('dialog').waitFor({state:'hidden'});assert.deepEqual(posts.at(-1),{action:'revoke',payload:{ip,ticketId:'1'.padStart(32,'0')}});
 await press('QR activation');await press('Generate QR code');await visible('Waiting for scan');await press('Hide');
 await press('Generate QR code');await visible('Replace active code?');await press('Replace code');await visible('Waiting for scan');
 await press('Hide');await press('Revoke code');await visible('Revoke code?');
 await page.getByRole('dialog').getByRole('button',{name:'Revoke code'}).click();
 await page.locator('dialog').waitFor({state:'hidden'});
 await page.locator('#deviceName').fill(device.name);await press('Generate QR code');await visible('Waiting for scan');
 const redeemed={time:new Date().toISOString(),ip:'10.20.4.40',deviceId:device.deviceId,detail:device.name,action:'QR redeemed'};
 const stale={...redeemed,deviceId:'88'.repeat(16),action:'Device activated'};
 state={...state,pending:[],devices:[{...device,deviceId:stale.deviceId}],events:[redeemed,stale,event]};
 await autoWait('Code scanned');
 state={...state,pending:[],devices:[device],events:[{...redeemed,time:new Date().toISOString(),ip:'10.20.6.15',action:'Device activated'},redeemed,event]};await autoWait('Device activated');await press('Done');
 await press('Devices');await visible(device.name);await page.getByPlaceholder('Search devices').fill('12345');
 assert.equal(await page.locator('tbody tr').count(),0);await press('Refresh');await page.waitForTimeout(200);
 assert.equal(await page.getByPlaceholder('Search devices').inputValue(),'12345');await press('Clear filters');
 await press('Filter');await page.locator('#stateSelect').selectOption('current');await press('Apply filters');
 await press('Details for '+device.name);await visible('KEYENCE BT-A500');await press('Done');
 await press('Notifications');await press('View activity log');await press('Overview');
 await press('Administrator menu');await visible(state.user);await press('Close');
 await page.locator('.server').click();await visible('Private HTTPS');await page.keyboard.press('Escape');
 state={...state,devices:[device,...Array.from({length:12},(_,i)=>({...device,name:'Test '+i,build:i===3?0:4,area:'QA'}))]};
 await press('Refresh');await press('Next page');await press('Previous page');await press('Device name');
 await press('2');await press('1');await page.locator('.legend button').nth(1).click();
 await press('Filter · 1');await press('Reset');await visible('All devices');
 state={...state,devices:[device]};
 await press('Overview');await page.setViewportSize({width:390,height:844});await press('Refresh');await visible('Fleet overview');
 assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
 await press('Activate device');issuedSeconds=1;await press('Generate QR code');await visible('Code expired');await press('Done');
 await press('Toggle menu');await press('OTA updates');await visible('Release history');
 reject='auth';await press('Refresh');await page.getByRole('button',{name:'Try again'}).waitFor();assert.equal(await page.locator('tbody tr').count(),0);await visible('Reopen NextGen Admin to sign in.');
 reject='';await press('Try again');await visible('Release history');
 const coverage=(await page.coverage.stopJSCoverage()).filter(c=>c.url.endsWith('/bundle.js'));
 const start=js.indexOf('const $='),end=js.length;
 assert(start>0&&coverage.length);
 const covered=new Uint8Array(end);
 for(const c of coverage){
  const mask=new Uint8Array(end);
  for(const fn of c.functions)for(const r of fn.ranges)mask.fill(r.count>0?1:0,r.startOffset,r.endOffset);
  for(let i=start;i<end;i++)covered[i]|=mask[i];
 }
 const percentage=100*covered.reduce((a,b)=>a+b,0)/(end-start);
 console.log('Dashboard JS coverage',percentage.toFixed(1)+'%');
 if(percentage<80){
   let index=start;
   for(const row of js.slice(start).split('\n')){
    if(!covered.slice(index,index+row.length).some(Boolean)&&row.length>10)console.log(row.slice(0,65));
    index+=row.length+1;
   }
 }
 assert(percentage>=80);assert.deepEqual(errors,[]);console.log('UI tests passed');
 }finally{await browser.close()}
})().catch(err=>{console.error(err);process.exitCode=1});
