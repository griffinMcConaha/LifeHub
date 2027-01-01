// Opt-in home task packs: preview editing, stable provenance and explicit overlap acknowledgement.
import assert from 'node:assert/strict';
import { chromium, webkit } from 'playwright';
const base=(process.env.BASE_URL??'http://localhost:5249').replace(/\/$/,'');
const engine=process.env.BROWSER==='webkit'?'webkit':'chromium';
const browser=await(engine==='webkit'?webkit:chromium).launch();
const resetKeys=['reset-entry','reset-bedroom','reset-desk','reset-kitchen'];
const ordinary=[['counter','Reset kitchen counters','Kitchen'],['fridge','Check leftovers and wipe the fridge','Kitchen'],['bath','Clean bathroom surfaces','Bathroom'],['laundry','Put clean clothes away','Bedroom']];
try{
 for(const width of[390,1280]){
  const index=(engine==='webkit'?2:0)+(width===1280?1:0);
  const context=await browser.newContext({viewport:{width,height:900},isMobile:width<600,hasTouch:true,colorScheme:width<600?'dark':'light',reducedMotion:'reduce'});
  const page=await context.newPage();
  await page.goto(base+'/account/login');await page.waitForLoadState('networkidle');await page.fill('#email','demo@lifehub.example');await page.fill('#password','vinyl-demo-2026');await page.click('button[type=submit]');await page.waitForURL(u=>!u.pathname.startsWith('/account/login'));await page.waitForLoadState('networkidle');
  const open=async(pack)=>{await page.getByRole('button',{name:'Choose task pack',exact:true}).click();await page.locator('#home-pack-picker').waitFor();await page.selectOption('#home-pack-picker',pack);};
  const item=key=>page.locator(`[aria-labelledby="pack-title-${key}"]`);
  const heading=key=>page.locator(`#pack-title-${key}`);
  await page.goto(base+'/lifeos/home');await page.waitForLoadState('networkidle');
  await page.locator('.home-controls').getByRole('combobox',{name:/^Room/}).selectOption('Kitchen');
  await open('reset');
  const reset=item(resetKeys[index]);await reset.waitFor();
  assert.equal(await page.locator('.home-pack-select:checked').count(),0,'nothing preselected');
  assert.equal(await page.getByRole('button',{name:'Add selected tasks',exact:true}).isDisabled(),true);
  await reset.locator('.home-pack-edit summary').click();
  assert.equal(await reset.getByLabel('Due date (optional)',{exact:true}).inputValue(),'','one-time work starts without a deadline');
  const title=`Pack preview ${engine} ${width} ${Date.now()}`;
  await reset.getByLabel('Name',{exact:true}).fill(title);await heading(resetKeys[index]).filter({hasText:title}).waitFor();
  await reset.getByLabel('Minutes',{exact:true}).fill('25');await reset.locator('.home-pack-select').check();
  await page.getByRole('button',{name:'Add selected tasks',exact:true}).click();await page.locator('#home-pack-picker').waitFor({state:'hidden'});
  const created=page.locator('.home-list li',{hasText:title});await created.waitFor();
  assert.equal(await page.locator('.home-controls').getByRole('combobox',{name:/^Room/}).inputValue(),'','new pack work is visible across rooms');
  assert.match(await created.innerText(),/No due date/);assert.equal(await created.count(),1);
  await open('reset');await item(resetKeys[index]).waitFor();
  assert.equal(await item(resetKeys[index]).locator('.home-pack-select').isDisabled(),true,'renamed pack item stays tracked');
  assert.match(await item(resetKeys[index]).innerText(),/Already added/);
  await page.getByRole('dialog').getByRole('button',{name:'Cancel',exact:true}).click();
  // A manually captured equivalent must be reviewed, even without a pack marker.
  const[key,name,room]=ordinary[index];
  await page.getByRole('button',{name:'Add chore',exact:true}).click();await page.fill('#te-title',name);await page.getByRole('dialog').getByRole('button',{name:/^List/}).click();await page.fill('#te-room',room);await page.getByRole('button',{name:'Add task',exact:true}).click();await page.locator('#te-title').waitFor({state:'hidden'});
  await open('everyday');const overlapping=item(key);await overlapping.waitFor();
  await overlapping.getByText('LifeOS task:',{exact:false}).first().waitFor();
  await overlapping.locator('.home-pack-select').check();
  const acknowledge=overlapping.locator('.home-pack-ack input');await acknowledge.waitFor();
  assert.equal(await page.getByRole('button',{name:'Add selected tasks',exact:true}).isDisabled(),true,'possible overlaps cannot be added without review');
  await acknowledge.check();await page.waitForFunction(()=>[...document.querySelectorAll('button')].find(b=>b.textContent==='Add selected tasks')?.disabled===false);
  await overlapping.locator('.home-pack-edit summary').click();
  await overlapping.getByLabel('Minutes',{exact:true}).fill('12');await overlapping.getByLabel('Name',{exact:true}).focus();
  await page.waitForFunction(key=>document.querySelector(`[aria-labelledby="pack-title-${key}"] .home-pack-ack input`)?.checked===false,key);
  const distinct=`Separate ${engine} ${width} chore ${Date.now()}`;
  await overlapping.getByLabel('Name',{exact:true}).fill(distinct);await heading(key).filter({hasText:distinct}).waitFor();
  assert.equal(await overlapping.locator('.home-pack-ack').count(),0,'changing the task clears stale acknowledgement and updates matches');
  await page.getByRole('button',{name:'Add selected tasks',exact:true}).click();await page.locator('#home-pack-picker').waitFor({state:'hidden'});
  await page.locator('.home-list li',{hasText:distinct}).waitFor();
  // Previewing is read-only; a cancel never adds the selected one-off.
  await open('reset');assert.equal(await page.locator('.home-pack-select:checked').count(),0);
  assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1),'no horizontal page overflow');
  assert.ok(await page.getByRole('dialog').evaluate(el=>el.scrollWidth<=el.clientWidth+1),'no horizontal sheet overflow');
  await page.getByRole('dialog').getByRole('button',{name:'Cancel',exact:true}).click();
  console.log(`${engine} ${width}: opt-in packs, editable undated resets, renamed-item dedupe, overlap acknowledgement and responsive sheet passed`);
  await context.close();
 }
}finally{await browser.close();}
