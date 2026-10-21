import { fileURLToPath } from 'node:url';
import { createRequire } from 'node:module';
import { chromium } from '@playwright/test';
import { mkdirSync, readFileSync } from 'node:fs';
process.chdir(fileURLToPath(new URL('..', import.meta.url)));
const browser = await chromium.launch({headless:true,channel:process.env.REVIEW_BROWSER_CHANNEL ?? 'chrome'});
const page = await browser.newPage({viewport:{width:1280,height:1000}});
const errors=[];
page.on('pageerror',e=>errors.push(e.message));
const date = new Date().toISOString().slice(0,10);
const tasks = [{id:'task-1',date,title:'Validate the extension update feed',status:'planned',createdAtUtc:new Date().toISOString()},{id:'task-2',date,title:'Review the rule schedule',status:'completed',createdAtUtc:new Date().toISOString()}];
const rules=[{id:'rule-1',kind:'website',pattern:'youtube.com',tier:'scheduled',windows:[{day:'tuesday',start:'18:00',end:'22:00'}],safeSearch:false,tameYouTube:true,createdAtUtc:new Date().toISOString()},{id:'rule-2',kind:'website',pattern:'blocked.example',tier:'permanent',windows:[],safeSearch:false,tameYouTube:false,createdAtUtc:new Date().toISOString()}];
const breaks={state:'idle',planned:false,reason:null,waitRemainingSeconds:null,remainingSeconds:null,takenInLastSevenDays:1,nextWaitMinutes:10,nextWaitUntilLocal:null,earliestPlannedStartLocal:'2026-10-22T06:00:00',settings:{lengthMinutes:30,waitMinutes:[0,10,30,40,60,120,120,120,null]},pendingSettings:null,pendingSettingsEffectiveAtLocal:null};
const fixtures={
 '/api/status':{enforcementActive:true,trustedTime:'trusted',effectiveTimeZone:'America/New_York',serviceVersion:'review'},
 '/api/rules':{rules,version:'review',savedAtUtc:null},'/api/rules/classify':{outcome:'loosening',appliesImmediately:false,requiresWait:true,effectiveAtLocal:'2026-10-22T06:00:00',reasons:[]},'/api/tasks':tasks,
 '/api/unlock-requests':[], '/api/lock':{codeIsSet:true,editWindowOpen:false},
 '/api/uninstall':{state:'none',elapsedSeconds:0,requiredSeconds:86400,timeConfirmedOnline:true},
 '/api/pomodoro/sessions':[{id:'s-1',taskId:'task-2',phase:'work',plannedMinutes:25,startedAtUtc:new Date(Date.now()-3600000).toISOString(),outcome:'completed'}],
 '/api/calendar/events':[{id:'e-1',title:'Deep work',startsAt:date+'T09:00:00',endsAt:date+'T10:00:00',allDay:false}], '/api/insight/daily':[{date,tasksPlanned:5,tasksCompleted:3,pomodoroSessionsCompleted:2,blocksTriggered:6,unlockRequestsOpened:1,unlockRequestsAbandoned:0,tamperEvents:0}],
 '/api/insight/trends':{completionRate:{points:[.48,.41,.55,.52,.46,.61,.58,.54,.66,.63,.59,.71].map((value,i)=>({periodStart:`2026-08-${String(i+1).padStart(2,'0')}`,value,sampleSize:20}))},blockerReliance:{points:[44,38,36,31,34,29,27,30,26,24,25,23].map((value,i)=>({periodStart:`2026-08-${String(i+1).padStart(2,'0')}`,value,sampleSize:7}))}},
 '/ext/plan':{blockedWebsites:['youtube.com','blocked.example'],safeSearchWebsites:[]},
 '/api/breaks':breaks,'/api/breaks/planned':[],
};
await page.route('**/*',route=>{
 const path=new URL(route.request().url()).pathname;
 if (path.startsWith('/api/') || path.startsWith('/ext/') || path.startsWith('/api/breaks')) return route.fulfill({json:fixtures[path]??[]});
 return route.continue();
});
await page.goto('http://127.0.0.1:5174');
await page.locator('.task-title').first().waitFor();
mkdirSync('review-artifacts',{recursive:true});
for (const tab of ['now','timer','calendar','rules','new rule','lock','insight','breaks']) {
 await page.getByRole('navigation').getByRole('button',{name:tab,exact:true}).click();
 await page.waitForTimeout(150);
 await page.screenshot({path:`review-artifacts/app-${tab.replaceAll(' ','-')}.png`,fullPage:true});
 console.log(tab, 'overflow:',await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth));
}
await page.setViewportSize({width:390,height:844});
for(const tab of ['now','calendar','rules','breaks']) {
 await page.getByRole('navigation').getByRole('button',{name:tab,exact:true}).click();
 await page.screenshot({path:`review-artifacts/mobile-${tab}.png`,fullPage:true});
 console.log('mobile',tab,'overflow:',await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth));
}

// Inspect the actual bundled interstitial without changing browser policies.
const {build} = createRequire(new URL('../../extension/package.json', import.meta.url))('esbuild');
await build({entryPoints:['../extension/src/block-page.ts'],outfile:'review-artifacts/block-page.js',bundle:true,format:'esm',target:'chrome120'});
await page.route('**/block-page*', route => {
 const name = new URL(route.request().url()).pathname.slice(1);
 return route.fulfill({body:readFileSync(name.endsWith('.js')?'review-artifacts/'+name:'../extension/src/'+name),contentType:name.endsWith('.html')?'text/html':name.endsWith('.css')?'text/css':'text/javascript'});
});
const hits=[];
await page.route('http://127.0.0.1:47810/ext/blocked', route => {
 hits.push(route.request().postDataJSON());
 return route.fulfill({json:{pattern:'youtube.com',tier:'scheduled',opensAtLocal:'2099-10-22T20:00:00'}});
});
await page.route('http://127.0.0.1:47810/ext/block-counts?*',route=>route.fulfill({json:{today:6,thisWeek:23,fourWeekMean:31}}));
await page.setViewportSize({width:1280,height:1000});
await page.goto('http://127.0.0.1:5174/block-page.html?pattern=youtube.com');
await page.getByText('This visit was recorded.',{exact:true}).waitFor();
await page.screenshot({path:'review-artifacts/app-block-page.png',fullPage:true});
if(JSON.stringify(hits)!==JSON.stringify([{pattern:'youtube.com'}])) throw new Error('Unexpected block recording payload');
if(await page.locator('button,a').count())throw new Error('Interstitial contains an action');
console.log('block page recorded once with pattern only; no dismiss controls');
console.log('page errors',JSON.stringify(errors));

await browser.close();
if(errors.length)process.exitCode=1;
