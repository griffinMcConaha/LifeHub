// Task capture, compact editing, organization and guarded Undo through the real UI.
import assert from 'node:assert/strict';
import { chromium, webkit } from 'playwright';
const base=(process.env.BASE_URL??'http://localhost:5249').replace(/\/$/,'');
const engine=process.env.BROWSER==='webkit'?'webkit':'chromium';
const browser=await(engine==='webkit'?webkit:chromium).launch();
try{for(const width of[390,1280]){
 const context=await browser.newContext({viewport:{width,height:900},isMobile:width<600,hasTouch:true,colorScheme:width<600?'dark':'light',reducedMotion:'reduce'});
 const page=await context.newPage();
 await page.goto(base+'/account/login');await page.waitForLoadState('networkidle');await page.fill('#email','demo@lifehub.example');await page.fill('#password','vinyl-demo-2026');await page.click('button[type=submit]');await page.waitForURL(u=>!u.pathname.startsWith('/account/login'));await page.waitForLoadState('networkidle');
 await page.goto(base+'/lifeos/tasks');await page.waitForLoadState('networkidle');
 const composer=page.locator('.task-composer');const input=page.locator('#task-capture');
 const capture=async title=>{await input.fill(title);await composer.getByRole('button',{name:'Add task',exact:true}).click();await page.waitForFunction(()=>document.querySelector('#task-capture')?.value==='');};
 const row=title=>page.locator('.task-workspace-row',{has:page.getByRole('button',{name:title,exact:true})});
 const panel=async name=>page.getByRole('dialog').getByRole('button',{name:new RegExp('^'+name)}).click();
 const edit=async title=>{await page.getByRole('button',{name:title,exact:true}).click();await page.waitForFunction(()=>document.activeElement?.id==='te-title');};
 const save=async()=>{await page.getByRole('dialog').getByRole('button',{name:'Save',exact:true}).click();await page.locator('#te-title').waitFor({state:'hidden'});};
 const tag=`${engine} ${width} ${Date.now()}`;const first='Capture '+tag;
 assert.equal(await composer.getByRole('combobox',{name:/^Add to/}).inputValue(),'inbox');
 await capture(first);await row(first).waitFor();
 await page.waitForFunction(()=>document.activeElement?.id==='task-capture');
 await edit(first);
 assert.equal(await page.locator('#te-planned').count(),0,'date panel is optional');
 assert.equal(await page.locator('#te-repeat').count(),0,'repeat panel is optional');
 assert.equal(await page.locator('#te-estimate').isVisible(),false,'details start collapsed');
 await panel('When');assert.equal(await page.locator('#te-planned').inputValue(),'');assert.equal(await page.locator('#te-due').inputValue(),'');
 await page.fill('#te-due','2099-04-15');
 const title='Organized '+tag;await page.fill('#te-title',title);await page.fill('#te-notes','Keep the hidden fields');
 await page.locator('.task-editor-details summary').click();await page.fill('#te-estimate','23');await page.selectOption('#te-priority','High');
 const goal=await page.locator('#te-goal option').evaluateAll(options=>options.find(o=>o.value)?.value??'');if(goal)await page.selectOption('#te-goal',goal);
 await panel('List');const project=await page.locator('#te-destination optgroup[label=Projects] option').first().getAttribute('value');assert.ok(project);await page.selectOption('#te-destination',project);
 await panel('Repeat');await page.selectOption('#te-repeat','Month');await page.fill('#te-every','3');await page.selectOption('#te-from','Completion');await save();
 await page.getByRole('link',{name:/^Lists/}).click();await page.getByRole('searchbox',{name:'Find a task',exact:true}).fill(title);await row(title).waitFor();
 // Rename alone must keep fields in unopened panels.
 await edit(title);const renamed='Renamed '+tag;await page.fill('#te-title',renamed);await save();
 await page.getByRole('searchbox',{name:'Find a task',exact:true}).fill(renamed);await edit(renamed);
 assert.equal(await page.locator('#te-notes').inputValue(),'Keep the hidden fields');
 await page.locator('.task-editor-details summary').click();assert.equal(await page.locator('#te-estimate').inputValue(),'23');assert.equal(await page.locator('#te-priority').inputValue(),'High');assert.equal(await page.locator('#te-goal').inputValue(),goal);
 await panel('List');assert.equal(await page.locator('#te-destination').inputValue(),project);
 await panel('Repeat');assert.equal(await page.locator('#te-repeat').inputValue(),'Month');assert.equal(await page.locator('#te-every').inputValue(),'3');assert.equal(await page.locator('#te-from').inputValue(),'Completion');
 await panel('When');assert.equal(await page.locator('#te-due').inputValue(),'2099-04-15');await page.getByRole('dialog').getByRole('button',{name:'Cancel',exact:true}).click();
 // Scheduling is separate from the deadline; Undo returns the old plan.
 await row(renamed).getByRole('button',{name:/^Plan\b/}).click();await page.getByRole('dialog').getByRole('button',{name:'Tomorrow',exact:true}).click();await page.getByRole('dialog').waitFor({state:'hidden'});
 assert.match(await row(renamed).innerText(),/2099/);await page.getByRole('button',{name:'Undo',exact:true}).click();await row(renamed).getByRole('button',{name:/^Plan\b/}).waitFor();
 await row(renamed).getByRole('button',{name:/^Move\b/}).click();await page.getByRole('dialog').getByRole('combobox',{name:/^Destination/}).selectOption('area:Work');await page.getByRole('dialog').getByRole('button',{name:'Move tasks',exact:true}).click();await page.getByRole('dialog').waitFor({state:'hidden'});assert.match(await row(renamed).innerText(),/Work/);await page.getByRole('button',{name:'Undo',exact:true}).click();
 await edit(renamed);await panel('List');assert.equal(await page.locator('#te-destination').inputValue(),project);await page.getByRole('dialog').getByRole('button',{name:'Cancel',exact:true}).click();
 // Bulk organization and one Undo restore both captures.
 await page.getByRole('link',{name:/^Inbox/}).click();await page.getByRole('searchbox',{name:'Find a task',exact:true}).fill('');
 const second='Batch A '+tag,third='Batch B '+tag;await capture(second);await capture(third);await row(third).waitFor();
 await page.getByRole('button',{name:'Select tasks',exact:true}).click();await page.getByRole('checkbox',{name:'Select '+second,exact:true}).check();await page.getByRole('checkbox',{name:'Select '+third,exact:true}).check();
 await page.getByRole('group',{name:'Selected task actions',exact:true}).getByRole('button',{name:'Move',exact:true}).click();await page.getByRole('dialog').getByRole('combobox',{name:/^Destination/}).selectOption('area:Home');await page.getByRole('dialog').getByRole('button',{name:'Move tasks',exact:true}).click();await page.getByRole('dialog').waitFor({state:'hidden'});assert.equal(await row(second).count(),0);assert.equal(await row(third).count(),0);
 await page.getByRole('button',{name:'Undo',exact:true}).click();await row(second).waitFor();await row(third).waitFor();await page.getByRole('button',{name:'Done selecting',exact:true}).click();
 // Completion can be undone without duplicating its occurrence.
 await row(second).getByRole('checkbox',{name:'Complete '+second,exact:true}).check();await row(second).waitFor({state:'hidden'});await page.getByRole('button',{name:'Undo',exact:true}).click();await row(second).waitFor();
 assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1),'no horizontal overflow');
 console.log(`${engine} ${width}: inbox capture, compact/hidden-field editing, deadline-safe planning, project moves, bulk selection and completion Undo passed`);
 await context.close();
}}finally{await browser.close();}
