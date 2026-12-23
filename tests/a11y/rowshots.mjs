// Temporary, for decision 102: a section's tab row scrolled sideways, and its highlight when a tab is tapped,
// before (main) and after, in Chromium (fast and with a slow connection) and WebKit.
import { chromium, webkit } from 'playwright';
const [BEFORE, AFTER] = process.argv.slice(2).map(u => u.replace(/\/$/, ''));
const CHUNK = 8000;
const emit = (name, buf) => { const b64 = buf.toString('base64'); const n = Math.ceil(b64.length / CHUNK); for (let i = 0; i < n; i++) console.log(`SHOT ${name} ${i + 1}/${n} ${b64.slice(i * CHUNK, (i + 1) * CHUNK)}`); };
const tabLink = (page, name) => page.locator('.page-tabs > .page-tab').filter({ hasText: new RegExp(`^\\s*${name}\\s*$`) });
async function signIn(page, base) {
  await page.goto(base + '/account/login'); await page.fill('#email', 'demo@lifehub.example'); await page.fill('#password', 'vinyl-demo-2026');
  await page.click('button[type=submit]'); await page.waitForURL(u => !u.pathname.startsWith('/account/login'), { timeout: 20000 });
}
const hide = page => page.evaluate(() => { const s = document.createElement('style'); s.textContent = '.demo-banner{display:none!important}'; document.head.appendChild(s); });
// Where the highlight is on screen, every frame for a second after a tap.
async function trace(page, name) {
  await page.evaluate(() => {
    window.__lens = []; const t0 = performance.now();
    const tick = () => {
      const t = document.querySelector('.page-tabs');
      if (t) {
        const m = getComputedStyle(t, '::before').transform; const x = m && m !== 'none' ? +m.split(',')[4] : NaN;
        const w = parseFloat(getComputedStyle(t, '::before').width);
        if (!t.__id) t.__id = Math.random().toString(36).slice(2, 6);
        window.__lens.push([Math.round(performance.now() - t0), t.__id, Math.round(x - t.scrollLeft), Math.round(w), t.getAttribute('data-lens'), location.pathname.split('/').pop()]);
      }
      if (performance.now() - t0 < 1400) requestAnimationFrame(tick);
    };
    requestAnimationFrame(tick);
  });
  // A tap where the tab is, without the test tool scrolling the row first (a finger doesn't).
  await tabLink(page, name).evaluate(el => { el.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, pointerType: 'touch' })); el.click(); });
  await page.waitForTimeout(1700);
  const log = await page.evaluate(() => window.__lens);
  let maxStep = 0, prev = null, path = [];
  for (const r of log) { if (prev && !isNaN(r[2]) && !isNaN(prev[2])) maxStep = Math.max(maxStep, Math.abs(r[2] - prev[2])); if (!prev || r[2] !== prev[2] || r[1] !== prev[1]) path.push(`${r[0]}:${r[2]}${r[1] !== (prev && prev[1]) ? '(new row ' + r[5] + ')' : ''}`); prev = r; }
  return { maxStep, moves: path.length, path: path.slice(0, 40).join(' ') };
}
for (const [eng, engine, slow] of [['chromium', chromium, false], ['chromium-slow', chromium, true], ['webkit', webkit, false]]) {
  let browser;
  try { browser = await engine.launch(eng.startsWith('chromium') ? { channel: 'chromium', args: ['--enable-gpu', '--ignore-gpu-blocklist', '--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] } : {}); }
  catch (e) { console.error(`SKIP ${eng} ${e.message.split('\n')[0]}`); continue; }
  for (const [tag, base] of [['before', BEFORE], ['after', AFTER]]) for (const theme of (eng === 'chromium' ? ['dark', 'light'] : ['dark'])) {
    const context = await browser.newContext({ viewport: { width: 390, height: 844 }, isMobile: eng.startsWith('chromium'), hasTouch: true, deviceScaleFactor: 2, colorScheme: theme });
    const page = await context.newPage();
    try {
      await signIn(page, base);
      const row = async name => { const box = await page.locator('.page-tabs').boundingBox(); emit(`${tag}--${theme}-${name}`, await page.screenshot({ type: 'jpeg', quality: 85, clip: { x: 0, y: Math.max(0, box.y - 14), width: 390, height: box.height + 28 } })); };
      if (eng === 'chromium') {
        await page.goto(base + '/lifeos/week'); await page.waitForTimeout(1800); await hide(page);
        await row('week-opened');
        await page.$eval('.page-tabs', t => t.scrollLeft = 200); await page.waitForTimeout(500);
        await row('week-scrolled');
      }
      if (slow) { const cdp = await context.newCDPSession(page); await cdp.send('Network.enable'); await cdp.send('Network.emulateNetworkConditions', { offline: false, latency: 250, downloadThroughput: 400000, uploadThroughput: 200000 }); }
      await page.goto(base + '/lifeos/timeline'); await page.waitForTimeout(2500); await hide(page);
      await page.$eval('.page-tabs', t => t.scrollLeft = 0); await page.waitForTimeout(300);
      const a = await trace(page, 'Habits');
      console.error(`SLIDE ${eng} ${tag} ${theme} Timeline->Habits maxStep=${a.maxStep}px moves=${a.moves} :: ${a.path}`);
      if (eng === 'chromium') await row('tapped-habits');
      const b = await trace(page, 'Today');
      console.error(`SLIDE ${eng} ${tag} ${theme} Habits->Today maxStep=${b.maxStep}px moves=${b.moves} :: ${b.path}`);
      if (eng === 'chromium') await row('tapped-today');
    } catch (e) { console.error(`FAIL ${eng} ${tag} ${theme} ${e.message.split('\n')[0]}`); }
    await context.close();
  }
  await browser.close();
}
