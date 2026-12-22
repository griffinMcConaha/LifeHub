// Temporary: does this browser draw backdrop blur in a screenshot?
import { chromium, webkit } from 'playwright';
const html = `<body style="margin:0;background:#000">
<div style="height:300px;background:repeating-linear-gradient(90deg,#f33 0 20px,#3f3 20px 40px,#33f 40px 60px)"></div>
<div style="position:fixed;left:20px;top:80px;width:300px;height:140px;border-radius:30px;background:rgb(255 255 255/.15);-webkit-backdrop-filter:blur(20px);backdrop-filter:blur(20px)"></div></body>`;
const runs = [
  ['webkit', () => webkit.launch()],
  ['chromium-new', () => chromium.launch({ channel: 'chromium' })],
  ['chromium-swiftshader', () => chromium.launch({ channel: 'chromium', args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] })],
  ['chromium-headed-xvfb', () => chromium.launch({ channel: 'chromium', headless: false })],
  ['webkit-headed-xvfb', () => webkit.launch({ headless: false })],
];
for (const [name, launch] of runs) try {
  const b = await launch(); const p = await b.newPage({ viewport: { width: 340, height: 300 } });
  await p.setContent(html); await p.waitForTimeout(500);
  const b64 = (await p.screenshot({ type: 'jpeg', quality: 70 })).toString('base64');
  const n = Math.ceil(b64.length / 8000);
  for (let i = 0; i < n; i++) console.log(`SHOT ${name} ${i + 1}/${n} ${b64.slice(i * 8000, (i + 1) * 8000)}`);
  await b.close();
} catch (e) { console.log('FAIL', name, e.message.split('\n')[0]); }
