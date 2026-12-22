// Screenshots of the demo for design review. Prints each picture into the job log as base64 lines
// ("SHOT <name> <part>/<parts> <data>"), because the job's artifacts can't always be downloaded.
//   BASE_URL=http://localhost:5249 node screenshots.mjs
import { chromium } from 'playwright';

const BASE = (process.env.BASE_URL ?? 'http://localhost:5249').replace(/\/$/, '');
const EMAIL = 'demo@lifehub.example';
const PASSWORD = 'vinyl-demo-2026';
const CHUNK = 8000;

const phone = { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true, deviceScaleFactor: 2 };
const desktop = { viewport: { width: 1280, height: 900 }, deviceScaleFactor: 1 };

// An iPhone has a 34pt home-indicator area at the bottom, which a desktop browser can't fake. This draws the
// indicator and sets the tab bar where each version of the CSS would put it with that inset.
const iphoneBottom = async p => {
  await p.evaluate(() => {
    const css = getComputedStyle(document.documentElement).getPropertyValue('--shell-tabbar-bottom').trim();
    const style = document.createElement('style');
    style.textContent = css
      ? ':root { --shell-tabbar-bottom: 26px !important; }'              // max(10px, 34px - 8px)
      : '.tabbar { bottom: calc(12px + 34px) !important; }';             // the old inset + the safe area
    document.head.appendChild(style);
    const bar = document.createElement('div');
    bar.style.cssText = 'position:fixed;left:50%;bottom:8px;width:134px;height:5px;margin-left:-67px;border-radius:3px;background:#fff;z-index:2000;pointer-events:none';
    document.body.appendChild(bar);
  });
  await settle(p, 400);
};
const shots = [
  { name: 'phone-dark-home', ctx: phone, theme: 'dark', path: '/', then: iphoneBottom },
  { name: 'phone-dark-home-title-scrolling', ctx: phone, theme: 'dark', path: '/', scroll: 150, then: iphoneBottom },
  { name: 'phone-dark-home-scrolled', ctx: phone, theme: 'dark', path: '/', scroll: 900, then: iphoneBottom },
  { name: 'phone-dark-finance', ctx: phone, theme: 'dark', path: '/finance', then: iphoneBottom },
  { name: 'phone-dark-recurring', ctx: phone, theme: 'dark', path: '/finance/recurring', then: iphoneBottom },
  { name: 'phone-dark-week', ctx: phone, theme: 'dark', path: '/lifeos/week', then: iphoneBottom },
  { name: 'phone-dark-library', ctx: phone, theme: 'dark', path: '/media', then: iphoneBottom },
  { name: 'phone-dark-checkin', ctx: phone, theme: 'dark', path: '/lifeos', then: async p => { await p.evaluate(() => { const c = document.querySelector('#check-in'); window.scrollTo(0, c.getBoundingClientRect().top + window.scrollY - 76); }); await settle(p, 500); await iphoneBottom(p); } },
  { name: 'phone-dark-settings-reminders', ctx: phone, theme: 'dark', path: '/settings/reminders', then: iphoneBottom },
  { name: 'phone-dark-quick-add', ctx: phone, theme: 'dark', path: '/', then: async p => { await p.getByRole('button', { name: 'Quick add' }).click(); await settle(p, 700); } },
  { name: 'phone-light-home', ctx: phone, theme: 'light', path: '/', then: iphoneBottom },
  { name: 'phone-light-home-scrolled', ctx: phone, theme: 'light', path: '/', scroll: 900, then: iphoneBottom },
  { name: 'desktop-dark-home', ctx: desktop, theme: 'dark', path: '/' },
  { name: 'desktop-light-library', ctx: desktop, theme: 'light', path: '/media' },
];

async function settle(page, ms = 1200) { await page.waitForLoadState('load'); await page.waitForTimeout(ms); }

// The full browser (not the headless shell), so backdrop blur is drawn as on a phone.
// The full browser (not the headless shell), so backdrop blur is drawn as on a phone where it can be.
const browser = await chromium.launch({ channel: 'chromium' });
const contexts = new Map();
async function pageFor(s) {
  const key = `${s.ctx === phone ? 'phone' : 'desktop'}-${s.theme}`;
  if (!contexts.has(key)) {
    const context = await browser.newContext({ ...s.ctx, colorScheme: s.theme, reducedMotion: 'reduce' });
    const page = await context.newPage();
    await page.goto(BASE + '/account/login');
    await page.fill('#email', EMAIL);
    await page.fill('#password', PASSWORD);
    await page.click('button[type=submit]');
    await page.waitForURL(u => !u.pathname.startsWith('/account/login'), { timeout: 20000 });
    contexts.set(key, page);
  }
  return contexts.get(key);
}
for (const s of shots) try {
  const page = await pageFor(s);
  await page.keyboard.press('Escape').catch(() => {});
  await page.goto(BASE + s.path);
  await settle(page);
  if (s.scroll) { await page.evaluate(y => window.scrollTo(0, y), s.scroll); await settle(page, 600); }
  if (s.then) await s.then(page);
  const glass = await page.evaluate(() => {
    const bar = document.querySelector('.tabbar') ?? document.querySelector('.topbar');
    return { supports: CSS.supports('backdrop-filter', 'blur(2px)'), applied: bar ? getComputedStyle(bar).backdropFilter : null };
  });
  const buf = await page.screenshot({ type: 'jpeg', quality: 78 });
  const b64 = buf.toString('base64');
  const parts = Math.ceil(b64.length / CHUNK);
  for (let i = 0; i < parts; i++) console.log(`SHOT ${s.name} ${i + 1}/${parts} ${b64.slice(i * CHUNK, (i + 1) * CHUNK)}`);
  console.error(`${s.name}: ${buf.length} bytes, backdrop ${JSON.stringify(glass)}`);
} catch (e) { console.error(s.name, 'failed:', e.message.split('\n')[0]); }
await browser.close();
