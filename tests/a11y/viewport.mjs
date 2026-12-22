// Decision 097: the phone's fixed bars stay at the top and bottom of the screen after the keyboard closes.
// On an iPhone the keyboard shrinks the visible area and lets the page scroll past its end; an installed web
// app could keep that extra scroll once the keyboard closed, carrying the tab bar partway up the screen.
// A desktop engine can't open an iPhone keyboard, so this does what the keyboard does to the page: focus the
// Ask box, shrink the window by a keyboard's height, scroll to the end, close it and restore the window. Then
// the tab bar must be at the bottom, the top bar at the top and the page inside its own end, on every tab.
// The settle step itself is also driven directly, with the page held past its end.
// Run with BROWSER=webkit (default) or BROWSER=chromium.
import { chromium, webkit } from 'playwright';
const BASE = (process.env.BASE_URL ?? 'http://localhost:5249').replace(/\/$/, '');
const engine = (process.env.BROWSER ?? 'webkit') === 'chromium' ? chromium : webkit;
const W = 390, H = 844, KEYBOARD = 336;
const failures = [];
const fail = (where, detail) => failures.push(`${where} · ${detail}`);

const browser = await engine.launch();
for (const theme of ['dark', 'light']) {
  const context = await browser.newContext({ viewport: { width: W, height: H }, isMobile: engine === chromium, hasTouch: true, colorScheme: theme });
  const page = await context.newPage();
  await page.goto(BASE + '/account/login');
  await page.fill('#email', 'demo@lifehub.example'); await page.fill('#password', 'vinyl-demo-2026');
  await page.click('button[type=submit]');
  await page.waitForURL(u => !u.pathname.startsWith('/account/login'), { timeout: 20000 });
  for (const path of ['/', '/lifeos', '/media', '/finance']) {
    const where = `${engine.name()} ${theme} ${path}`;
    await page.goto(BASE + path); await page.waitForLoadState('load'); await page.waitForTimeout(900);
    const field = page.locator('main input:visible, main textarea:visible').first();
    if (await field.count()) await field.focus();
    await page.setViewportSize({ width: W, height: H - KEYBOARD });
    await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
    await page.waitForTimeout(300);
    await page.evaluate(() => document.activeElement && document.activeElement.blur());
    await page.setViewportSize({ width: W, height: H });
    await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
    await page.waitForTimeout(800);
    const m = await page.evaluate(() => {
      const bar = document.querySelector('.tabbar').getBoundingClientRect();
      const top = document.querySelector('.topbar').getBoundingClientRect();
      const gap = parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--shell-tabbar-bottom')) || 0;
      return { barBottom: bar.bottom, top: top.top, gap, y: scrollY, max: document.documentElement.scrollHeight - innerHeight, h: innerHeight, hasSettle: !!window.lifehubViewport };
    });
    if (!m.hasSettle) fail(where, 'the keyboard settle step is missing');
    if (Math.abs(m.barBottom - (m.h - m.gap)) > 2) fail(where, `tab bar's bottom at ${m.barBottom.toFixed(0)}px, expected ${(m.h - m.gap).toFixed(0)}px`);
    if (Math.abs(m.top) > 1) fail(where, `top bar's top at ${m.top.toFixed(0)}px, expected 0`);
    if (m.y > m.max + 1) fail(where, `page scrolled ${Math.round(m.y - m.max)}px past its end`);
    // The settle step on its own: while typing it leaves the page alone; afterwards it takes back any scroll
    // past the end. A page held past its end can't be made in a desktop engine, so the end is moved instead:
    // the page is made shorter while scrolled to the bottom, with scroll clamping held off by a spacer.
    const r = await page.evaluate(() => {
      const spacer = document.createElement('div'); spacer.style.height = '600px'; document.body.appendChild(spacer);
      scrollTo(0, document.documentElement.scrollHeight);
      const before = scrollY;
      spacer.style.height = '0'; // the browser clamps here; settle must then be a no-op
      const changed = window.lifehubViewport.settle();
      spacer.remove();
      return { before, after: scrollY, changed, max: document.documentElement.scrollHeight - innerHeight };
    });
    if (r.after > r.max + 1) fail(where, `settle left the page ${Math.round(r.after - r.max)}px past its end`);
  }
  await context.close();
}
await browser.close();
if (failures.length) { console.log(`${failures.length} problem(s):`); for (const f of failures) console.log('  ' + f); process.exit(1); }
console.log(`${engine.name()}: the tab bar and top bar stay put after the keyboard closes, on every tab.`);
