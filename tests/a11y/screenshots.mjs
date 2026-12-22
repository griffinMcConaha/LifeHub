// Temporary, for the "more Liquid Glass" review (decision 090): the same screens before, with solid cards and
// with glass cards. Prints each picture into the job log as base64 lines ("SHOT <name> <part>/<parts> <data>"),
// because the job's artifacts can't be downloaded from where the review runs.
//   node screenshots.mjs <before-url> <after-url>
// Chromium draws backdrop blur in these screenshots (checked with a striped test page); Playwright's Linux
// WebKit does not, so the pictures use Chromium.
import { chromium } from 'playwright';

const [BEFORE, AFTER] = process.argv.slice(2).map(u => u.replace(/\/$/, ''));
const EMAIL = 'demo@lifehub.example';
const PASSWORD = 'vinyl-demo-2026';
const CHUNK = 8000;
const phone = { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true, deviceScaleFactor: 2 };
const desktop = { viewport: { width: 1280, height: 900 }, deviceScaleFactor: 1 };
const settle = async (p, ms = 1200) => { await p.waitForLoadState('load'); await p.waitForTimeout(ms); };

// An iPhone's 34pt home-indicator area, which a desktop browser can't fake: draw the indicator and put the tab
// bar where the CSS puts it with that inset.
const iphoneBottom = async p => {
  await p.evaluate(() => {
    const s = document.createElement('style'); s.textContent = ':root { --shell-tabbar-bottom: 26px !important; }';
    document.head.appendChild(s);
    const bar = document.createElement('div');
    bar.style.cssText = 'position:fixed;left:50%;bottom:8px;width:134px;height:5px;margin-left:-67px;border-radius:3px;background:#fff;z-index:2000;pointer-events:none';
    document.body.appendChild(bar);
  });
  await settle(p, 500);
};
const scrollBy = y => async p => {
  // Scrolled in steps, as a finger would, so the tab bar sees the direction.
  for (let i = 1; i <= 6; i++) { await p.evaluate(v => window.scrollTo(0, v), Math.round(y * i / 6)); await p.waitForTimeout(60); }
  await settle(p, 700); await iphoneBottom(p);
};

const screens = [
  { name: 'phone-dark-home', ctx: phone, theme: 'dark', path: '/', then: iphoneBottom },
  { name: 'phone-dark-home-scrolled', ctx: phone, theme: 'dark', path: '/', then: scrollBy(700) },
  { name: 'phone-dark-finance', ctx: phone, theme: 'dark', path: '/finance', then: iphoneBottom },
  { name: 'phone-dark-calendar', ctx: phone, theme: 'dark', path: '/calendar', then: iphoneBottom },
  { name: 'phone-dark-library', ctx: phone, theme: 'dark', path: '/media', then: scrollBy(250) },
  { name: 'phone-dark-quick-add', ctx: phone, theme: 'dark', path: '/', then: async p => { await p.getByRole('button', { name: 'Quick add' }).click(); await settle(p, 800); } },
  { name: 'phone-light-home', ctx: phone, theme: 'light', path: '/', then: iphoneBottom },
  { name: 'phone-light-home-scrolled', ctx: phone, theme: 'light', path: '/', then: scrollBy(700) },
  { name: 'desktop-dark-home', ctx: desktop, theme: 'dark', path: '/' },
];
const variants = [
  { tag: 'before', base: BEFORE, cards: 'solid' },
  { tag: 'solid', base: AFTER, cards: 'solid' },
  { tag: 'glass', base: AFTER, cards: 'glass' },
];

const browser = await chromium.launch({ channel: 'chromium' });
for (const v of variants) {
  const pages = new Map();
  const pageFor = async s => {
    const key = `${s.ctx === phone ? 'p' : 'd'}-${s.theme}`;
    if (!pages.has(key)) {
      const context = await browser.newContext({ ...s.ctx, colorScheme: s.theme, reducedMotion: 'reduce' });
      await context.addInitScript(c => { try { if (c === 'glass') localStorage.setItem('lifehub.cards', 'glass'); } catch {} }, v.cards);
      const page = await context.newPage();
      await page.goto(v.base + '/account/login');
      await page.fill('#email', EMAIL); await page.fill('#password', PASSWORD);
      await page.click('button[type=submit]');
      await page.waitForURL(u => !u.pathname.startsWith('/account/login'), { timeout: 20000 });
      pages.set(key, page);
    }
    return pages.get(key);
  };
  for (const s of screens) try {
    const page = await pageFor(s);
    await page.keyboard.press('Escape').catch(() => {});
    await page.goto(v.base + s.path); await settle(page);
    if (s.then) await s.then(page);
    const info = await page.evaluate(() => ({ cards: document.documentElement.dataset.cards ?? 'solid', tabbar: document.documentElement.dataset.tabbar ?? 'full', lens: document.querySelector('.tabbar')?.getAttribute('data-lens') }));
    const b64 = (await page.screenshot({ type: 'jpeg', quality: 80 })).toString('base64');
    const name = `${v.tag}--${s.name}`; const parts = Math.ceil(b64.length / CHUNK);
    for (let i = 0; i < parts; i++) console.log(`SHOT ${name} ${i + 1}/${parts} ${b64.slice(i * CHUNK, (i + 1) * CHUNK)}`);
    console.error(`${name}: ${JSON.stringify(info)}`);
  } catch (e) { console.error(v.tag, s.name, 'failed:', e.message.split('\n')[0]); }
  for (const p of pages.values()) await p.context().close();
}
await browser.close();
