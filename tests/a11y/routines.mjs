// Explicit routine activation, editable schedules, idempotency and stopped history.
import assert from 'node:assert/strict';
import { chromium, webkit } from 'playwright';
const base=(process.env.BASE_URL??'http://localhost:5249').replace(/\/$/,'');
const engine=process.env.BROWSER==='webkit'?'webkit':'chromium';
const browser=await(engine==='webkit'?webkit:chromium).launch();
try { for(const width of [390,1280]) {
 const context=await browser.newContext({viewport:{width,height:900},isMobile:width<600,hasTouch:true,colorScheme:width<600?'dark':'light',reducedMotion:'reduce'});
 const page=await context.newPage();
 await page.goto(base+'/account/login');await page.waitForLoadState('networkidle');await page.fill('#email','demo@lifehub.example');await page.fill('#password','vinyl-demo-2026');await page.click('button[type=submit]');await page.waitForURL(u=>!u.pathname.startsWith('/account/login'));
 await page.goto(base+'/lifeos/tasks');await page.waitForLoadState('networkidle');
 const sheet=page.getByRole('dialog');
 const open=async()=>{await page.getByRole('button',{name:'Set up automatic tasks',exact:true}).click();await page.locator('#routine-group').waitFor();};
 await open();assert.equal(await sheet.locator('.routine-select:checked').count(),0);assert.equal(await sheet.getByRole('button',{name:'Create selected routines',exact:true}).isDisabled(),true);
 await sheet.getByRole('button',{name:'Cancel',exact:true}).click();await sheet.waitFor({state:'hidden'});await open();
 await page.locator('#routine-group').selectOption('admin');
 const available=sheet.locator('.home-pack-item').filter({has:page.locator('.routine-select:not([disabled])')});
 const item=available.first();const key=await item.getAttribute('aria-labelledby');const title=await item.locator('.check-row').first().innerText();
 await item.locator('.routine-select').check();await item.locator('.routine-adjust summary').click();await item.getByLabel('First due date', {exact:true}).fill('2099-04-15');await item.getByRole('combobox', {name:/^Repeat unit/}).focus();
 await item.filter({hasText:'2099'}).waitFor();
 await sheet.getByRole('button',{name:'Create selected routines',exact:true}).click();await sheet.waitFor({state:'hidden'});
 await page.getByRole('searchbox',{name:'Find a task',exact:true}).fill(title);
 const row=page.locator('.task-workspace-row',{has:page.getByRole('button',{name:title,exact:true})});await row.waitFor();assert.match(await row.innerText(),/2099/);assert.match(await row.innerText(),/Monthly|Weekly|Every|each|week|month/i);
 await row.getByRole('button',{name:title,exact:true}).click();await page.waitForFunction(()=>document.activeElement?.id==='te-title');
 const renamed=`Routine ${engine} ${width} ${Date.now()}`;await page.fill('#te-title',renamed);await sheet.getByRole('button',{name:'Save',exact:true}).click();await sheet.waitFor({state:'hidden'});
 await page.getByRole('searchbox',{name:'Find a task',exact:true}).fill('');await open();await page.locator('#routine-group').selectOption('admin');
 const tracked=sheet.locator(`[aria-labelledby="${key}"]`);assert.equal(await tracked.locator('.routine-select').isDisabled(),true,'renaming does not allow setup replay');
 await tracked.getByRole('button',{name:/^Open existing task/}).click();await page.waitForFunction(()=>document.activeElement?.id==='te-title');assert.equal(await page.locator('#te-title').inputValue(),renamed);
 await sheet.getByRole('button',{name:/^Repeat/}).click();await sheet.getByRole('button',{name:'Stop recurring…',exact:true}).click();await page.getByRole('button',{name:'Stop this series',exact:true}).click();await page.locator('#te-title').waitFor({state:'hidden'});
 await open();await page.locator('#routine-group').selectOption('admin');assert.equal(await sheet.locator(`[aria-labelledby="${key}"] .routine-select`).isDisabled(),true,'stopped series cannot restart through setup');
 await sheet.getByRole('button',{name:'Select recommended',exact:true}).click();assert.equal(await sheet.locator(`[aria-labelledby="${key}"] .routine-select`).isChecked(),false);
 assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1),'no horizontal overflow');
 await sheet.getByRole('button',{name:'Cancel',exact:true}).click();
 console.log(`${engine} ${width}: explicit routine preview, schedule adjustment, activation, rename identity and stopped-history replay guard passed`);
 await context.close();
} } finally {await browser.close();}
