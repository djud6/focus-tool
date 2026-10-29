import { chromium, expect } from '@playwright/test';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
process.chdir(fileURLToPath(new URL('..', import.meta.url)));
const api='http://127.0.0.1:47811';
const children=[];
let browser;
let output='';
function start(command,args) {
 const child=spawn(command,args,{cwd:process.cwd(),windowsHide:true,stdio:['pipe','pipe','pipe']});
 child.stdout.on('data',data=>{output+=data});child.stderr.on('data',data=>{output+=data});
 children.push(child);return child;
}
async function ready(url,headers={}) {
 const until=Date.now()+60000;
 while(Date.now()<until) {
  try { if((await fetch(url,{headers})).ok)return; } catch {}
  if(children.some(child=>child.exitCode!==null))throw new Error(output);
  await new Promise(resolve=>setTimeout(resolve,250));
 }
 throw new Error('Review host did not start: '+output);
}
try {
 // Check before starting so an existing process cannot be mistaken for our host.
 for(const port of [47811,5175]) {
  try { await fetch(`http://127.0.0.1:${port}`,{signal:AbortSignal.timeout(500)});throw new Error(`Port ${port} is already in use.`); }
  catch(e) { if(e.message.includes('already in use'))throw e; }
 }
 start('dotnet',['integration/Backend/bin/Debug/net10.0/Backend.dll']);
 await ready(api+'/api/breaks',{Authorization:'Bearer review-only'});
 start(process.execPath,['node_modules/vite/bin/vite.js','--host','127.0.0.1','--port','5175']);
 await ready('http://127.0.0.1:5175');
 browser=await chromium.launch({channel:process.env.REVIEW_BROWSER_CHANNEL??'chrome',headless:true});
 const page=await browser.newPage({timezoneId:'America/New_York'});
 const errors=[];const requests=[];
 page.on('pageerror',e=>errors.push(e.message));
 await page.route('**/*',async route=>{
  const request=route.request();const path=new URL(request.url()).pathname;
  if(path.startsWith('/api/breaks')) {
   requests.push({path,method:request.method()});
   const response=await route.fetch({url:api+path,headers:{...request.headers(),authorization:'Bearer review-only'}});
   return route.fulfill({response});
  }
  if(path.startsWith('/api/')||path.startsWith('/ext/')) {
   requests.push({path,method:request.method()});
   const fixtures={
    '/api/status':{enforcementActive:false,trustedTime:'untrusted',effectiveTimeZone:'America/New_York',serviceVersion:'integration'},
    '/api/uninstall':{state:'none',elapsedSeconds:0,requiredSeconds:86400,timeConfirmedOnline:false},
    '/ext/plan':{blockedWebsites:[],safeSearchWebsites:[]},
    '/api/focus':{patterns:[],activeUntilUtc:null,activePatterns:[]},
    '/api/rules':{rules:[],version:'fixture',savedAtUtc:null},
    '/api/intake/ai':{configured:false,provider:null,model:null},
   };
   return route.fulfill({json:fixtures[path]??[]});
  }
  return route.continue();
 });
 await page.addInitScript(()=>localStorage.setItem('follow-through.prefs',JSON.stringify({onboarded:true})));
 await page.goto('http://127.0.0.1:5175',{waitUntil:'domcontentloaded',timeout:90000});
 await page.getByRole('navigation').getByRole('button',{name:'Focus',exact:true}).click();
 await page.getByRole('tab',{name:'Breaks'}).click();
 const reason=()=>page.getByLabel("What's it for?",{exact:true});
 const take=()=>page.getByRole('button',{name:/^(Start|Request) break$/});
 await reason().fill('First integration rest');
 await page.getByLabel('Minutes',{exact:true}).fill('15');
 await take().click();
 await expect(page.getByRole('button',{name:'End break early'})).toBeVisible();
 await fetch(api+'/__review/advance/605',{method:'POST',headers:{Authorization:'Bearer review-only'}});
 await expect(page.getByText('Five minutes or less left.',{exact:false})).toBeVisible({timeout:12000});
 await page.getByRole('button',{name:'End break early'}).click();
 await expect(reason()).toBeVisible();
 await reason().fill('Second integration rest');
 await take().click();
 await expect(page.getByRole('button',{name:'Cancel request'})).toBeVisible();
 await page.getByRole('button',{name:'Cancel request'}).click();
 await expect(reason()).toBeVisible();
 // A waiting break must start and expire by service state, without an end click.
 await reason().fill('Automatic expiry integration rest');
 await page.getByLabel('Minutes',{exact:true}).fill('1');
 await take().click();
 await expect(page.getByRole('button',{name:'Cancel request'})).toBeVisible();
 await fetch(api+'/__review/advance/601',{method:'POST',headers:{Authorization:'Bearer review-only'}});
 await expect(page.getByRole('button',{name:'End break early'})).toBeVisible({timeout:12000});
 await fetch(api+'/__review/advance/61',{method:'POST',headers:{Authorization:'Bearer review-only'}});
 await expect(reason()).toBeVisible({timeout:12000});
 const state=await (await fetch(api+'/api/breaks',{headers:{Authorization:'Bearer review-only'}})).json();
 const startLocal=state.earliestPlannedStartLocal.slice(0,16);
 const endLocal=new Date(new Date(startLocal+'Z').getTime()+30*60000).toISOString().slice(0,16);
 await page.getByLabel('Starts',{exact:true}).fill(startLocal);
 await page.getByLabel('Ends',{exact:true}).fill(endLocal);
 await page.getByLabel('Note',{exact:true}).fill('Planned integration rest');
 await page.getByRole('button',{name:'Book break'}).click();
 await expect(page.getByText('Planned integration rest',{exact:false})).toBeVisible();
 await page.getByRole('button',{name:'Cancel',exact:true}).click();
 await expect(page.getByText('Planned integration rest',{exact:false})).toHaveCount(0);
 await page.getByRole('button',{name:'Break settings'}).click();
 await page.getByLabel('Break length in minutes').fill('20');
 await page.getByRole('button',{name:'Save',exact:true}).click();
 await expect(page.getByText('Break length saved.',{exact:true})).toBeVisible();
 await page.getByLabel('Break length in minutes').fill('40');
 await page.getByRole('button',{name:'Save',exact:true}).click();
 await expect(page.getByText('Longer breaks start',{exact:false})).toBeVisible();
 const final=await (await fetch(api+'/api/breaks',{headers:{Authorization:'Bearer review-only'}})).json();
 expect(final.settings.lengthMinutes).toBe(20);
 expect(final.pendingSettings.lengthMinutes).toBe(40);
 expect(requests.some(r=>r.path==='/api/lock')).toBe(false);
 expect(errors).toEqual([]);
 console.log('PASS: real breaks endpoints through the UI: request, five-minute warning, end early, automatic expiry, escalating wait, cancel, book/cancel planned rest, instant tightening and pending loosening. No deprecated lock calls.');
} finally {
 await browser?.close();
 try { await fetch(api+'/__review/stop',{method:'POST',headers:{Authorization:'Bearer review-only'},signal:AbortSignal.timeout(3000)}); } catch {}
 await new Promise(resolve=>setTimeout(resolve,1000));
 // Only terminate the exact child processes this script started.
 for(const child of children.reverse())if(child.exitCode===null)child.kill();
}
