// Walks every screen of the UI against fixture data, in light and dark, and saves
// screenshots to review-artifacts/. Never calls the real service. Needs `npm run dev`.
//   node scripts/review-ui.mjs [light|dark] [idle|focus|onboard]
import { chromium } from '@playwright/test';
import { mkdirSync } from 'node:fs';
const out = 'review-artifacts';
mkdirSync(out, { recursive: true });
const theme = process.argv[2] || 'light';
const mode = process.argv[3] || 'idle';
const pad = n => String(n).padStart(2, '0');
const ymd = x => `${x.getFullYear()}-${pad(x.getMonth() + 1)}-${pad(x.getDate())}`;
const d = new Date(); const today = ymd(d);
const h = d.getHours();
const at = (dh, m = 0) => `${pad(Math.max(0, Math.min(23, h + dh)))}:${pad(m)}`;
const day = ['sunday', 'monday', 'tuesday', 'wednesday', 'thursday', 'friday', 'saturday'][d.getDay()];
const plusDays = n => { const x = new Date(); x.setDate(x.getDate() + n); return ymd(x); };
const social = ["instagram.com", "tiktok.com", "x.com", "twitter.com", "facebook.com", "snapchat.com", "reddit.com", "threads.net", "pinterest.com", "tumblr.com"];
const video = ["youtube.com", "netflix.com", "twitch.tv", "primevideo.com", "disneyplus.com", "hulu.com", "max.com", "crunchyroll.com", "kick.com"];
const tasks = [
  { id: 't1', date: today, title: 'Finish the stats problem set', status: 'planned', createdAtUtc: '', estimateMinutes: 50, dueDate: null },
  { id: 't2', date: today, title: 'Essay outline for climate policy', status: 'planned', createdAtUtc: '', estimateMinutes: 240, dueDate: plusDays(2) },
  { id: 't3', date: today, title: 'Read ch 4 for psych', status: 'completed', createdAtUtc: '', estimateMinutes: 45, dueDate: null },
  { id: 't4', date: today, title: 'Email prof Lee about the lab', status: 'planned', createdAtUtc: '', estimateMinutes: 10, dueDate: null },
];
const plan = [
  { start: at(-2), end: at(-2, 50), kind: 'focus', title: 'Read ch 4 for psych', taskId: 't3' },
  { start: at(-2, 50), end: at(-1), kind: 'break', title: 'Break' },
  { start: at(-1), end: at(0), kind: 'event', title: 'CS 220 Lecture' },
  { start: at(1), end: at(1, 50), kind: 'focus', title: 'Finish the stats problem set', taskId: 't1' },
  { start: at(1, 50), end: at(2), kind: 'break', title: 'Break' },
  { start: at(2), end: at(2, 50), kind: 'focus', title: 'Essay outline for climate policy', taskId: 't2' },
  { start: at(3), end: at(4, 15), kind: 'event', title: 'STAT 130 Lecture' },
];
const rules = { version: 'v1', savedAtUtc: null, rules: [
  { id: 'r1', kind: 'website', pattern: 'youtube.com', tier: 'scheduled', windows: [{ day: 'monday', start: '00:00', end: '12:00' }, { day: 'monday', start: '13:00', end: '15:00' }, { day: 'monday', start: '17:00', end: '00:00' }], safeSearch: false, tameYouTube: true, createdAtUtc: '' },
  { id: 'r2', kind: 'website', pattern: 'reddit.com', tier: 'blocked', windows: [], safeSearch: false, tameYouTube: false, createdAtUtc: '' },
] };
const recurring = [
  { id: 'e1', title: 'CS 220 Lecture', day, start: at(-1), end: at(0) },
  { id: 'e2', title: 'STAT 130 Lecture', day, start: at(3), end: at(4, 15) },
  { id: 'e3', title: 'Psych seminar', day: 'tuesday', start: '14:00', end: '15:30' },
];
const breaks = { state: 'idle', planned: false, reason: null, waitRemainingSeconds: null, remainingSeconds: null, takenInLastSevenDays: 1, nextWaitMinutes: 10, nextWaitUntilLocal: null, earliestPlannedStartLocal: `${today}T${at(1)}:00`, settings: { lengthMinutes: 30, waitMinutes: [0, 10, 30, 40, 60, 120, 120, 120, null] }, pendingSettings: null, pendingSettingsEffectiveAtLocal: null };
const unlock = [{ id: 'u1', requestedAtTrustedUtc: null, effectiveAtLocal: `${plusDays(1)}T06:00:00`, elapsedSeconds: 3600, requiredSeconds: 21600, countdownRunning: true, classification: { outcome: 'loosening', appliesImmediately: false, requiresWait: true, reasons: [{ kind: 'ruleRemoved', target: 'website:reddit.com', description: 'reddit.com would no longer be blocked.', severity: 'loosening' }] } }];
const daily = Array.from({ length: 7 }, (_, i) => ({ date: plusDays(i - 6), tasksPlanned: 4, tasksCompleted: i % 3 + 1, blocksTriggered: i % 4, unlockRequestsOpened: 0, unlockRequestsAbandoned: 0, tamperEvents: 0, pomodoroSessionsCompleted: i % 3 + 1 }));
const sessions = mode === 'focus'
  ? [{ id: 's1', startedAtUtc: new Date(Date.now() - 12 * 60000).toISOString(), plannedMinutes: 50, phase: 'work', outcome: 'running', taskId: 't1' }]
  : [{ id: 's0', startedAtUtc: new Date(Date.now() - 3 * 3600e3).toISOString(), endedAtUtc: new Date(Date.now() - 3 * 3600e3 + 48 * 60e3).toISOString(), plannedMinutes: 50, phase: 'work', outcome: 'completed', taskId: 't3' }];
const focus = { patterns: [...social, ...video], activeUntilUtc: mode === 'focus' ? new Date(Date.now() + 38 * 60000).toISOString() : null, activePatterns: mode === 'focus' ? [...social, ...video] : [] };
const status = { enforcementActive: true, enforcementSwitchable: true, trustedTime: 'trusted', effectiveTimeZone: 'UTC', serviceVersion: '0.9.0', extensions: { edgeLastSeenUtc: new Date().toISOString(), chromeLastSeenUtc: null } };
const routes = [
  [/\/api\/status/, status], [/\/api\/focus/, focus], [/\/api\/pomodoro\/sessions/, sessions], [/\/api\/tasks/, tasks],
  [/\/api\/plan\/draft/, { blocks: plan.slice(3), unplaced: [{ taskId: 't9', title: 'Laundry', minutes: 20 }] }], [/\/api\/plan/, plan],
  [/\/api\/calendar\/recurring/, recurring], [/\/api\/calendar\/events/, []],
  [/\/api\/rules\/classify/, { outcome: 'tightening', appliesImmediately: true, requiresWait: false, effectiveAtLocal: null, reasons: [{ kind: 'timeClosed', target: 'website:twitch.tv', description: 'twitch.tv becomes blocked Mon–Fri 09:00–17:00.', severity: 'tightening' }] }],
  [/\/api\/rules/, rules], [/\/api\/unlock-requests/, unlock], [/\/api\/breaks\/planned/, []], [/\/api\/breaks/, breaks],
  [/\/api\/insight\/daily/, daily],
  [/\/api\/insight\/trends/, { from: '', to: '', completionRate: { points: [{ periodStart: '', value: .6 }, { periodStart: '', value: .7 }] }, blockerReliance: { points: [{ periodStart: '', value: 14 }, { periodStart: '', value: 9 }] } }],
  [/\/api\/intake\/ai/, { configured: false, provider: null, model: null }],
  [/\/api\/intake/, { source: 'ai', notice: null, events: [], tasks: [{ title: 'Finish the stats problem set', estimateMinutes: 50 }, { title: 'Essay outline for climate policy', estimateMinutes: 240, dueDate: plusDays(2) }, { title: 'Email prof Lee', estimateMinutes: 10 }] }],
];

const b = await chromium.launch({ channel: process.env.REVIEW_BROWSER_CHANNEL ?? 'chrome' });
const ctx = await b.newContext({ viewport: { width: 1360, height: 900 }, colorScheme: theme });
await ctx.addInitScript(onb => { localStorage.setItem('follow-through.prefs', JSON.stringify({ onboarded: onb, theme: 'system' })); }, mode !== 'onboard');
const p = await ctx.newPage();
p.on('pageerror', e => console.log('PAGEERROR', e.message));
p.on('console', m => { if (m.type() === 'error') console.log('CONSOLE', m.text().slice(0, 200)); });
await p.route('**/api/**', r => {
  const u = r.request().url();
  const hit = routes.find(([re]) => re.test(u));
  r.fulfill({ status: hit ? 200 : 404, contentType: 'application/json', body: JSON.stringify(hit ? hit[1] : { title: 'nope', status: 404 }) });
});
await p.goto('http://localhost:5174/');
await p.waitForTimeout(1200);
const shot = async n => { await p.waitForTimeout(500); await p.screenshot({ path: `${out}/${theme}-${mode}-${n}.png`, fullPage: true }); };
const nav = name => p.locator('nav').getByRole('button', { name, exact: true }).click();
try {
  if (mode === 'onboard') {
    await shot('1'); await p.getByRole('button', { name: /Get started/ }).click(); await shot('2');
    await p.getByRole('button', { name: /Continue|later/ }).click(); await shot('3');
  } else if (mode === 'focus') {
    await shot('today');
  } else {
    await shot('today');
    await nav('Plan'); await shot('plan1');
    await p.getByLabel('Brain dump').fill('finish the stats problem set\nessay outline, due friday\nemail prof lee 10m');
    await p.getByRole('button', { name: 'Turn into tasks' }).click(); await shot('plan2');
    await p.getByRole('button', { name: 'Looks good, plan my day' }).click(); await shot('plan3');
    await p.getByRole('tab', { name: 'Week' }).click(); await shot('week');
    await p.getByRole('tab', { name: 'Import a timetable' }).click(); await shot('import');
    await p.getByRole('tab', { name: 'Deadlines' }).click(); await shot('deadlines');
    await nav('Focus'); await shot('focus');
    await p.getByRole('button', { name: 'Add a rule' }).click(); await p.getByLabel('Site or app').fill('twitch.tv'); await shot('rule');
    await nav('Focus'); await p.getByRole('tab', { name: 'Breaks' }).click(); await shot('breaks');
    await p.getByRole('tab', { name: /Pending/ }).click(); await shot('changes');
    await nav('Insights'); await shot('insights');
    await p.locator('aside').getByRole('button', { name: 'Settings', exact: true }).click(); await shot('settings');
    await nav('Today'); await p.keyboard.press('Control+k'); await p.keyboard.type('block twitch 9-5'); await shot('palette'); await p.keyboard.press('Escape');
    await p.getByRole('button', { name: /^Start$/ }).first().click(); await shot('prestart'); await p.keyboard.press('Escape');
    await p.keyboard.press('Control+Shift+Space'); await p.keyboard.type('laundry 20m /tomorrow'); await shot('capture');
  }
} catch (e) { console.log('STEP FAILED', e.message.split('\n')[0]); await shot('failure'); }
await b.close();
