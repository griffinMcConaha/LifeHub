// Temporary, for the tab colours and the sliding lens (decision 094): each tab selected, before and after, and
// frame sequences of the lens sliding and being dragged. Printed into the job log as base64 lines
// ("SHOT <name> <part>/<parts> <data>"), because the job's artifacts can't be downloaded from where the review runs.
//   node screenshots.mjs <before-url> <after-url>
import { chromium } from 'playwright';

const [BEFORE, AFTER] = process.argv.slice(2).map(u => u.replace(/\/$/, ''));
const EMAIL = 'demo@lifehub.example', PASSWORD = 'vinyl-demo-2026', CHUNK = 8000;
const phone = { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true, deviceScaleFactor: 2 };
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
async function signedIn(base, theme, motion) {
  const context = await browser.newContext({ ...phone, colorScheme: theme, reducedMotion: motion });
  const page = await context.newPage();
  await page.goto(base + '/account/login');
  await page.fill('#email', EMAIL); await page.fill('#password', PASSWORD);
  await page.click('button[type=submit]');
  await page.waitForURL(u => !u.pathname.startsWith('/account/login'), { timeout: 20000 });
  return page;
}
const tabs = [['home', '/'], ['lifeos', '/lifeos'], ['media', '/media'], ['finance', '/finance']];

// 1. Each tab selected, now and after, dark and light. Only the bottom of the screen matters, so it's cut there.
for (const [tag, base] of [['before', BEFORE], ['after', AFTER]]) for (const theme of ['dark', 'light']) {
  const page = await signedIn(base, theme, 'reduce');
  for (const [name, path] of tabs) try {
    await page.goto(base + path); await settle(page); await iphoneBottom(page);
    emit(`${tag}--${theme}-${name}`, await page.screenshot({ type: 'jpeg', quality: 82, clip: { x: 0, y: 694, width: 390, height: 150 } }));
    if (name === 'home') emit(`${tag}--${theme}-home-full`, await page.screenshot({ type: 'jpeg', quality: 80 }));
  } catch (e) { console.error(tag, theme, name, 'failed:', e.message.split('\n')[0]); }
  await page.context().close();
}

// 2. The slide, in the new version with motion on: frames of the tab bar as fast as the browser can take them.
const frames = async (page, name, act, count = 14) => {
  const t0 = Date.now(); const p = act();
  for (let i = 0; i < count; i++) {
    const at = Date.now() - t0;
    emit(`${name}-${String(i).padStart(2, '0')}-${at}ms`, await page.screenshot({ type: 'jpeg', quality: 80, clip: { x: 0, y: 724, width: 390, height: 120 } }));
  }
  await p;
};
try {
  const page = await signedIn(AFTER, 'dark', 'no-preference');
  await page.goto(AFTER + '/'); await settle(page); await iphoneBottom(page);
  const info = () => page.evaluate(() => { const b = document.querySelector('.tabbar'); return { lens: b.getAttribute('data-lens'), x: b.style.getPropertyValue('--lens-x'), tint: b.style.getPropertyValue('--lens-tint'), url: location.pathname }; });
  console.error('start', JSON.stringify(await info()));
  await frames(page, 'slide-home-to-finance', () => page.locator('.tab-link[data-tint="finance"]').click());
  await page.waitForTimeout(800); console.error('after tap', JSON.stringify(await info()));
  await frames(page, 'slide-finance-to-lifeos', () => page.locator('.tab-link[data-tint="lifeos"]').click());
  await page.waitForTimeout(800); console.error('after tap', JSON.stringify(await info()));
  // A drag from LifeOS to Media, by mouse (Playwright's pointer), in steps.
  const from = await page.locator('.tab-link[data-tint="lifeos"]').boundingBox();
  const to = await page.locator('.tab-link[data-tint="media"]').boundingBox();
  const y = from.y + from.height / 2;
  await page.mouse.move(from.x + from.width / 2, y); await page.mouse.down();
  const steps = 8;
  for (let i = 1; i <= steps; i++) {
    const x = from.x + from.width / 2 + (to.x + to.width / 2 - from.x - from.width / 2) * i / steps;
    await page.mouse.move(x, y);
    emit(`drag-lifeos-to-media-${String(i).padStart(2, '0')}`, await page.screenshot({ type: 'jpeg', quality: 80, clip: { x: 0, y: 724, width: 390, height: 120 } }));
  }
  await page.mouse.up(); await page.waitForTimeout(1200);
  console.error('after drag', JSON.stringify(await info()));
  emit('drag-lifeos-to-media-done', await page.screenshot({ type: 'jpeg', quality: 80, clip: { x: 0, y: 724, width: 390, height: 120 } }));
  // The shrunk bar: scroll down, then the lens should still sit on the selected tab.
  for (let i = 1; i <= 6; i++) { await page.evaluate(v => window.scrollTo(0, v), i * 120); await page.waitForTimeout(80); }
  await page.waitForTimeout(900);
  console.error('shrunk', JSON.stringify(await info()), await page.evaluate(() => document.documentElement.dataset.tabbar));
  emit('shrunk-media', await page.screenshot({ type: 'jpeg', quality: 80, clip: { x: 0, y: 724, width: 390, height: 120 } }));
  await frames(page, 'shrunk-slide-media-to-home', () => page.locator('.tab-link[data-tint="home"]').click(), 10);
  await page.waitForTimeout(800); console.error('after shrunk tap', JSON.stringify(await info()));
  await page.context().close();
} catch (e) { console.error('motion failed:', e.message.split('\n')[0]); }
await browser.close();
