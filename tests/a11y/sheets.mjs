// Decision 098: a sheet closes when it's pulled down by its handle or title, or by its content once that is at
// its top; a short pull springs back; pulling down on content that is scrolled down leaves the sheet open.
// Touches are sent as touch events, as an iPhone sends them. Run with BROWSER=chromium (default) or webkit.
import { chromium, webkit } from 'playwright';
const BASE = (process.env.BASE_URL ?? 'http://localhost:5249').replace(/\/$/, '');
const engine = (process.env.BROWSER ?? 'chromium') === 'webkit' ? webkit : chromium;
const failures = [];
const fail = (where, detail) => failures.push(`${where} · ${detail}`);

// A finger from (x, y) straight down by dy over `ms`, as touchstart, moves and touchend on the element under it.
const swipe = (page, selector, dy, ms = 260) => page.evaluate(async ({ selector, dy, ms }) => {
  const el = document.querySelector(selector); const r = el.getBoundingClientRect();
  const x = r.left + r.width / 2, y0 = r.top + Math.min(r.height / 2, 20);
  const target = document.elementFromPoint(x, y0) || el;
  const touch = y => new Touch({ identifier: 1, target, clientX: x, clientY: y, pageX: x, pageY: y + scrollY });
  const send = (type, y) => target.dispatchEvent(new TouchEvent(type, { bubbles: true, cancelable: true, touches: type === 'touchend' ? [] : [touch(y)], targetTouches: type === 'touchend' ? [] : [touch(y)], changedTouches: [touch(y)] }));
  send('touchstart', y0);
  const steps = 10;
  for (let i = 1; i <= steps; i++) { await new Promise(r => setTimeout(r, ms / steps)); send('touchmove', y0 + dy * i / steps); }
  send('touchend', y0 + dy);
}, { selector, dy, ms });

const browser = await engine.launch();
const context = await browser.newContext({ viewport: { width: 390, height: 844 }, isMobile: engine === chromium, hasTouch: true, colorScheme: 'dark', reducedMotion: 'reduce' });
const page = await context.newPage();
await page.goto(BASE + '/account/login');
await page.fill('#email', 'demo@lifehub.example'); await page.fill('#password', 'vinyl-demo-2026');
await page.click('button[type=submit]');
await page.waitForURL(u => !u.pathname.startsWith('/account/login'), { timeout: 20000 });
await page.waitForTimeout(900);
if (!(await page.evaluate(() => { try { new TouchEvent('touchstart', { touches: [new Touch({ identifier: 1, target: document.body, clientX: 0, clientY: 0 })] }); return true; } catch { return false; } }))) {
  console.log(`${engine.name()}: this engine can't make touch events here, so the sheet swipe was not checked.`);
  await browser.close(); process.exit(0);
}
const open = async () => { if (!(await page.locator('.sheet').count())) { await page.click('.tab-add'); } await page.waitForSelector('.sheet .sheet-handle'); await page.waitForTimeout(400); };
const isOpen = () => page.locator('.sheet').count().then(n => n > 0);
const where = engine.name();

await open();
await swipe(page, '.sheet .sheet-handle', 40);
await page.waitForTimeout(500);
if (!(await isOpen())) fail(where, 'a short pull on the handle closed the sheet');
else if ((await page.$eval('.sheet', s => s.style.transform)) !== '') fail(where, "a short pull didn't spring back");

await swipe(page, '.sheet .sheet-handle', 260);
await page.waitForTimeout(800);
if (await isOpen()) fail(where, 'pulling the handle down did not close the sheet');

await open();
await swipe(page, '.sheet .sheet-header h2', 260);
await page.waitForTimeout(800);
if (await isOpen()) fail(where, 'pulling the title down did not close the sheet');

// Content: from the top it closes; scrolled down it stays open.
await open();
await page.evaluate(() => { const s = document.querySelector('.sheet'); const d = document.createElement('div'); d.id = 'tall'; d.style.height = '1600px'; s.appendChild(d); s.scrollTop = 200; });
await swipe(page, '#tall', 260);
await page.waitForTimeout(800);
if (!(await isOpen())) fail(where, 'pulling down on scrolled content closed the sheet');
await page.evaluate(() => { document.querySelector('.sheet').scrollTop = 0; });
await swipe(page, '#tall', 260);
await page.waitForTimeout(800);
if (await isOpen()) fail(where, 'pulling down on content at its top did not close the sheet');

// Focus goes back to the button that opened the sheet.
await page.focus('.tab-add'); await page.keyboard.press('Enter'); await page.waitForSelector('.sheet .sheet-handle'); await page.waitForTimeout(400);
await swipe(page, '.sheet .sheet-handle', 260); await page.waitForTimeout(800);
if (await isOpen()) fail(where, 'the keyboard-opened sheet did not close on a pull');
else if (!(await page.evaluate(() => document.activeElement?.classList.contains('tab-add')))) fail(where, 'focus did not go back to Quick add after the sheet closed');

await browser.close();
if (failures.length) { console.log(`${failures.length} problem(s):`); for (const f of failures) console.log('  ' + f); process.exit(1); }
console.log(`${where}: sheets close on a pull down and spring back from a short one.`);
