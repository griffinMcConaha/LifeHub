// Temporary: does the tab bar's lens fit the selected tab when the bar shrinks and grows back on scroll?
// Checks with Reduce motion on and off, in dark and light, and prints the lens's and the tab's boxes.
//   node screenshots.mjs <before-url> <after-url>   (only the after URL is used)
import { chromium } from 'playwright';
const AFTER = process.argv[3].replace(/\/$/, '');
const EMAIL = 'demo@lifehub.example', PASSWORD = 'vinyl-demo-2026', CHUNK = 8000;
const phone = { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true, deviceScaleFactor: 2 };
const settle = async (p, ms = 1200) => { await p.waitForLoadState('load'); await p.waitForTimeout(ms); };
const emit = (name, buf) => { const b64 = buf.toString('base64'); const n = Math.ceil(b64.length / CHUNK); for (let i = 0; i < n; i++) console.log(`SHOT ${name} ${i + 1}/${n} ${b64.slice(i * CHUNK, (i + 1) * CHUNK)}`); };
const iphoneBottom = async p => { await p.evaluate(() => { const s = document.createElement('style'); s.textContent = ':root { --shell-tabbar-bottom: 26px !important; }'; document.head.appendChild(s); const bar = document.createElement('div'); bar.style.cssText = 'position:fixed;left:50%;bottom:8px;width:134px;height:5px;margin-left:-67px;border-radius:3px;background:#fff;z-index:2000;pointer-events:none'; document.body.appendChild(bar); }); await p.waitForTimeout(400); };
const fit = p => p.evaluate(() => {
  const bar = document.querySelector('.tabbar'), sel = bar.querySelector('.tab-link.active');
  const b = bar.getBoundingClientRect(), t = sel.getBoundingClientRect(), cs = bar.style;
  const lens = { x: b.left + parseFloat(cs.getPropertyValue('--lens-x')), y: b.top + parseFloat(cs.getPropertyValue('--lens-y')), w: parseFloat(cs.getPropertyValue('--lens-w')), h: parseFloat(cs.getPropertyValue('--lens-h')) };
  const off = Math.max(Math.abs(lens.x - t.left), Math.abs(lens.y - t.top), Math.abs(lens.w - t.width), Math.abs(lens.h - t.height));
  return { size: document.documentElement.dataset.tabbar ?? 'full', bar: [Math.round(b.top), Math.round(b.height)], tab: [Math.round(t.left), Math.round(t.top), Math.round(t.width), Math.round(t.height)], lens: [lens.x, lens.y, lens.w, lens.h].map(Math.round), offBy: Math.round(off) };
});
const browser = await chromium.launch({ channel: 'chromium' });
for (const theme of ['dark', 'light']) for (const motion of ['reduce', 'no-preference']) try {
  const context = await browser.newContext({ ...phone, colorScheme: theme, reducedMotion: motion });
  const page = await context.newPage();
  await page.goto(AFTER + '/account/login'); await page.fill('#email', EMAIL); await page.fill('#password', PASSWORD);
  await page.click('button[type=submit]'); await page.waitForURL(u => !u.pathname.startsWith('/account/login'), { timeout: 20000 });
  await page.goto(AFTER + '/'); await settle(page); await iphoneBottom(page);
  const tag = `${theme}-${motion === 'reduce' ? 'reduced-motion' : 'motion'}`;
  console.error(tag, 'top', JSON.stringify(await fit(page)));
  for (let i = 1; i <= 8; i++) { await page.evaluate(v => window.scrollTo(0, v), i * 110); await page.waitForTimeout(70); }
  await page.waitForTimeout(1200);
  console.error(tag, 'shrunk', JSON.stringify(await fit(page)));
  emit(`${tag}-shrunk`, await page.screenshot({ type: 'jpeg', quality: 82 }));
  emit(`${tag}-shrunk-bar`, await page.screenshot({ type: 'jpeg', quality: 85, clip: { x: 0, y: 744, width: 390, height: 100 } }));
  for (let i = 7; i >= 4; i--) { await page.evaluate(v => window.scrollTo(0, v), i * 110); await page.waitForTimeout(70); }
  await page.waitForTimeout(1200);
  console.error(tag, 'grown', JSON.stringify(await fit(page)));
  emit(`${tag}-grown-bar`, await page.screenshot({ type: 'jpeg', quality: 85, clip: { x: 0, y: 724, width: 390, height: 120 } }));
  await context.close();
} catch (e) { console.error(theme, motion, 'failed:', e.message.split('\n')[0]); }
await browser.close();
