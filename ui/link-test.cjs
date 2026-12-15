'use strict';
const path=require('node:path'),assert=require('node:assert/strict');
const {chromium}=require('playwright');
const origin='https://tokin.invalid/admin/',synthetic='AB'.repeat(32),session='CD'.repeat(32);
async function test(browser,mode){
 const page=await browser.newPage();
 page.setDefaultTimeout(3500);
 await page.clock.install();
 let exchanges=0,reads=0,writes=0,attempts=0,published=false;
 const management=mode==='code'||mode==='launcher';
 const code=String(1900+Math.floor(Math.random()*8000));
 const errors=[];
 page.on('pageerror',()=>errors.push('script error'));
 page.on('console',m=>{if(m.text().includes(synthetic)||m.text().includes(session))errors.push('sensitive log')});
 await page.route('**/*',async route=>{
  const r=route.request(),url=r.url(),h=r.headers();
  const send=(json,status=200)=>route.fulfill({json,status});
  if(url.includes(synthetic)||url.includes(session))errors.push('sensitive request URL');
  if(url===origin||url===origin+'bundle.js')return route.fulfill({path:path.join(__dirname,url===origin?'index.html':'bundle.js')});
  if(url===origin+'auth/link'){
   exchanges++;
   if(page.url()!==origin||r.method()!=='POST'||r.postDataJSON().access!==synthetic||h['content-type']!=='application/json')errors.push('bad exchange');
   if(mode==='bad')return send({error:synthetic},401);
   if(mode==='malformed')return send({session:'bad'});
   return send({session});
  }
  if(mode!=='launcher'&&h['x-tokin-session']!==session)errors.push('missing session');
  if(url===origin+'api/state'){
   reads++;
   if(mode==='expired')return send({},401);
   return send({csrf:'csrf',canManage:mode!=='viewer',requireCode:management,user:'Admin',build:4,profileReady:true,devices:[],releases:[],staged:management&&!published?[{build:5,size:6400000,sha256:'AB'.repeat(32)}]:[],events:[],pending:writes?[{name:'BT-A500-01',ticketId:'A'.repeat(32),ip:'10.20.4.0/22'}]:[]});
  }
  if((url===origin+'api/issue'||url===origin+'api/revoke')&&r.postDataJSON().ip!=='10.20.4.0/22')errors.push('wrong scanner network');
  if(management){
   attempts++;
   if(attempts===1)return send({error:'Incorrect admin code'},422);
   if(attempts===2)return send({error:'Try again later'},429);
   if(r.postDataJSON().adminCode!==code||r.method()!=='POST'||h['x-tokin-csrf']!=='csrf')errors.push('bad code handling');
  }
  if(url===origin+'api/publish'){published=true;return send({ok:true})}
  if(url===origin+'api/revoke'){writes--;return send({ok:true})}
  if(url===origin+'api/issue'){
   if(h['x-tokin-csrf']!=='csrf')errors.push('missing csrf');
   writes++;return send({token:'TNG1'+'F'.repeat(64),ticketId:'A'.repeat(32),seconds:300,expires:new Date(Date.now()+300000).toISOString()});
  }
  errors.push('unexpected request');return route.abort();
 });
 await page.goto(mode==='launcher'?origin:origin+'#access='+(mode==='invalid'?'bad':synthetic));
 const visible=text=>page.getByText(text,{exact:true}).first().waitFor({state:'visible'});
 if(management){
  const press=name=>page.getByRole('button',{name,exact:true}).first().click();
  const input=page.getByLabel('Admin code',{exact:true});
  const unlock=async()=>{await input.fill(code);await input.press('Enter')};
  await press('Activate device');await press('Generate QR code');await input.waitFor();
  assert.equal(await input.getAttribute('type'),'password');
  await input.fill('AB');await input.press('Enter');assert.equal(attempts,0);
  await unlock();await visible('Incorrect admin code');assert.equal(await input.inputValue(),'');
  await unlock();await visible('Try again later');assert.equal(await input.inputValue(),'');
  await unlock();await visible('Waiting for scan');assert.equal(writes,1);
  await press('Revoke code');await unlock();await page.locator('.qr').waitFor({state:'hidden'});assert.equal(writes,0);
  await press('Review update');await press('Publish build 5');await unlock();await visible('Build 5 published');
  assert(published);assert.equal(attempts,5);
 }else if(mode==='ok'){
  await visible('Fleet overview');
  await page.getByRole('button',{name:'Activate device'}).click();
  await page.getByRole('button',{name:'Generate QR code'}).click();
  await visible('Waiting for scan');assert.equal(writes,1);
  await page.clock.fastForward(30*60*1000+2000);
  await visible('Management session expired');
  assert.equal(await page.locator('dialog[open],.qr').count(),0);
 }else{
  await visible(mode==='expired'?'Management session expired':'Management link unavailable');
  if(!['viewer','expired'].includes(mode))assert.equal(reads,0);
  assert.equal(await page.locator('[data-action=generate],#view table').count(),0);
 }
 assert.equal(exchanges,mode==='invalid'||mode==='launcher'?0:1);
 assert(page.url()===origin);
 const stored=await page.evaluate(()=>JSON.stringify([document.body.innerHTML,localStorage,sessionStorage,history.state,document.cookie]));
 assert(!stored.includes(synthetic)&&!stored.includes(session));
 assert.deepEqual(errors,[]);
 await page.close();
}
(async()=>{
 const browser=await chromium.launch({channel:process.platform==='win32'?'msedge':undefined,headless:true});
 try{for(const mode of ['code','launcher','invalid','bad','malformed','viewer','expired','ok'])await test(browser,mode);console.log('Management link tests passed')}
 finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
