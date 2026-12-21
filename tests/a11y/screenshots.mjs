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

const shots = [
  { name: 'phone-dark-home', ctx: phone, theme: 'dark', path: '/' },
  { name: 'phone-dark-home-scrolled', ctx: phone, theme: 'dark', path: '/', scroll: 700 },
  { name: 'phone-dark-finance', ctx: phone, theme: 'dark', path: '/finance' },
  { name: 'phone-dark-week', ctx: phone, theme: 'dark', path: '/lifeos/week' },
  { name: 'phone-dark-library', ctx: phone, theme: 'dark', path: '/media' },
  { name: 'phone-dark-today-checkin', ctx: phone, theme: 'dark', path: '/lifeos' },
  { name: 'phone-light-home', ctx: phone, theme: 'light', path: '/' },
  { name: 'desktop-dark-home', ctx: desktop, theme: 'dark', path: '/' },
  { name: 'desktop-dark-finance', ctx: desktop, theme: 'dark', path: '/finance' },
  { name: 'debug-desktop-cavs-myplan', ctx: desktop, theme: 'dark', path: '/cavs', then: async p => { await p.getByRole('button', { name: 'My plan', exact: true }).click(); await settle(p); } },
  { name: 'debug-desktop-study-quiz', ctx: desktop, theme: 'dark', path: '/lifeos/study', then: async p => { await p.getByRole('button', { name: 'Quiz all decks' }).click(); await settle(p, 300); await p.getByRole('button', { name: 'Show answer' }).click(); await settle(p, 300); } },
];

async function settle(page, ms = 1200) { await page.waitForLoadState('load'); await page.waitForTimeout(ms); }

const browser = await chromium.launch();
for (const s of shots) try {
  const context = await browser.newContext({ ...s.ctx, colorScheme: s.theme, reducedMotion: 'reduce' });
  const page = await context.newPage();
  await page.goto(BASE + '/account/login');
  await page.fill('#email', EMAIL);
  await page.fill('#password', PASSWORD);
  await page.click('button[type=submit]');
  await page.waitForURL(u => !u.pathname.startsWith('/account/login'), { timeout: 20000 });
  // Settings → Appearance defaults to "Match this device", which follows colorScheme.
  await page.goto(BASE + s.path);
  await settle(page);
  if (s.then) await s.then(page);
  if (s.debug !== false && s.name.startsWith('debug')) console.error(s.name, 'scrollY', await page.evaluate(() => window.scrollY));
  if (s.scroll) { await page.mouse.wheel(0, s.scroll); await page.evaluate(y => window.scrollTo(0, y), s.scroll); await settle(page, 600); }
  const buf = await page.screenshot({ type: 'jpeg', quality: 78 });
  const b64 = buf.toString('base64');
  const parts = Math.ceil(b64.length / CHUNK);
  for (let i = 0; i < parts; i++) console.log(`SHOT ${s.name} ${i + 1}/${parts} ${b64.slice(i * CHUNK, (i + 1) * CHUNK)}`);
  console.error(`${s.name}: ${buf.length} bytes`);
  await context.close();
} catch (e) { console.error(s.name, 'failed:', e.message.split('\n')[0]); }
await browser.close();
