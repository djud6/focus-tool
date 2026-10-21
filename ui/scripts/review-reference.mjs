import { fileURLToPath } from 'node:url';
import { chromium } from '@playwright/test';
import { mkdirSync, writeFileSync } from 'node:fs';
process.chdir(fileURLToPath(new URL('..', import.meta.url)));
const browser = await chromium.launch({headless:true,channel:process.env.REVIEW_BROWSER_CHANNEL ?? 'chrome'});
const page = await browser.newPage({viewport:{width:1280,height:1000}});
await page.goto(new URL('../../frontend design/Follow-Through-standalone.html', import.meta.url).href);
await page.waitForTimeout(1500);
mkdirSync('review-artifacts',{recursive:true});
for (const tab of ['NOW','TIMER','CALENDAR','RULES','NEW RULE','LOCK','INSIGHT','BLOCK PAGE']) {
 await page.getByText(tab,{exact:true}).first().click();
 await page.screenshot({path:`review-artifacts/reference-${tab.toLowerCase().replaceAll(' ','-')}.png`,fullPage:true});
 writeFileSync(`review-artifacts/reference-${tab.toLowerCase().replaceAll(' ','-')}.txt`,await page.locator('body').innerText());
}
await browser.close();
