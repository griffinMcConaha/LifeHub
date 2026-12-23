// Temporary, for decision 100: the page's background, before (main) and after, on a phone, dark and light.
import { chromium } from 'playwright';
const [BEFORE, AFTER] = process.argv.slice(2).map(u => u.replace(/\/$/, ''));
const EMAIL = 'demo@lifehub.example', PASSWORD = 'vinyl-demo-2026', CHUNK = 8000;
const phone = { viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true, deviceScaleFactor: 1 };
const emit = (name, buf) => { const b64 = buf.toString('base64'); const n = Math.ceil(b64.length / CHUNK); for (let i = 0; i < n; i++) console.log(`SHOT ${name} ${i + 1}/${n} ${b64.slice(i * CHUNK, (i + 1) * CHUNK)}`); };
// An iPhone's top: the safe area that black-translucent gives, with a drawn clock strip and Dynamic Island, and
// the demo banner hidden so the top edge shows as it does in the installed app.
const iphone = async p => { await p.evaluate(() => {
  const s = document.createElement('style');
  s.textContent = '.demo-banner{display:none!important} @media (max-width:859.98px){.topbar{padding-top:59px!important;height:calc(var(--shell-topbar-height) + 59px)!important} :root{--shell-tabbar-bottom:26px!important}}';
  document.head.appendChild(s);
  const island = document.createElement('div'); island.style.cssText = 'position:fixed;top:11px;left:50%;width:124px;height:36px;margin-left:-62px;border-radius:20px;background:#000;z-index:3000;pointer-events:none'; document.body.appendChild(island);
  const clock = document.createElement('div'); clock.textContent = '5:01'; clock.style.cssText = 'position:fixed;top:16px;left:40px;font:600 17px -apple-system,system-ui,sans-serif;color:' + (document.documentElement.dataset.theme === 'light' ? '#000' : '#fff') + ';z-index:3000;pointer-events:none'; document.body.appendChild(clock);
  const home = document.createElement('div'); home.style.cssText = 'position:fixed;left:50%;bottom:8px;width:134px;height:5px;margin-left:-67px;border-radius:3px;background:' + (document.documentElement.dataset.theme === 'light' ? '#000' : '#fff') + ';z-index:3000;pointer-events:none'; document.body.appendChild(home);
}); await p.waitForTimeout(400); };
const browser = await chromium.launch({ channel: 'chromium', args: ['--enable-gpu', '--ignore-gpu-blocklist', '--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
for (const [tag, base] of [['before', BEFORE], ['after', AFTER]]) for (const theme of ['dark', 'light']) try {
  const context = await browser.newContext({ ...phone, colorScheme: theme, reducedMotion: 'reduce' });
  const page = await context.newPage();
  page.on('pageerror', e => console.error(`PAGEERROR ${tag} ${e.message}`));
  await page.goto(base + '/account/login'); await page.fill('#email', EMAIL); await page.fill('#password', PASSWORD);
  await page.click('button[type=submit]'); await page.waitForURL(u => !u.pathname.startsWith('/account/login'), { timeout: 20000 });
  const shots = [['home-top', '/', 0], ['home-mid', '/', 0.45], ['home-end', '/', 1], ['media', '/media', 0.12], ['lifeos', '/lifeos', 0], ['finance', '/finance', 0], ['finance-inbox', '/finance', 1]];
  for (const [name, path, at] of shots) {
    await page.goto(base + path); await page.waitForTimeout(1800); await iphone(page);
    await page.evaluate(f => window.scrollTo(0, (document.documentElement.scrollHeight - innerHeight) * f), at);
    await page.waitForTimeout(1600);
    console.error(`AMB ${tag} ${theme} ${name} ` + await page.evaluate(() => { const a = document.querySelector('.ambient'); return a ? [1,2,3].map(n => getComputedStyle(a).getPropertyValue('--amb-' + n)).join(' ') + ' attr=' + document.documentElement.hasAttribute('data-ambient') : 'no layer; scripts=' + [...document.scripts].map(s => s.src.split('/').pop()).join(','); }));
    if (tag === 'after' && theme === 'dark') console.error(`SRC ${name} ` + await page.evaluate(() => { const out = []; document.querySelectorAll("[data-ambient], .cover img, .card[data-module], section[data-module], .glance[data-module], li[data-module]").forEach((el, i) => { if (i < 8) { const r = el.getBoundingClientRect(); out.push(el.tagName + '.' + (el.className || '').toString().slice(0, 20) + ' top=' + Math.round(r.top) + ' h=' + Math.round(r.height) + ' acc=' + getComputedStyle(el).getPropertyValue('--accent').trim() + ' amb=' + el.getAttribute('data-ambient') + ' c=' + JSON.stringify(window.lifehubAmbient.colourOf(el))); } }); return out.join(' || ') + ' MEASURE=' + JSON.stringify(window.lifehubAmbient.measure()); }));
    emit(`${tag}--${theme}-${name}`, await page.screenshot({ type: 'jpeg', quality: 80 }));
  }
  await context.close();
} catch (e) { console.error(tag, theme, 'failed:', e.message.split('\n')[0]); }
await browser.close();
