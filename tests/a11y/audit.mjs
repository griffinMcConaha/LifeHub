// Accessibility audit for LifeHub, run against a demo instance (sample data, shared sign-in).
//   BASE_URL=http://localhost:5249 node audit.mjs
// Checks, on every screen at desktop and phone size, in the dark and light themes
// (THEMES=dark or THEMES=light runs one; the browser's colour scheme drives "Match this device"):
//   1. axe-core, WCAG 2.0–2.2 A and AA rules (contrast included);
//   2. touch targets: every visible control is at least 44×44 px (links inside running text excepted,
//      as WCAG 2.5.8 allows);
//   3. keyboard: every element reachable with Tab shows a visible focus indicator;
//   4. card widths (phone): a card alone in its row spans the page, like the cards above and below it;
//   5. a few things only a real browser shows (once, at desktop size): shortcuts while typing, Escape on
//      the bell's list, and a photo the browser can't open.
// Exits 1 if anything fails, and prints each problem with the screen and element.
import { chromium, webkit } from 'playwright';
import { AxeBuilder } from '@axe-core/playwright';

const BASE = (process.env.BASE_URL ?? 'http://localhost:5249').replace(/\/$/, '');
const EMAIL = 'demo@lifehub.example';
const PASSWORD = 'vinyl-demo-2026';
const MIN_TARGET = 44;
const MAX_TABS = 120;
// A small plain photo for "From a photo"; the demo's sample reader reads it as a sample record.
const SAMPLE_PHOTO = 'iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAIAAADYYG7QAAAAS0lEQVR4nO3OMQHAIADAMEDNRKATvfv39GRHoiDz7Gf8ybod+BIqQkWoCBWhIlSEilARKkJFqAgVoSJUhIpQESpCRagIFaEiVITKC8FbAVo1H3Y9AAAAAElFTkSuQmCC';

const themes = (process.env.THEMES ?? 'dark,light').split(',').map(t => t.trim()).filter(Boolean);
const viewports = [
  { name: 'desktop', viewport: { width: 1280, height: 900 } },
  { name: 'phone', viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true },
];

// Screens are paths, or functions that bring the page into a state (an open dialog, search results).
// `viewport: 'phone'` (or 'desktop') checks a screen at that size only.
const screens = [
  { name: 'Sign in', path: '/account/login', signedOut: true },
  { name: 'Home', path: '/' },
  { name: 'Library', path: '/media' },
  { name: 'Record', path: '/media', then: async p => { await p.locator('a[href^="/media/item/"]').first().click(); await settle(p); } },
  { name: 'Add', path: '/media/add' },
  { name: 'Add, results', path: '/media/add', then: async p => { await p.fill('#add-query', 'a'); await p.press('#add-query', 'Enter'); await settle(p, 2500); } },
  { name: 'Add, from a photo', path: '/media/add', then: async p => {
    await p.setInputFiles('.snap-card input[type=file]', { name: 'sleeve.png', mimeType: 'image/png', buffer: Buffer.from(SAMPLE_PHOTO, 'base64') });
    await p.waitForSelector('.snap-thumb img');
    await p.click('text=Find this record');
    await p.waitForSelector('#r-artist', { timeout: 20000 });
    await settle(p, 2500);
  } },
  { name: 'Bulk add', path: '/media/bulk' },
  { name: 'Bulk paste', path: '/media/bulk/paste' },
  { name: 'Bulk shelf', path: '/media/bulk/shelf' },
  // One tap adds; an edition already owned (the second time round) asks for its copy first (decision 058).
  { name: 'Shelf session, just added', path: '/media/bulk/shelf', then: async p => {
    await p.fill('#s-shelf', 'Shelf 1'); await p.getByRole('button', { name: 'Start scanning' }).click(); await p.waitForSelector('#add-query'); await settle(p, 400);
    await p.fill('#add-query', 'Harbour Lights'); await p.press('#add-query', 'Enter');
    await p.locator('button.candidate').first().click();
    const copy = p.getByRole('button', { name: /^Add (another copy|to library)/ });
    await p.locator('.just-added').or(copy).first().waitFor();
    if (await copy.count()) await copy.click();
    await p.locator('.just-added').waitFor(); await settle(p, 400);
  } },
  { name: 'Discogs import', path: '/media/bulk/discogs' },
  { name: 'Shelf map', path: '/media/shelves' },
  { name: 'Lent out', path: '/media/loans' },
  { name: 'Record, lend form', path: '/media', then: async p => { await p.locator('a[href^="/media/item/"]').last().click(); await settle(p); const lend = p.getByRole('button', { name: 'Lend…' }).first(); if (await lend.count()) { await lend.click(); await settle(p, 400); } } },
  { name: 'Shelf dividers', path: '/media/shelves?view=dividers' },
  { name: 'Shelf labels', path: '/media/shelves?view=labels' },
  { name: 'Wishlist', path: '/media/wishlist' },
  { name: 'Wishlist, shop planned', path: '/media/wishlist', then: async p => { await p.fill('#plan-budget', '70'); await p.getByRole('button', { name: 'Plan', exact: true }).click(); await settle(p, 300); } },
  { name: 'Price watch', path: '/media/price-watch' },
  { name: 'Price watch, LEGO form', path: '/media/price-watch', then: async p => { await p.selectOption('#pw-kind', 'Lego'); await settle(p, 300); } },
  { name: 'Match later', path: '/media/match-later' },
  { name: 'Played', path: '/media/played' },
  { name: 'Stats', path: '/media/stats' },
  { name: 'Spotify & Steam', path: '/media/streaming' },
  { name: 'Spotify & Steam, prices checked', path: '/media/streaming', then: async p => { await p.getByRole('button', { name: 'Check prices' }).click(); await p.getByText(/Lowest Discogs listings|Found listings/).waitFor({ timeout: 15000 }); await settle(p, 300); } },
  { name: 'Spotify & Steam, all time', path: '/media/streaming', then: async p => { await p.getByRole('button', { name: 'All time' }).click(); await settle(p, 300); } },
  { name: 'Game, log a session', path: '/media?tab=games', then: async p => { await p.locator('a[href^="/media/item/"]', { hasText: 'Starfall Tactics' }).first().click(); await settle(p); await p.getByRole('button', { name: 'Log a session' }).click(); await settle(p, 300); } },
  { name: 'NFC tags', path: '/media/tags' },
  { name: 'NFC tags, collection stickers', path: '/media/tags', then: async p => { const make = p.getByRole('button', { name: /Make links for vinyl/ }); if (await make.count()) await make.click(); await p.locator('.collection-tag').first().waitFor(); await settle(p, 300); } },
  { name: 'Sticker not set up', path: '/media/tags?code=abcd23' },
  { name: 'Library, empty collection', path: '/media?tab=music&format=cassette' },
  { name: 'Sticker confirm', path: '/media/tags', then: async p => { const id = await p.locator('#tag-record').inputValue(); await p.goto(BASE + '/media/tap/' + id); await settle(p); } },
  { name: 'Sticker logged', path: '/media/tags', then: async p => { const id = await p.locator('#tag-record').inputValue(); await p.goto(BASE + '/media/tap/' + id); await settle(p); await p.getByRole('button', { name: 'Log a play' }).click(); await p.locator('.tap-status').waitFor(); await settle(p, 300); } },
  { name: 'Discover', path: '/media/discover' },
  { name: 'Discover, artists looked up', path: '/media/discover', then: async p => { await p.getByRole('button', { name: /Look them up/ }).click(); await p.getByRole('button', { name: /Look them up again/ }).waitFor({ timeout: 15000 }); await settle(p, 300); } },
  { name: 'Insights', path: '/insights' },
  { name: 'Calendar month', path: '/calendar' },
  { name: 'Calendar week', path: '/calendar', then: async p => { await p.getByRole('button', { name: 'Week', exact: true }).click(); await settle(p); } },
  { name: 'Calendar add block', path: '/calendar', then: async p => { await p.locator('.cal-add summary').click(); await settle(p, 300); } },
  { name: 'Cavs', path: '/cavs' },
  { name: 'Cavs, my plan', path: '/cavs', then: async p => { await p.getByRole('button', { name: 'My plan', exact: true }).click(); await settle(p); } },
  { name: 'Cavs, add an event', path: '/cavs', then: async p => { await p.locator('.cv-add summary').first().click(); await settle(p, 300); } },
  { name: 'Closet', path: '/closet' },
  // The demo's sample reader answers within seconds; the queue card and the unsure hints are what's new to check.
  { name: 'Closet, photo added', path: '/closet', then: async p => {
    await p.setInputFiles('.closet input[type=file]', { name: 'shirt.png', mimeType: 'image/png', buffer: Buffer.from(SAMPLE_PHOTO, 'base64') });
    await p.locator('.cl-queue').getByRole('button', { name: /^Check/ }).waitFor({ timeout: 20000 }); await settle(p);
  } },
  { name: 'Closet, check a piece', path: '/closet', then: async p => { await p.locator('.cl-tile', { hasText: 'To check' }).first().click(); await p.locator('[role=dialog]').waitFor(); await p.locator('.cl-more summary').click(); await settle(p, 400); }, scope: '[role=dialog]' },
  { name: 'Closet, new piece', path: '/closet', then: async p => { await p.getByRole('button', { name: 'Type one in' }).click(); await p.locator('[role=dialog]').waitFor(); await settle(p, 400); }, scope: '[role=dialog]' },
  { name: 'What to wear', path: '/closet/wear', then: async p => { await p.getByRole('button', { name: 'Today', exact: true }).click(); await p.getByRole('button', { name: /^Wear this/ }).first().waitFor(); await settle(p); } },
  { name: 'What to wear, picked', path: '/closet/wear', then: async p => {
    // Tomorrow, so today's ideas stay there for the other passes. From 8 PM the page opens on tomorrow by itself.
    await p.getByRole('button', { name: 'Tomorrow', exact: true }).click(); await settle(p);
    const clear = p.getByRole('button', { name: 'Pick something else' });
    if (!await clear.isVisible()) await p.getByRole('button', { name: /^Wear this/ }).first().click();
    await clear.waitFor(); await settle(p);
  } },
  { name: 'What to wear, dressed up', path: '/closet/wear', then: async p => { await p.getByRole('button', { name: 'Today', exact: true }).click(); await settle(p); await p.getByRole('button', { name: /^Mild/ }).click(); await p.getByRole('button', { name: 'Dressed up' }).click(); await settle(p); } },
  { name: 'Closet gaps', path: '/closet/gaps' },
  { name: 'Insights overview', path: '/insights' },
  { name: 'Reminders', path: '/insights/reminders' },
  { name: 'Ask', path: '/insights/ask' },
  { name: 'Sunday review', path: '/insights/week' },
  { name: 'Sunday review, week before', path: '/insights/week', then: async p => { await p.getByRole('link', { name: 'Week before', exact: true }).click(); await settle(p); } },
  { name: 'Year in review', path: '/insights/year' },
  { name: 'Hobby roundup', path: '/insights/roundup' },
  { name: 'Ask answers and a draft', path: '/insights/ask', then: async p => {
    for (const q of ['How much did I spend on dining out this month?', 'Remind me to call the dentist tomorrow at 9am']) {
      await p.fill('#ask-input', q); await p.press('#ask-input', 'Enter'); await settle(p, 600);
    } } },
  { name: 'Reminder snooze choices', path: '/insights/reminders', then: async p => { await p.getByRole('button', { name: /^Snooze/ }).first().click(); await settle(p, 300); } },
  { name: 'New reminder sheet', path: '/insights/reminders', then: async p => { await p.getByRole('button', { name: 'New reminder' }).click(); await p.locator('[role=dialog]').waitFor(); await settle(p, 400); }, scope: '[role=dialog]' },
  { name: 'Finance', path: '/finance' },
  { name: 'Finance transactions', path: '/finance/transactions' },
  { name: 'Finance spending', path: '/finance/spending' },
  { name: 'Finance cash flow', path: '/finance/cashflow' },
  { name: 'Finance recurring', path: '/finance/recurring' },
  { name: 'Finance money review', path: '/finance/review' },
  { name: 'Tasks, inbox', path: '/lifeos/tasks' },
  { name: 'Tasks, routine setup', path: '/lifeos/tasks', then: async p => { await p.getByRole('button', { name: 'Set up automatic tasks', exact: true }).click(); await p.locator('#routine-group').waitFor(); await settle(p, 300); }, scope: '[role=dialog]' },
  { name: 'Tasks, routine schedule', path: '/lifeos/tasks', then: async p => { await p.getByRole('button', { name: 'Set up automatic tasks', exact: true }).click(); await p.locator('#routine-group').selectOption('admin'); await p.locator('.routine-adjust summary').first().click(); await settle(p, 300); }, scope: '[role=dialog]' },
  { name: 'Tasks, lists', path: '/lifeos/tasks?view=lists' },
  { name: 'Tasks, compact editor', path: '/lifeos/tasks', then: async p => { await p.locator('.task-composer').getByRole('button', { name: 'More options', exact: true }).click(); await settle(p, 300); }, scope: '[role=dialog]' },
  { name: 'Tasks, dates', path: '/lifeos/tasks', then: async p => { await p.locator('.task-composer').getByRole('button', { name: 'More options', exact: true }).click(); await p.getByRole('dialog').getByRole('button', { name: /^When/ }).click(); await settle(p, 300); }, scope: '[role=dialog]' },
  { name: 'Tasks, move', path: '/lifeos/tasks?view=lists', then: async p => { await p.getByRole('button', { name: /^Move\b/ }).first().click(); await settle(p, 300); }, scope: '[role=dialog]' },
  { name: 'Tasks, plan', path: '/lifeos/tasks?view=lists', then: async p => { await p.locator('.task-row-chips button').first().click(); await settle(p, 300); }, scope: '[role=dialog]' },
  { name: 'Home care', path: '/lifeos/home' },
  { name: 'Home care, task packs', path: '/lifeos/home', then: async p => { await p.getByRole('button', { name: 'Choose task pack', exact: true }).click(); await settle(p, 300); } },
  { name: 'Home care, adjusted pack', path: '/lifeos/home', then: async p => {
    await p.getByRole('button', { name: 'Choose task pack', exact: true }).click();
    await p.locator('#home-pack-picker').selectOption('reset');
    const item = p.locator('[aria-labelledby="pack-title-reset-closet"]');
    await item.locator('.home-pack-edit summary').click();
    await item.locator('.home-pack-select').check();
    await item.getByRole('combobox', { name: /^Comes back/ }).selectOption('Month');
    await settle(p, 300);
  } },
  { name: 'Home care, chore editor', path: '/lifeos/home', then: async p => { await p.getByRole('button', { name: 'Add chore', exact: true }).click(); await settle(p, 300); } },
  { name: 'Home care, storage note', path: '/lifeos/home', then: async p => { await p.getByRole('button', { name: 'Add storage note', exact: true }).click(); await settle(p, 300); } },
  { name: 'Debugging labs', path: '/lifeos/study/labs' },
  { name: 'Debugging labs, repaired', path: '/lifeos/study/labs', then: async p => {
    await p.locator('input[name=lab-prediction]').first().check(); await p.getByRole('button', { name: 'Run the simulation', exact: true }).click();
    await p.locator('input[name=lab-repair]').nth(1).check(); await p.getByRole('button', { name: 'Test this repair', exact: true }).click(); await settle(p, 300);
  } },
  { name: 'Health trends', path: '/lifeos/health' },
  { name: 'Finance bill calendar', path: '/finance/recurring', then: async p => { await p.getByRole('button', { name: 'Calendar', exact: true }).click(); await settle(p); } },
  { name: 'Mark paid dialog', path: '/finance/recurring', then: async p => { await p.getByRole('button', { name: /^Mark paid/ }).first().click(); await p.locator('[role=dialog]').waitFor(); await settle(p, 400); }, scope: '[role=dialog]' },
  { name: 'LifeOS today', path: '/lifeos' },
  { name: 'LifeOS week', path: '/lifeos/week' },
  { name: 'Task editor', path: '/lifeos', then: async p => { await p.getByRole('button', { name: /^Edit / }).first().click(); await p.locator('[role=dialog]').waitFor(); await settle(p, 400); }, scope: '[role=dialog]' },
  { name: 'Task editor, repeating', path: '/lifeos/week', then: async p => { await p.getByRole('button', { name: 'New task' }).click(); await p.locator('[role=dialog]').waitFor(); await p.getByRole('dialog').getByRole('button', { name: /^Repeat/ }).click(); await p.selectOption('#te-repeat', 'Month'); await settle(p, 400); }, scope: '[role=dialog]' },
  { name: 'Common blocks', path: '/lifeos/week', then: async p => { await p.locator('#routine').getByRole('button', { name: /Common blocks/ }).click(); await p.locator('[role=dialog]').waitFor(); await settle(p, 400); }, scope: '[role=dialog]' },
  { name: 'Suggestion settings', path: '/lifeos/week', then: async p => { await p.locator('#suggestions').getByRole('button', { name: /Settings/ }).click(); await p.locator('[role=dialog]').waitFor(); await settle(p, 400); }, scope: '[role=dialog]' },
  { name: 'Routine editor', path: '/lifeos/week', then: async p => { await p.locator('#routine').getByRole('button', { name: /Gym/ }).click(); await p.locator('[role=dialog]').waitFor(); await settle(p, 400); }, scope: '[role=dialog]' },
  { name: 'LifeOS timeline', path: '/lifeos/timeline' },
  { name: 'LifeOS board', path: '/lifeos/board' },
  { name: 'LifeOS habits', path: '/lifeos/habits' },
  { name: 'Stop tracking dialog', path: '/lifeos/habits', then: async p => { await p.getByRole('button', { name: /^Stop tracking/ }).first().click(); await p.locator('[role=dialog]').waitFor(); await settle(p, 400); }, scope: '[role=dialog]' },
  { name: 'LifeOS goals', path: '/lifeos/goals' },
  { name: 'Weekly review, slipped', path: '/lifeos/review', then: async p => { await p.getByRole('button', { name: 'Next', exact: true }).click(); await settle(p, 500); } },
  { name: 'Weekly review, top three', path: '/lifeos/review', then: async p => { for (let i = 0; i < 4; i++) { await p.getByRole('button', { name: 'Next', exact: true }).click(); await settle(p, 300); } } },
  { name: 'LifeOS people', path: '/lifeos/people' },
  { name: 'LifeOS decisions', path: '/lifeos/journal' },
  { name: 'Decision review form', path: '/lifeos/journal', then: async p => { await p.getByRole('button', { name: /^Review / }).first().click(); await settle(p, 300); } },
  { name: 'LifeOS work wins', path: '/lifeos/journal?tab=wins' },
  { name: 'LifeOS study', path: '/lifeos/study' },
  { name: 'Study card answer', path: '/lifeos/study', then: async p => { await p.getByRole('button', { name: /^Study all/ }).click(); await settle(p, 300); await p.getByRole('button', { name: 'Show answer' }).click(); await settle(p, 300); } },
  { name: 'Study quiz', path: '/lifeos/study', then: async p => { await p.getByRole('button', { name: 'Quiz all decks' }).click(); await settle(p, 300); await p.getByRole('button', { name: 'Show answer' }).click(); await settle(p, 300); } },
  // Questions first, then explain it back (decision 069). A pass that already opened the lesson starts there.
  { name: 'Study questions', path: '/lifeos/study', then: async p => { const check = p.getByRole('button', { name: 'Check my answers' }); if (await check.count()) { await check.click(); await settle(p, 300); } } },
  { name: 'Study explain it back', path: '/lifeos/study', then: async p => {
    const check = p.getByRole('button', { name: 'Check my answers' });
    if (await check.count()) { await check.click(); await settle(p, 300); await p.getByRole('button', { name: 'Read the lesson' }).click(); await settle(p, 300); }
    await p.getByRole('button', { name: 'Explain it back' }).click(); await settle(p, 300);
    await p.getByLabel(/^Explain it in your own words/).fill('It lines fields up to their size, so order changes the padding.');
    await p.locator('section[aria-labelledby=skill-title]').getByRole('button', { name: /^(Compare with the lesson|Check it)$/ }).click(); await settle(p, 300);
  } },
  { name: 'Study sessions', path: '/lifeos/study', then: async p => { const on = p.getByRole('button', { name: 'Add them to my calendar' }); if (await on.count()) { await on.click(); await settle(p, 500); } } },
  { name: 'Study explain it again', path: '/lifeos/study', then: async p => { const box = p.locator('section[aria-labelledby=review-title] textarea'); if (await box.count()) { await box.fill('From memory: a struct is padded so each member sits on its own alignment.'); await p.locator('section[aria-labelledby=review-title]').getByRole('button', { name: /^(Check it|Compare with the lesson)$/ }).click(); await settle(p, 500); } } },
  { name: 'Study area check', path: '/lifeos/study', then: async p => { await p.locator('section[aria-labelledby=check-title]').getByRole('button').first().click(); await settle(p, 300); await p.getByRole('button', { name: 'Show answer' }).click(); await settle(p, 300); } },
  { name: 'Study cards', path: '/lifeos/study?tab=cards' },
  { name: 'Study progress', path: '/lifeos/study?tab=progress' },
  { name: 'Settings', path: '/settings' },
  // One page per section (decision 056).
  ...['account', 'appearance', 'reminders', 'lifeos', 'collection', 'finance', 'calendar', 'streaming', 'discogs', 'tokens', 'backups', 'export', 'ask']
    .map(s => ({ name: `Settings, ${s}`, path: `/settings/${s}` })),
  { name: 'Not found', path: '/not-found' },
  { name: 'Command palette', path: '/', then: async p => { await p.keyboard.press('Control+k'); await p.locator('[role=dialog]').waitFor(); await p.keyboard.type('a'); await settle(p, 600); }, scope: '[role=dialog]' },
  { name: 'Notifications', path: '/', then: async p => { await p.getByRole('button', { name: /notifications/i }).first().click(); await settle(p, 600); }, scope: '#notifications-panel' },
  // Phones only: the tab bar's More sheet (decision 060), opened from a page that has no tab of its own.
  { name: 'More sheet', path: '/calendar', viewport: 'phone', then: async p => { await p.getByRole('button', { name: /^More/ }).click(); await p.locator('[role=dialog]').waitFor(); await settle(p, 400); }, scope: '[role=dialog]' },
];

// ONLY=regex checks just the screens whose name matches, for a quick local run.
const only = process.env.ONLY ? new RegExp(process.env.ONLY, 'i') : null;
const failures = [];
const fail = (where, kind, detail) => failures.push({ where, kind, detail });

async function settle(page, ms = 900) {
  await page.waitForLoadState('load');
  await page.waitForTimeout(ms);
}

async function signIn(page) {
  await page.goto(BASE + '/account/login');
  await page.fill('#email', EMAIL);
  await page.fill('#password', PASSWORD);
  await page.click('button[type=submit]');
  await page.waitForURL(u => !u.pathname.startsWith('/account/login'), { timeout: 20000 });
  await settle(page);
}

async function axe(page, where, scope) {
  let builder = new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa']);
  if (scope) builder = builder.include(scope);
  const { violations } = await builder.analyze();
  for (const v of violations) {
    for (const node of v.nodes) fail(where, `axe ${v.id} (${v.impact})`, `${node.target.join(' ')} — ${node.failureSummary?.split('\n').slice(1).join(' ').trim() || v.help}`);
  }
}

// Controls smaller than 44×44. A link inside a sentence is exempt; so are controls hidden or
// clipped off-screen (skip links until focused) and native inputs wrapped by a bigger label.
async function targets(page, where, scope) {
  const small = await page.evaluate(({ min, scope }) => {
    const root = scope ? document.querySelector(scope) : document;
    if (!root) return [];
    const sel = 'a[href], button, input:not([type=hidden]), select, textarea, summary, [role=button], [role=tab], [role=option], [role=menuitem], [role=switch], [role=checkbox], [tabindex]:not([tabindex="-1"])';
    const out = [];
    for (const el of root.querySelectorAll(sel)) {
      const r = el.getBoundingClientRect();
      const style = getComputedStyle(el);
      if (r.width === 0 || r.height === 0 || style.visibility === 'hidden' || style.display === 'none') continue;
      if (r.right < 0 || r.bottom < 0 || r.left > innerWidth + 1 && r.top > 0) continue; // off-screen
      if (el.closest('[aria-hidden=true], [inert]')) continue;
      // A <label> for a checkbox or radio is part of its target (clicking it toggles the input).
      const label = el.closest('label') ?? (el.id ? document.querySelector(`label[for="${CSS.escape(el.id)}"]`) : null);
      const labelBox = label?.getBoundingClientRect();
      // An absolutely positioned ::after on the control itself widens the hit area (".btn-sm::after").
      const hit = (() => {
        const a = getComputedStyle(el, '::after');
        if (a.content === 'none' || a.content === 'normal' || a.position !== 'absolute' || a.pointerEvents === 'none') return r;
        // The layer is placed against the nearest positioned box: the control, or a row around it.
        let cb = el;
        while (cb && cb !== document.body && getComputedStyle(cb).position === 'static') cb = cb.parentElement;
        const c = (cb ?? document.body).getBoundingClientRect();
        const px = v => (v.endsWith('px') ? parseFloat(v) : 0);
        const top = c.top + px(a.top), left = c.left + px(a.left);
        const bottom = c.bottom - px(a.bottom), right = c.right - px(a.right);
        return { width: Math.max(r.width, right - left), height: Math.max(r.height, bottom - top) };
      })();
      const big = b => b && b.width >= min - 0.5 && b.height >= min - 0.5;
      if (big(hit) || big(labelBox)) continue;
      const box = hit;
      // Inline links in running text are exempt (WCAG 2.5.8 "inline").
      if (el.tagName === 'A' && style.display === 'inline') {
        const block = el.parentElement?.closest('p, li, td, dd, figcaption, small');
        if (block && block.textContent.trim().length > el.textContent.trim().length + 10) continue;
      }
      const name = (el.getAttribute('aria-label') || el.textContent || el.getAttribute('placeholder') || el.getAttribute('name') || '').trim().replace(/\s+/g, ' ').slice(0, 40);
      out.push(`<${el.tagName.toLowerCase()}${el.id ? '#' + el.id : ''}${el.className && typeof el.className === 'string' ? '.' + el.className.trim().split(/\s+/).slice(0, 2).join('.') : ''}> "${name}" ${Math.round(box.width)}×${Math.round(box.height)}`);
    }
    return out;
  }, { min: MIN_TARGET, scope });
  for (const s of small) fail(where, 'target < 44px', s);
}

// On a phone the page is one column, so a card with no other card beside it should be as wide as the
// page's content. A narrower one (a lone card in a swipe strip, a card shrunk by a flex row) looks out of
// line with the cards around it. Cards inside other cards, sheets and dialogs are left out.
async function widths(page, where) {
  const narrow = await page.evaluate(() => {
    const frame = document.querySelector('.page-frame');
    if (!frame) return [];
    const fs = getComputedStyle(frame), fr = frame.getBoundingClientRect();
    const left = fr.left + parseFloat(fs.paddingLeft), right = fr.right - parseFloat(fs.paddingRight);
    const cards = [...frame.querySelectorAll('.card')].filter(c => {
      const r = c.getBoundingClientRect(), st = getComputedStyle(c);
      return r.width > 0 && r.height > 0 && st.display !== 'none' && st.visibility !== 'hidden'
        && st.position !== 'fixed' && st.position !== 'absolute'
        && !c.parentElement.closest('.card, [role=dialog], dialog');
    });
    const out = [];
    for (const c of cards) {
      const r = c.getBoundingClientRect();
      const beside = cards.some(o => o !== c && (() => { const q = o.getBoundingClientRect(); return q.top < r.bottom - 1 && q.bottom > r.top + 1; })());
      if (beside) continue;
      if (r.left > left + 2 || r.right < right - 2) {
        const title = (c.querySelector('h2, h3, .card-title')?.textContent ?? c.textContent).trim().replace(/\s+/g, ' ').slice(0, 40);
        out.push(`"${title}" is ${Math.round(r.width)}px wide, the page is ${Math.round(right - left)}px`);
      }
    }
    return out;
  });
  for (const n of narrow) fail(where, 'card width', n);
}

// Tab through the page; each focused element must look different from its unfocused self
// (outline, box-shadow, border or background).
async function keyboard(page, where) {
  await page.evaluate(() => { document.activeElement?.blur(); window.scrollTo(0, 0); });
  await page.locator('body').focus().catch(() => {});
  const seen = new Set();
  for (let i = 0; i < MAX_TABS; i++) {
    await page.keyboard.press('Tab');
    const info = await page.evaluate(async waitForPaint => {
      // WebKit can defer focus style recalculation until the next paint. Comparing focused and
      // blurred styles in one synchronous task can therefore report the same style for both.
      const painted = () => waitForPaint ? new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))) : Promise.resolve();
      await painted();
      const el = document.activeElement;
      if (!el || el === document.body) return null;
      const key = el.id || el.outerHTML.slice(0, 120);
      const look = e => { const s = getComputedStyle(e); return [s.outlineStyle !== 'none' && parseFloat(s.outlineWidth) > 0 ? `${s.outlineWidth} ${s.outlineColor}` : '', s.boxShadow, s.borderColor, s.backgroundColor, s.textDecorationLine].join('|'); };
      const focused = look(el);
      // Compare with the same element unfocused.
      el.blur();
      await painted();
      const plain = look(el);
      el.focus({ preventScroll: true });
      const name = (el.getAttribute('aria-label') || el.textContent || el.getAttribute('placeholder') || '').trim().replace(/\s+/g, ' ').slice(0, 40);
      return { key, visible: focused !== plain, label: `<${el.tagName.toLowerCase()}${el.id ? '#' + el.id : ''}> "${name}"` };
    }, process.env.BROWSER === 'webkit');
    if (!info) continue;
    if (seen.has(info.key)) break; // wrapped around
    seen.add(info.key);
    if (!info.visible) fail(where, 'no visible focus', info.label);
  }
  if (seen.size === 0) fail(where, 'keyboard', 'Tab reaches nothing');
}

const behaviours = [
  { name: 'Mac Option+letter while typing', path: '/', check: async page => {
    await page.focus('#home-ask');
    // What a Mac sends for Option+A and Option+N: the character it types, not the letter.
    for (const [key, code] of [['å', 'KeyA'], ['Dead', 'KeyN'], ['π', 'KeyP']]) {
      const taken = await page.evaluate(([key, code]) => !document.activeElement.dispatchEvent(
        new KeyboardEvent('keydown', { key, code, altKey: true, bubbles: true, cancelable: true })), [key, code]);
      if (taken) return `${code} was taken from the field`;
    }
    await settle(page, 400);
    if (await page.locator('[role=dialog]').count()) return 'a sheet opened over the field';
    // Elsewhere, and on a keyboard where Alt types nothing, the shortcut still works.
    await page.keyboard.press('Alt+a');
    await page.locator('[role=dialog]').waitFor({ timeout: 5000 });
  } },
  { name: "Escape on the bell's list", path: '/', check: async page => {
    const bell = page.locator('[aria-controls=notifications-panel]');
    await bell.click();
    await page.locator('#notifications-panel').waitFor();
    await page.evaluate(() => document.activeElement?.blur()); // Safari doesn't focus a clicked button
    await page.keyboard.press('Escape');
    await page.locator('#notifications-panel').waitFor({ state: 'detached', timeout: 5000 });
    if (!await bell.evaluate(b => b === document.activeElement)) return 'focus did not go back to the bell';
  } },
  { name: 'Add, a photo that is not a picture', path: '/media/add', check: async page => {
    await page.fill('#add-query', 'zzqx no such record'); await page.press('#add-query', 'Enter');
    const photo = page.locator('label', { hasText: 'Add a photo of the cover' }).locator('input[type=file]');
    await photo.waitFor({ state: 'attached', timeout: 15000 });
    await photo.setInputFiles({ name: 'broken.jpg', mimeType: 'image/jpeg', buffer: Buffer.from('not a picture') });
    await page.getByRole('alert').filter({ hasText: "couldn't be loaded" }).waitFor({ timeout: 40000 });
    // The page is still alive: the record can be saved without a photo.
    await page.getByRole('button', { name: 'Save to Match later' }).click();
    await page.getByText('Saved to Match later').first().waitFor({ timeout: 5000 });
  } },
];

const browser = await (process.env.BROWSER === 'webkit' ? webkit : chromium).launch();
try {
  for (const theme of themes) for (const vp of viewports) {
    const options = { viewport: vp.viewport, isMobile: vp.isMobile, hasTouch: vp.hasTouch, colorScheme: theme };
    const context = await browser.newContext({ ...options, reducedMotion: 'reduce' });
    const page = await context.newPage();
    page.on('pageerror', e => fail(`${vp.name}, ${theme}`, 'page error', e.message));
    let signedIn = false;
    for (const screen of screens.filter(s => (!only || only.test(s.name)) && (!s.viewport || s.viewport === vp.name))) {
      const where = `${screen.name} (${vp.name}, ${theme})`;
      try {
        if (screen.signedOut) {
          const fresh = await browser.newContext(options);
          const p = await fresh.newPage();
          await p.goto(BASE + screen.path); await settle(p);
          await axe(p, where); await targets(p, where); await keyboard(p, where);
          await fresh.close();
          continue;
        }
        if (!signedIn) { await signIn(page); signedIn = true; }
        await page.goto(BASE + screen.path); await settle(page);
        const applied = await page.evaluate(() => document.documentElement.dataset.theme);
        if (applied !== theme) fail(where, 'theme', `expected data-theme="${theme}", got "${applied}"`);
        if (screen.then) await screen.then(page);
        // A click can leave the page scrolled, with content under the sticky top bar. axe's target-size rule counts
        // the bar's buttons as covering whatever is under them at that moment, so where things land decides the
        // result. Back at the top nothing is under the bar; axe still checks the whole page, scrolled or not.
        await page.evaluate(() => window.scrollTo(0, 0));
        await axe(page, where, screen.scope);
        await targets(page, where, screen.scope);
        if (!screen.scope) await keyboard(page, where);
        if (!screen.scope && vp.name === 'phone') await widths(page, where);
        console.log(`checked ${where}`);
      } catch (e) {
        fail(where, 'could not check', e.message.split('\n')[0]);
      }
    }
    if (vp.name === 'desktop' && theme === themes[0]) {
      for (const b of behaviours.filter(b => !only || only.test(b.name))) {
        try {
          if (!signedIn) { await signIn(page); signedIn = true; }
          await page.goto(BASE + b.path); await settle(page);
          const problem = await b.check(page);
          if (problem) fail(b.name, 'behaviour', problem);
          console.log(`checked ${b.name}`);
        } catch (e) {
          fail(b.name, 'behaviour', e.message.split('\n')[0]);
        }
      }
    }
    await context.close();
  }
} finally {
  await browser.close();
}

if (failures.length) {
  console.log(`\n${failures.length} accessibility problem(s):`);
  for (const f of failures) console.log(`  ${f.where} · ${f.kind} · ${f.detail}`);
  process.exit(1);
}
console.log('\nNo accessibility problems found.');
