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

// Drawn stand-ins for clothes, made in the page, so nothing personal is in the pictures.
const drawing = (p, color, stripe) => p.evaluate(async ([color, stripe]) => {
  const c = Object.assign(document.createElement('canvas'), { width: 1200, height: 1500 }); const g = c.getContext('2d');
  g.fillStyle = '#d9d4cc'; g.fillRect(0, 0, 1200, 1500); g.fillStyle = color;
  g.beginPath(); [[420,250],[780,250],[1080,430],[980,640],[860,570],[860,1280],[340,1280],[340,570],[220,640],[120,430]].forEach(([x,y],i)=>i?g.lineTo(x,y):g.moveTo(x,y)); g.fill();
  if (stripe) { g.save(); g.clip(); g.fillStyle = stripe; for (let y = 250; y < 1300; y += 110) g.fillRect(0, y, 1200, 36); g.restore(); }
  return c.toDataURL('image/png').split(',')[1];
}, [color, stripe]);
const addPhotos = async p => {
  const files = [];
  for (const [n, color, stripe] of [['a', '#1f2f56', null], ['b', '#b3261e', '#1c1c1e'], ['c', '#2f7d4f', null]]) files.push({ name: n + '.png', mimeType: 'image/png', buffer: Buffer.from(await drawing(p, color, stripe), 'base64') });
  await p.setInputFiles('.closet input[type=file]', files);
};
const checkSheet = async p => { await p.locator('.cl-queue').getByRole('button', { name: /^Check/ }).click(); await p.locator('[role=dialog]').waitFor(); await settle(p, 900); };
const shots = [
  { name: 'phone-dark-closet', ctx: phone, theme: 'dark', path: '/closet' },
  { name: 'phone-dark-closet-reading', ctx: phone, theme: 'dark', path: '/closet', then: async p => { await addPhotos(p); await p.getByText(/^Reading \d/).waitFor({ timeout: 20000 }); await settle(p, 300); } },
  { name: 'phone-dark-closet-read', ctx: phone, theme: 'dark', path: '/closet', then: async p => { await settle(p, 14000); } },
  { name: 'phone-dark-check', ctx: phone, theme: 'dark', path: '/closet', then: checkSheet },
  { name: 'phone-dark-check-next', ctx: phone, theme: 'dark', path: '/closet', then: async p => { await checkSheet(p); await p.locator('#cl-size').fill('M'); await p.getByRole('button', { name: /^Save, next/ }).click(); await settle(p, 1200); } },
  { name: 'phone-dark-more', ctx: phone, theme: 'dark', path: '/closet', then: async p => { await p.getByRole('button', { name: /^More/ }).click(); await settle(p, 700); } },
  { name: 'phone-light-closet', ctx: phone, theme: 'light', path: '/closet', scroll: 500 },
  { name: 'desktop-dark-closet', ctx: desktop, theme: 'dark', path: '/closet' },
  { name: 'desktop-light-check', ctx: desktop, theme: 'light', path: '/closet', then: checkSheet },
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
