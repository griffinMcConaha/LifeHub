// Finance regressions: narrow rows, real long-note markup, transfers and same-page query links.
// Run against the demo: BASE_URL=http://localhost:5249 BROWSER=webkit node finance.mjs
import assert from 'node:assert/strict';
import { chromium, webkit } from 'playwright';
const base = (process.env.BASE_URL ?? 'http://localhost:5249').replace(/\/$/, '');
const browser = await (process.env.BROWSER === 'webkit' ? webkit : chromium).launch();
try {
  for (const scheme of ['dark', 'light']) {
    const context = await browser.newContext({ viewport: { width: 390, height: 844 }, colorScheme: scheme, isMobile: true, hasTouch: true });
    const page = await context.newPage();
    await page.goto(base + '/account/login');
    await page.fill('#email', 'demo@lifehub.example');
    await page.fill('#password', 'vinyl-demo-2026');
    await page.click('button[type=submit]');
    await page.waitForURL(u => !u.pathname.startsWith('/account/login'));
    for (const width of [320, 390, 430, 768, 1280]) {
      await page.setViewportSize({ width, height: 900 });
      await page.goto(base + '/finance/recurring');
      await page.locator('.fin-bill').first().waitFor();
      const name = page.locator('.fin-bill .fin-strong').first();
      await name.evaluate(el => { el.textContent = 'A long subscription and recurring investment membership'; });
      if (width === 320) await page.addStyleTag({ content: 'html { font-size: 24px !important; }' });
      assert.deepEqual(await page.locator('.fin-bill').evaluateAll(rows => rows.flatMap(row => {
        const name = row.querySelector('.fin-grow').getBoundingClientRect();
        const amount = row.querySelector('.fin-bill-amount').getBoundingClientRect();
        const date = row.querySelector('.fin-when').getBoundingClientRect();
        const button = row.querySelector('button')?.getBoundingClientRect();
        const problems = [];
        if (name.right > amount.left - 3) problems.push('name overlaps amount');
        if (button && date.right > button.left - 3) problems.push('date overlaps button');
        if (button && button.height < 43.5) problems.push('short button');
        return problems;
      })), [], `${scheme} ${width}: bill layout`);
      assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1), `${scheme} ${width}: page overflow`);
      await page.goto(base + '/finance/transactions');
      const note = page.locator('.fin-note-more').first();
      await note.waitFor();
      assert.ok(await note.locator('summary').isVisible());
      for (let i = 0; i < 2; i++) {
        await note.locator('summary').click();
        assert.equal(await note.evaluate(el => el.open), i === 0);
        assert.ok(await note.locator('summary').isVisible(), 'note can still be collapsed');
        if (width <= 640) {
          assert.deepEqual(await page.locator('.fin-tx tbody tr:not(.fin-day)').evaluateAll(rows => rows.flatMap(row => {
            const desc = row.querySelector('[data-label=Description]').getBoundingClientRect();
            const category = row.querySelector('[data-label=Category]').getBoundingClientRect();
            return category.top < desc.bottom - .5 ? ['note overlaps category'] : [];
          })), [], `${scheme} ${width}: note layout`);
        }
      }
      const transfer = page.locator('.fin-tx tr', { hasText: 'Wallet cashout' });
      assert.match(await transfer.locator('[data-label=Amount]').innerText(), /Transfer/);
      assert.doesNotMatch(await transfer.locator('[data-label=Amount]').innerText(), /[−+]/);
      assert.equal(await transfer.locator('.fin-tag').count(), 0, 'no empty category pill');
    }
    await page.goto(base + '/finance/transactions?q=Sunoco');
    await page.locator('.fin-tx').waitFor();
    await page.waitForLoadState('networkidle');
    await page.evaluate(() => Blazor.navigateTo('/finance/transactions?q=Noodle'));
    await page.waitForFunction(() => document.querySelector('input[type=search]')?.value === 'Noodle');
    await page.waitForFunction(() => document.querySelector('.fin-tx')?.textContent.includes('Noodle bar'));
    assert.doesNotMatch(await page.locator('.fin-tx').innerText(), /Sunoco/i);
    await page.goto(base + '/finance/cashflow');
    await page.waitForLoadState('networkidle');
    await page.getByRole('button', { name: '90 days', exact: true }).click();
    await page.waitForFunction(() => document.querySelector('[aria-label="Forecast horizon"] button:last-child')?.getAttribute('aria-pressed') === 'true');
    for (const path of ['/lifeos/health', '/finance/review']) {
      await page.goto(base + path);
      await page.locator('.card').first().waitFor();
      assert.equal(await page.locator('.page-broken').count(), 0);
    }
    await context.close();
  }
  console.log('Finance regressions passed: 5 widths, enlarged text, both themes, notes, transfers and query navigation.');
} finally { await browser.close(); }
