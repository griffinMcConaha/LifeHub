// Temporary probe: what happens on screen from tapping a section tab to the new content.
import { chromium } from 'playwright';
const BASES = [['before', process.argv[2].replace(/\/$/, '')], ['after', process.argv[3].replace(/\/$/, '')]];
const CHUNK = 8000;
const emit = (name, buf) => { const b64 = buf.toString('base64'); const n = Math.ceil(b64.length / CHUNK); for (let i = 0; i < n; i++) console.log(`SHOT ${name} ${i + 1}/${n} ${b64.slice(i * CHUNK, (i + 1) * CHUNK)}`); };
const browser = await chromium.launch({ channel: 'chromium', args: ['--enable-gpu', '--ignore-gpu-blocklist', '--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
for (const [who, BASE] of BASES) for (const slow of [false, true]) {
  const context = await browser.newContext({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true, deviceScaleFactor: 1, colorScheme: 'dark' });
  const page = await context.newPage();
  page.on('pageerror', e => console.error(`PAGEERROR ${who} ${e.message}`)); page.on('console', m => { if (m.type() === 'error') console.error(`CONSOLE ${who} ${m.text().slice(0, 200)}`); });
  await page.goto(BASE + '/account/login'); await page.fill('#email', 'demo@lifehub.example'); await page.fill('#password', 'vinyl-demo-2026');
  await page.click('button[type=submit]'); await page.waitForURL(u => !u.pathname.startsWith('/account/login'), { timeout: 20000 });
  await page.goto(BASE + '/media'); await page.waitForTimeout(2500);
  console.error(`LENS ${who} ${slow} ` + await page.evaluate(() => { const t = document.querySelector('.page-tabs'); return t ? (t.getAttribute('data-lens') + ' ' + t.getAttribute('style') + ' glass=' + !!window.lifehubViewport) : 'no tabs'; }));
  if (slow) { const cdp = await context.newCDPSession(page); await cdp.send('Network.enable'); await cdp.send('Network.emulateNetworkConditions', { offline: false, latency: 300, downloadThroughput: 200000, uploadThroughput: 100000 }); }
  const tag = who + '-' + (slow ? 'slow' : 'fast');
  // Per-frame log in the page.
  await page.evaluate(() => {
    const tabs = document.querySelector('.page-tabs'); if (tabs) tabs.__old = true;
    const shell = document.querySelector('.shell-main'); if (shell) shell.__old = true;
    window.__log = []; const t0 = performance.now(); window.__t0 = t0;
    const tick = () => {
      const t = document.querySelector('.page-tabs'), h1 = document.querySelector('main h1, .page-frame h1');
      const cur = document.querySelector('.page-tab[aria-current="page"]');
      window.__log.push([Math.round(performance.now() - t0), location.pathname, h1 ? h1.textContent.trim().slice(0, 20) : '-', t ? (t.__old ? 'old-tabs' : 'NEW-tabs') : 'no-tabs', cur ? cur.textContent.trim() : '-', document.querySelectorAll('.page-loading').length, document.querySelector('.shell-main')?.__old ? 'same-shell' : 'NEW-shell', t ? getComputedStyle(t).getPropertyValue('--lens-x').trim() + '/' + t.getAttribute('data-lens') : '', Math.round(document.querySelector('main')?.getBoundingClientRect().height || 0)]);
      if (performance.now() - t0 < 4000) requestAnimationFrame(tick);
    };
    requestAnimationFrame(tick);
  });
  const discover = page.locator('.page-tab', { hasText: 'Discover' });
  await discover.click({ noWaitAfter: true });
  for (let i = 0; i < 14; i++) emit(`${tag}-${String(i).padStart(2, '0')}`, await page.screenshot({ type: 'jpeg', quality: 60 }));
  await page.waitForTimeout(3000);
  const log = await page.evaluate(() => window.__log);
  let prev = '';
  for (const r of log) { const k = r.slice(1).join(' | '); if (k !== prev) console.error(`LOG ${tag} ${r[0]}ms ${k}`); prev = k; }
  await context.close();
}
await browser.close();
