// Temporary, for decision 096: the phone's tab bar full and shrunk, before (main) and after, dark and light,
// with the lens's fit printed, and the lens mid-drag after. Printed into the job log as base64 lines.
import { chromium } from 'playwright';
const [BEFORE, AFTER] = process.argv.slice(2).map(u => u.replace(/\/$/, ''));
const EMAIL = 'demo@lifehub.example', PASSWORD = 'vinyl-demo-2026', CHUNK = 8000;
const phone = { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true, deviceScaleFactor: 2 };
const settle = async (p, ms = 1200) => { await p.waitForLoadState('load'); await p.waitForTimeout(ms); };
const emit = (name, buf) => { const b64 = buf.toString('base64'); const n = Math.ceil(b64.length / CHUNK); for (let i = 0; i < n; i++) console.log(`SHOT ${name} ${i + 1}/${n} ${b64.slice(i * CHUNK, (i + 1) * CHUNK)}`); };
const iphoneBottom = async p => { await p.evaluate(() => { const s = document.createElement('style'); s.textContent = ':root { --shell-tabbar-bottom: 26px !important; }'; document.head.appendChild(s); const bar = document.createElement('div'); bar.style.cssText = 'position:fixed;left:50%;bottom:8px;width:134px;height:5px;margin-left:-67px;border-radius:3px;background:#fff;z-index:2000;pointer-events:none'; document.body.appendChild(bar); }); await p.waitForTimeout(400); };
const fit = p => p.evaluate(() => {
  const bar = document.querySelector('.tabbar'), sel = bar.querySelector('.tab-link.active'), add = bar.querySelector('.tab-add');
  const b = bar.getBoundingClientRect(), t = sel.getBoundingClientRect(), a = add.getBoundingClientRect(), cs = bar.style;
  const lw = parseFloat(cs.getPropertyValue('--lens-w')), lh = parseFloat(cs.getPropertyValue('--lens-h'));
  return { size: document.documentElement.dataset.tabbar ?? 'full', bar: [Math.round(b.width), Math.round(b.height)], tab: [Math.round(t.width), Math.round(t.height)], lens: isNaN(lw) ? null : [Math.round(lw), Math.round(lh)], add: [Math.round(a.width), Math.round(a.height)] };
});
const clipFull = { x: 0, y: 734, width: 390, height: 110 };
const browser = await chromium.launch({ channel: 'chromium' });
for (const [tag, base] of [['before', BEFORE], ['after', AFTER]]) for (const theme of ['dark', 'light']) try {
  const context = await browser.newContext({ ...phone, colorScheme: theme, reducedMotion: 'reduce' });
  const page = await context.newPage();
  await page.goto(base + '/account/login'); await page.fill('#email', EMAIL); await page.fill('#password', PASSWORD);
  await page.click('button[type=submit]'); await page.waitForURL(u => !u.pathname.startsWith('/account/login'), { timeout: 20000 });
  await page.goto(base + '/finance'); await settle(page); await iphoneBottom(page);
  console.error(tag, theme, 'full', JSON.stringify(await fit(page)));
  emit(`${tag}--${theme}-full`, await page.screenshot({ type: 'jpeg', quality: 86, clip: clipFull }));
  for (let i = 1; i <= 8; i++) { await page.evaluate(v => window.scrollTo(0, v), i * 110); await page.waitForTimeout(70); }
  await page.waitForTimeout(1200);
  console.error(tag, theme, 'shrunk', JSON.stringify(await fit(page)));
  emit(`${tag}--${theme}-shrunk`, await page.screenshot({ type: 'jpeg', quality: 86, clip: clipFull }));
  if (tag === 'after') {
    for (let i = 7; i >= 4; i--) { await page.evaluate(v => window.scrollTo(0, v), i * 110); await page.waitForTimeout(70); }
    await page.waitForTimeout(1200);
    console.error(tag, theme, 'grown', JSON.stringify(await fit(page)));
    const from = await page.locator('.tab-link[data-tint="finance"]').boundingBox();
    const to = await page.locator('.tab-link[data-tint="lifeos"]').boundingBox();
    const y = from.y + from.height / 2;
    await page.mouse.move(from.x + from.width / 2, y); await page.mouse.down();
    for (let i = 1; i <= 5; i++) await page.mouse.move(from.x + from.width / 2 + (to.x - from.x) * i / 8, y);
    await page.waitForTimeout(150);
    emit(`${tag}--${theme}-dragging`, await page.screenshot({ type: 'jpeg', quality: 86, clip: clipFull }));
    await page.mouse.up(); await page.waitForTimeout(400);
  }
  await context.close();
} catch (e) { console.error(tag, theme, 'failed:', e.message.split('\n')[0]); }
await browser.close();
