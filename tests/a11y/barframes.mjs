// Temporary, for decision 101: the phone's tab bar shrinking and growing, frame by frame, before and after.
// The bar's transitions are paused and stepped through, so each picture is an exact moment of the change.
import { chromium } from 'playwright';
const [BEFORE, AFTER] = process.argv.slice(2).map(u => u.replace(/\/$/, ''));
const CHUNK = 8000;
const emit = (name, buf) => { const b64 = buf.toString('base64'); const n = Math.ceil(b64.length / CHUNK); for (let i = 0; i < n; i++) console.log(`SHOT ${name} ${i + 1}/${n} ${b64.slice(i * CHUNK, (i + 1) * CHUNK)}`); };
const browser = await chromium.launch({ channel: 'chromium', args: ['--enable-gpu', '--ignore-gpu-blocklist', '--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
const STEPS = [0, 40, 80, 120, 160, 200, 240, 280, 340];
for (const [tag, base] of [['before', BEFORE], ['after', AFTER]]) for (const theme of ['dark', 'light']) {
  const context = await browser.newContext({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true, deviceScaleFactor: 2, colorScheme: theme });
  const page = await context.newPage();
  await page.goto(base + '/account/login'); await page.fill('#email', 'demo@lifehub.example'); await page.fill('#password', 'vinyl-demo-2026');
  await page.click('button[type=submit]'); await page.waitForURL(u => !u.pathname.startsWith('/account/login'), { timeout: 20000 });
  await page.goto(base + '/'); await page.waitForTimeout(2000);
  await page.evaluate(() => { const s = document.createElement('style'); s.textContent = '.demo-banner{display:none!important}'; document.head.appendChild(s); });
  for (const dir of ['shrink', 'grow']) {
    // Get to the state before the change, let it settle.
    if (dir === 'shrink') { await page.evaluate(() => scrollTo(0, 0)); } else { for (let i = 1; i <= 6; i++) { await page.evaluate(v => scrollTo(0, v), 200 + i * 80); await page.waitForTimeout(60); } }
    await page.waitForTimeout(900);
    // Trigger it with one scroll step, wait for the bar to change state, force the styles so the transitions
    // start, and freeze every one of them at its start.
    if (dir === 'shrink') { await page.evaluate(() => scrollTo(0, 120)); await page.waitForTimeout(80); }
    const n = await page.evaluate(d => new Promise(done => {
      const root = document.documentElement;
      const mo = new MutationObserver(() => {
        mo.disconnect();
        document.querySelectorAll('.tabbar, .tabbar *').forEach(el => getComputedStyle(el).width);
        const all = document.getAnimations(); for (const a of all) { a.pause(); a.currentTime = 0; }
        done(all.length);
      });
      mo.observe(root, { attributes: true, attributeFilter: ['data-tabbar'] });
      scrollTo(0, d === 'shrink' ? 260 : scrollY - 120);
    }), dir);
    console.error(`FROZE ${tag} ${theme} ${dir} ${n} transitions`);
    for (const t of STEPS) {
      await page.evaluate(t => { for (const a of document.getAnimations()) { const d = a.effect.getTiming().duration; a.currentTime = Math.min(t, typeof d === 'number' ? d : t); } }, t);
      await page.waitForTimeout(120);
      emit(`${tag}--${theme}-${dir}-${String(t).padStart(3, '0')}`, await page.screenshot({ type: 'jpeg', quality: 85, clip: { x: 0, y: 744, width: 390, height: 100 } }));
    }
    await page.evaluate(() => { for (const a of document.getAnimations()) a.finish(); });
    await page.waitForTimeout(500);
  }
  await context.close();
}
await browser.close();
