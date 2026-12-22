// Temporary, for decision 095: the notifications panel open (does the page blur behind it?) and Home at three
// scroll positions (the colour bands), before (main) and after. Printed into the job log as base64 lines.
//   node screenshots.mjs <before-url> <after-url>
import { chromium } from 'playwright';

const [BEFORE, AFTER] = process.argv.slice(2).map(u => u.replace(/\/$/, ''));
const EMAIL = 'demo@lifehub.example', PASSWORD = 'vinyl-demo-2026', CHUNK = 8000;
const phone = { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true, deviceScaleFactor: 2 };
const desktop = { viewport: { width: 1280, height: 900 }, deviceScaleFactor: 1 };
const settle = async (p, ms = 1200) => { await p.waitForLoadState('load'); await p.waitForTimeout(ms); };
const emit = (name, buf) => {
  const b64 = buf.toString('base64'); const parts = Math.ceil(b64.length / CHUNK);
  for (let i = 0; i < parts; i++) console.log(`SHOT ${name} ${i + 1}/${parts} ${b64.slice(i * CHUNK, (i + 1) * CHUNK)}`);
};
const iphoneBottom = async p => {
  await p.evaluate(() => {
    const s = document.createElement('style'); s.textContent = ':root { --shell-tabbar-bottom: 26px !important; }';
    document.head.appendChild(s);
    const bar = document.createElement('div');
    bar.style.cssText = 'position:fixed;left:50%;bottom:8px;width:134px;height:5px;margin-left:-67px;border-radius:3px;background:#fff;z-index:2000;pointer-events:none';
    document.body.appendChild(bar);
  });
  await p.waitForTimeout(400);
};
const browser = await chromium.launch({ channel: 'chromium' });
async function signedIn(base, ctx, theme) {
  const context = await browser.newContext({ ...ctx, colorScheme: theme, reducedMotion: 'reduce' });
  const page = await context.newPage();
  await page.goto(base + '/account/login');
  await page.fill('#email', EMAIL); await page.fill('#password', PASSWORD);
  await page.click('button[type=submit]');
  await page.waitForURL(u => !u.pathname.startsWith('/account/login'), { timeout: 20000 });
  return page;
}
for (const [tag, base] of [['before', BEFORE], ['after', AFTER]]) {
  for (const [ctxName, ctx, theme] of [['phone-dark', phone, 'dark'], ['phone-light', phone, 'light'], ['desktop-dark', desktop, 'dark']]) try {
    const page = await signedIn(base, ctx, theme);
    await page.goto(base + '/'); await settle(page);
    if (ctx === phone) await iphoneBottom(page);
    await page.locator('button[aria-controls="notifications-panel"]').click(); await settle(page, 800);
    const f = await page.evaluate(() => { const el = document.querySelector('#notifications-panel'); return el ? getComputedStyle(el).backdropFilter : null; });
    console.error(tag, ctxName, 'panel backdrop', f);
    emit(`${tag}--${ctxName}-notifications`, await page.screenshot({ type: 'jpeg', quality: 82 }));
    await page.keyboard.press('Escape');
    if (ctx === phone) {
      const h = await page.evaluate(() => document.documentElement.scrollHeight);
      for (const [label, y] of [['top', 0], ['middle', Math.round((h - 844) / 2)], ['bottom', h - 844]]) {
        await page.goto(base + '/'); await settle(page); await iphoneBottom(page);
        for (let i = 1; i <= 6; i++) { await page.evaluate(v => window.scrollTo(0, v), Math.round(y * i / 6)); await page.waitForTimeout(60); }
        await settle(page, 700);
        emit(`${tag}--${ctxName}-home-${label}`, await page.screenshot({ type: 'jpeg', quality: 82 }));
      }
    }
    await page.context().close();
  } catch (e) { console.error(tag, ctxName, 'failed:', e.message.split('\n')[0]); }
}
await browser.close();
