// Temporary, for decision 102: a section's tab row, scrolled sideways, before (main) and after.
import { chromium } from 'playwright';
const [BEFORE, AFTER] = process.argv.slice(2).map(u => u.replace(/\/$/, ''));
const CHUNK = 8000;
const emit = (name, buf) => { const b64 = buf.toString('base64'); const n = Math.ceil(b64.length / CHUNK); for (let i = 0; i < n; i++) console.log(`SHOT ${name} ${i + 1}/${n} ${b64.slice(i * CHUNK, (i + 1) * CHUNK)}`); };
const browser = await chromium.launch({ channel: 'chromium', args: ['--enable-gpu', '--ignore-gpu-blocklist', '--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
for (const [tag, base] of [['before', BEFORE], ['after', AFTER]]) for (const theme of ['dark', 'light']) {
  const context = await browser.newContext({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true, deviceScaleFactor: 2, colorScheme: theme });
  const page = await context.newPage();
  await page.goto(base + '/account/login'); await page.fill('#email', 'demo@lifehub.example'); await page.fill('#password', 'vinyl-demo-2026');
  await page.click('button[type=submit]'); await page.waitForURL(u => !u.pathname.startsWith('/account/login'), { timeout: 20000 });
  const hide = () => page.evaluate(() => { const s = document.createElement('style'); s.textContent = '.demo-banner{display:none!important}'; document.head.appendChild(s); });
  const row = async name => { const box = await page.locator('.page-tabs').boundingBox(); emit(`${tag}--${theme}-${name}`, await page.screenshot({ type: 'jpeg', quality: 85, clip: { x: 0, y: Math.max(0, box.y - 14), width: 390, height: box.height + 28 } })); console.error(`ROW ${tag} ${theme} ${name} scrollLeft=` + await page.$eval('.page-tabs', t => Math.round(t.scrollLeft) + ' lens=' + t.style.getPropertyValue('--lens-x') + ' cur=' + (t.querySelector('[aria-current=page]')?.offsetLeft))); };
  // 1. Open Week directly, then scroll the row by hand to the middle.
  await page.goto(base + '/lifeos/week'); await page.waitForTimeout(1800); await hide();
  await row('week-opened');
  await page.$eval('.page-tabs', t => t.scrollLeft = 200); await page.waitForTimeout(500);
  await row('week-scrolled');
  // 2. A tap on a tab (touch), then the page it opens.
  await page.goto(base + '/lifeos/timeline'); await page.waitForTimeout(1800); await hide();
  await page.$eval('.page-tabs', t => t.scrollLeft = 0); await page.waitForTimeout(300);
  await page.locator('.page-tab', { hasText: 'Week' }).tap(); await page.waitForTimeout(1500);
  await row('tapped-week');
  await page.locator('.page-tab', { hasText: 'Habits' }).tap(); await page.waitForTimeout(1500);
  await row('tapped-habits');
  await context.close();
}
await browser.close();
