# Decisions

Choices made where the brief was ambiguous, conflicted, or left room. Newest last.
Each entry: what was decided, why, and what would change it.

## 001 · .NET 10 (LTS), classic `.sln`

.NET 11 is the newest SDK but it is STS; the brief asks for the current LTS, which is .NET 10.
`dotnet new sln` now produces `.slnx`; the brief names `LifeHub.sln`, so the classic format is
used (`dotnet new sln --format sln`). Package versions are pinned centrally in
`Directory.Packages.props` (EF Core 10.0.x, Npgsql 10.0.x).

## 002 · One provider-specific DbContext per database

EF Core migrations are provider-specific. `LifeHubDbContext` holds the model; two thin subclasses
(`SqliteLifeHubDbContext`, `PostgresLifeHubDbContext`) each own a migration folder under
`Infrastructure/Data/Migrations/{Sqlite,Postgres}`. Application code depends only on
`LifeHubDbContext` / `IDbContextFactory<LifeHubDbContext>`. CI fails if either migration set is
behind the model (`dotnet ef migrations has-pending-model-changes`).

## 003 · First-run owner account via a one-time setup code

"One user created on first run" could mean credentials in configuration or a setup screen.
Credentials in an env file would leave a password sitting on the server, and an open setup screen
would let whoever reaches the site first claim it. Instead: when no user exists, the app logs a
random setup code; `/setup` requires it, creates the single owner, and then disappears.
Lockout: 5 failed attempts → 15 minutes (replaced by decision 067). Passwords: minimum 12 characters, no composition rules.

## 004 · Sign-in covers everything except the Blazor framework script

A fallback authorization policy requires sign-in on every endpoint. The sign-in page needs CSS,
fonts and `_framework/blazor.web.js`; static assets are mapped with `AllowAnonymous`, and the
fallback policy lets `/_framework/*` through because the framework maps that script without a
hook for endpoint metadata. Covers and photos are **not** static files: they are served by an
authorized endpoint from the storage volume.

## 005 · Keyboard shortcuts

Ctrl/⌘ K opens the palette (as specified). Quick add is Alt N and Played this… is Alt P. There are
no single-letter shortcuts, so screen-reader and speech users are not ambushed (WCAG 2.1.4).
Every palette command also exists in a visible menu: navigation in the sidebar and tab bar,
actions in the quick-add menu, page headers or Settings; a unit test keeps the palette's
"Go to" list in step with the sidebar.

## 006 · Calendar and Insights are placeholders (Calendar: see 024)

The sidebar lists Calendar and Insights, but only Overview, Finance and LifeOS are named as
placeholder pages and Stats/Discovery are out of scope. Calendar and Insights render the same
"coming soon" page so no sidebar link is dead.

## 007 · Secrets in production are Docker secrets, read key-per-file

`/run/secrets/<Section>__<Key>` files are loaded with `AddKeyPerFile`, so the Discogs token and the
Postgres password never appear in an environment variable or compose file. The Postgres password
is merged into the connection string at startup (`Postgres__Password`).

## 008 · CSP allows inline styles

MudBlazor writes its theme as an inline `<style>` element, so `style-src` includes
`'unsafe-inline'`. Scripts stay `'self'` only; the Blazor import map was dropped so no inline
script is needed.

## 009 · Data-protection keys live on the storage volume

Auth cookies and antiforgery tokens are encrypted with ASP.NET Core data-protection keys. They are
persisted under `<StoragePath>/keys` so a redeploy doesn't sign the owner out. That folder is part
of the nightly backup.

## 010 · Album grouping across MusicBrainz and Discogs

`Release.GroupId` is a prefixed key: `discogs-master:<id>` or `mb-group:<mbid>`. When a MusicBrainz
release group links to a Discogs master (MusicBrainz URL relationships), the Discogs master is used,
so a record scanned via MusicBrainz and later imported from Discogs lands on the same library tile.
Without that link, a MusicBrainz group and a Discogs master stay separate tiles: guessing by
artist + title could wrongly merge albums like "Greatest Hits".

Exact duplicates (same Discogs release id or MusicBrainz release id) reuse the existing `Release`
and add a `Copy`; same group, different pressing creates a new `Release` that rolls up into the
same tile. One `LibraryWriter.AddCopyAsync` path serves every add method, and the tests run it
for Scan, Discogs import, List and Manual.

## 011 · Additions to the data model

- `Release.Platform` (games): the brief asks for platform chips on the Games tab but has no field
  for it.
- `Release.CreatedAt`, `Copy.AddedAt`, `WishlistEntry.AddedAt`: needed for "recent" sorting,
  "added" in the CSV and undo.
- `Copy.DiscogsInstanceId`: remembers which Discogs collection item a copy came from, so
  importing again doesn't duplicate it.
- `Track.Sequence`: running order (printed positions don't always sort).
- `PlaySource.Shortcut`: plays logged from the iPhone Shortcut are labelled as such rather than
  "Manual".
- `ApiToken` and `AppSetting` (platform tables) for Shortcut tokens and owner settings.

Tables are prefixed `mv_` (MediaVault) so later modules share the database without clashes.
Enums are stored as text.

## 012 · Images without a server-side image library

Covers come pre-sized from the sources, so there is no resizing on the server. Cover Art Archive:
`front-1200` for the detail page, `front-500` for tiles. Discogs offers only `uri` (600 px) and
`uri150`, which is blurry on a tile, so the 600 px image serves both. A Discogs release that
MusicBrainz links to gets its Cover Art Archive images instead, when there is a front cover. The owner's own photos are resized in the
browser (canvas) before upload, which also keeps phone uploads small. That avoids an image
library with native dependencies on ARM.

## 013 · Valuation reads Discogs' two price signals

Per copy: low = the release's latest lowest-listing price; high = the latest suggested price for
that copy's media grade. If only one exists, the range is that single figure. Copies with no grade
or no price are listed as "not valued". If snapshots ever mix currencies, only the majority
currency is summed.

## 014 · How bulk methods honour "propose, don't execute"

- **Discogs import** shows the whole collection first, with what importing each item would do
  (new, adds another copy, already imported). New items start ticked, because the owner already
  curated that list on Discogs; nothing is added until they press Import, and they can untick
  anything. A Discogs collection item (instance id) is never imported twice; the same release
  under a different instance id adds another copy, as the duplicate rule requires.
- **Paste a list** resolves every line but adds nothing on its own. A single match must be ticked
  (there is a "Tick all single matches" shortcut, still an explicit action); several pressings need
  a pick from a dropdown; owned lines offer "Add a copy"; no match offers "Match later".
- **Shelf session** pre-fills the shelf and default grades for each copy and, unless the session
  asks for it, skips the runout step. The owner still picks the pressing for every record.
  Copies added in a session have `CopySource.ShelfSession`.

## 015 · Search result covers are not shown before adding

Candidate lists show a format icon, not the source's thumbnail: showing it would mean hot-linking
(or downloading covers for records that may never be added). The cover is downloaded once, when the
owner adds the release.

## 016 · Matching the "LifeHub prototype" artifact

The clickable prototype (Dec 8) is the visual reference; the earlier "LifeHub screens" canvas (Dec 2) is older and was used only where the prototype is silent.

Adopted from the prototype:
- Neutral shell chrome. The sidebar, top bar and palette no longer use blue; each module shows its colour as a dot beside its name, and the logo is the three module colours in one mark. Active items keep background + weight + marker, so state is never colour alone.
- Breadcrumb starts at "LifeHub". Quick add is an icon-only outlined button (labelled "Quick add" for screen readers); the search reads "Search or run a command".
- Sidebar footer shows the signed-in account. It reads the name from sign-in, never from config or seed files.
- Library: collection value is a full-width card with the three most valuable copies, followed by Tonight's pick and Match later. Tabs carry icons. The "All" tab offers only the Needs grading filter (format and genre chips appear inside each tab). Tiles show star ratings. "All" ends with a wishlist summary with the latest lowest prices and Mark owned.

Kept different on purpose:
- Covers are the real cover images from our own storage, not the prototype's gradient placeholders.
- The prototype's flip-open detail overlay stays a separate page (/media/item/…) with a View Transition, so it has a URL, works with Back, and needs no server round trip for the animation.
- The prototype's wishlist total and value card use whole-dollar min–max; ours shows "from" the lowest listing, since that's the only price Discogs gives without guessing.
- Finance, LifeOS, the assistant drawer and the overview cards are outside this build's scope (MediaVault first).

## 017 · Shortcuts API: bearer tokens, not the sign-in cookie

`/api/v1` (`GET /pick`, `GET /music?q=`, `POST /plays`) accepts only a bearer token created in Settings. The sign-in cookie is never accepted there, so a page in the browser can't be tricked into calling it (no CSRF surface), and an unauthenticated call gets 401 rather than a redirect to the sign-in page.

- Tokens are `lh_` + 32 random bytes. Only a SHA-256 hash and a short prefix are stored; the token is shown once. Each can be revoked, and "last used" is recorded.
- `POST /plays` takes a release id or a title. A Shortcut can't show a picker mid-request, so a title that matches more than one record returns 409 with the matches and logs nothing (propose, don't execute).
- The API is off in demo mode.
- Tested end to end through the real pipeline (`ShortcutsApiTests`).

## 018 · Real MusicBrainz, Cover Art Archive and Discogs clients

- **Discogs needs the token for everything.** As of December 2026 Discogs answers 401 to unauthenticated calls, release pages included. Without a token the Discogs source is shown as unavailable with a note; MusicBrainz still works on its own.
- **Spacing and retries.** One request per second per API, shared by every caller (MusicBrainz's rule; Discogs allows 60 a minute). 429 and 5xx are retried with exponential backoff and Retry-After. Searches are cached for an hour and release details for a day, in memory.
- **Covers.** Downloaded once, server-side, only over HTTPS from the Cover Art Archive, archive.org (where it redirects) and Discogs' image hosts. Each redirect is re-checked, non-images and files over 15 MB are refused. One quick retry only: adding a record waits for its cover, and a missing cover shouldn't hold that up. If it fails, the record is added without one.
- **User-Agent.** "LifeHub/1.0 ( contact )" with `MusicBrainz:ContactEmail`, as MusicBrainz asks; "(self-hosted)" when it isn't set. The Discogs token is only ever set as a header on the Discogs client.
- **Fixtures.** The MusicBrainz tests run against real recorded responses. The Discogs fixtures are hand-written to the documented shapes with fictional data, because no token was available while building; replace them with recorded ones once there is.

## 019 · Pushing to Discogs and the price check

- **Push is opt-in** (Settings › Discogs, off by default). After a manual add or a list import, the release goes to the owner's "Uncategorized" folder and the copy keeps the Discogs instance id, so it is never sent twice. Copies that came from a Discogs import, sample records and MusicBrainz-only pressings are never sent. Undo in LifeHub doesn't remove it from Discogs, and the Done step says so. With the offline sample catalog nothing is sent and nothing is claimed.
- **Prices** are checked every 6 hours (and from Settings › Check prices now) for releases that have copies or open wishlist entries. Each check replaces the release's earlier dated snapshots: the lowest listing plus per-grade suggestions (decision 050, Discogs data age). Values are worked out from the snapshots when shown, never stored. Records that fail are counted and noted; the rest still update.

## 020 · Rate limits, notifications and the demo sign-in

- **Rate limits** per client address (the real one, from Caddy's X-Forwarded-For): 10 sign-in or setup posts a minute, 120 API calls a minute. Lockout still applied to the account itself (until decision 067); the rate limit also covers guesses at addresses that aren't the account. Pages are never limited.
- **Notifications** only list things that need the owner: a failed or overdue backup (and "none yet" on a production server, never on a development machine), a price check where some records failed (for a day), and records waiting in Match later. Nothing is stored; each is worked out when the bell loads.
- **The demo's shared account** is created at start-up with lockout off, because one visitor's wrong guesses would otherwise lock out every visitor.

## 021 · Security review: sign-out, return links and headers

- **Sign-out checks the page token.** It is a plain POST with no form fields, which the antiforgery middleware doesn't reject on its own, so another site could have signed the owner out. It now answers 400 without the token.
- **Return links after sign-in** must be a path on this site. Anything a browser could read as another host (`//x`, `/\x`, a backslash, whitespace or control characters that browsers strip, a scheme) goes to the home screen instead. One shared helper, `ReturnUrls.Safe`, with tests for each case.
- **Headers come from the app as well as Caddy**, so a stack run behind another proxy isn't left without them: CSP, X-Frame-Options, nosniff, Referrer-Policy, COOP and Permissions-Policy. Caddy's CSP is now a fallback only (`?`), so the stricter sandboxed policy on cover files survives. Blazor's own `frame-ancestors 'self'` header is turned off because the full policy already says `'none'`. CSP is skipped in Development, where hot reload injects scripts. Checked in a published build over HTTPS: no violations on the home, library, record, add and settings screens.
- **Reviewed and left as is:** cookies (HttpOnly, Secure in production, SameSite=Lax), first-run setup (refused once an owner exists; 40-bit one-time code compared in constant time and rate-limited), API tokens (stored as SHA-256, compared in constant time), cover files (behind sign-in, path escapes refused, now covered by tests), and backups (dumps written with mode 600, checked in CI).

## 022 · Finance reads the budget workbook; the sheet stays the master

- **The Google Sheet is the source of truth.** LifeHub reads it (Transactions, Accounts & Goals, Recurring Bills, Net Worth History, Review Inbox, Categorization Rules) and shows its own views. It keeps the read in memory only: no finance rows go in LifeHub's database, backups or logs. Everything shown (month totals, net worth, bills due) is worked out from that read when shown.
- **Tables are found by their header names**, not cell positions, so blocks can move around in the sheet. Only the tab names and the header names in `BudgetSheet` need to stay stable. A missing tab or table is shown as a problem on the page; the rest still loads.
- **Totals use the sheet's own calculated columns** (Net spending, Spending Month, Budget section) so LifeHub and the sheet always agree. LifeHub doesn't re-implement the sheet's rules.
- **Suggestions come from the sheet's Categorization Rules** (longest matching pattern wins). No model, hosted or local.
- **Small writes, confirmed first** (asked Dec 9, 2026: "Read + small writes"): setting a transaction's Category and Need / Want, and ticking a bill's Paid box. Each is proposed, written only after the owner confirms, refused if the row no longer matches what was shown or the cell holds a formula, and followed by a fresh read. Nothing else in the sheet is ever written.

## 023 · LifeOS keeps its own data; the Command Center comes across once

- **LifeHub owns LifeOS data** (tasks, projects and steps, goals, habits, the daily schedule, check-ins, weekly reviews), in its own `lo_` tables, backed up with everything else. Unlike Finance, there is no live sheet to defer to: the Personal Command Center was an Airtable base, and its Google Sheet is a backup, not a working copy. Running two masters would mean writing sync rules for every field.
- **The shapes follow the Command Center tables** (Actions, Projects, Project Steps, Goals, Daily Schedule, Health & Energy), so nothing is lost on the way in: statuses, priorities ("Top 3" included), focus dates, due dates, links, waiting-on, step phases and sequence, block types and energy.
- **Import is one-time and confirmed.** LifeHub reads the backup sheet (same free service account as Finance), shows how many of each it would add and any rows it can't use, and adds nothing until the owner presses Import. Each row keeps its Airtable record id, so importing again only brings across what's new. Select suffixes (" [sel…]") are stripped; links (" [rec…]") join steps to their projects.
- **Nothing derived is stored**: project progress (done steps over all steps), goal progress (entries in the current day/week/month/year, a project's steps, or the Finance goal of the same name), habit rates (last 7 and 30 days, no streaks), today's capacity, and the weekly review's done and slipped lists are all worked out when shown. The Command Center's stored "Progress %", "Current" and score columns are not imported.
- **Suggestions are rules, not a model**: capacity follows the morning check-in (energy 1–2 takes a third off, 5 adds an hour), and next week's top-three ideas are what slipped, then open Top 3 / High tasks, then each active project's next step. The owner picks; nothing is planned for them.
- **Not brought across (yet):** Waiting On (kept as a field on tasks), Decision Log, Connections, Sinking Funds (Finance has these) and the JOB-* tables (the job search keeps its own tracker). Decision 046 later added LifeOS pages for waiting on, decisions and people, and the import now reads the Waiting On and Decision Log tabs. The Connections tab lists services (GitHub, Gmail…), not people, so it stays out.

## 024 · Calendar is a view over the modules, not a store of its own

- **No calendar table.** The Calendar shows LifeOS schedule blocks, tasks on the day they are planned and the day they are due, goal deadlines, and Finance bills, merged on every load (`CalendarViews.Build`). A task planned for its due day shows once, as due. Dropped tasks, skipped blocks, archived goals and inactive bills stay off.
- **The Daily Schedule idea from the Command Center** becomes the day agenda: all-day items first, then blocks in time order with their kind (Anchor, Deep work, Recovery…). Adding a block from the Calendar writes a LifeOS schedule block, the same row the Timeline adds.
- **Month and Week.** Month cells are single buttons with a spoken summary ("December, Wednesday: 3 items, today"), not an ARIA grid, because a grid promises arrow-key navigation; Tab and the Previous/Next buttons cover it. Week shows seven columns only on wide screens and stacks the days otherwise.
- **Kinds are words first.** Each item says Schedule, Planned, Due, Bill or Goal; the colored bar beside it is a second cue, never the only one.
- **No Google Calendar sync** for now: it would need OAuth for a personal account, and propose-don't-execute would mean confirming every write. (Decision 047 later added one-way writes, through the service account instead of OAuth.) Bills come from the budget sheet only when it's connected (or in the demo), so sample bills never appear on someone's real calendar.

## 025 · Insights: reminders first, then cards, then a local Ask

Asked and answered with the owner:

- **Order:** reminders, then insight cards across modules, then **Ask**, a question box over your own data.
- **Reminders live in LifeHub** (`in_reminders`). A reminder is a local date, an optional time and a repeat (daily, weekdays, weekly, monthly, yearly). Times are wall-clock in the server's time zone, so "Mondays at 9" stays at 9 across daylight-saving changes. Monthly on the 31st falls back to the month's last day and returns to the 31st after. Marking a repeating reminder done moves it to its next date after today; a one-off one is stamped done and can be reopened.
- **Where they show:** the bell (due ones), LifeOS Today (due and later today), the Calendar (every date a repeat falls on), and Insights. Snooze offers an hour, this evening (18:00) or tomorrow 9:00. It's a button that shows the choices, not a dropdown that acts as soon as it changes.
- **Links** are a LifeHub path or an https address; anything else is refused when saving. Outside links open in a new tab and aren't used as notification targets.
- **Delivery beyond the app** (ntfy push, email, iPhone Shortcuts) comes next, each optional and off until set up. `SentFor` records which occurrence went out so each goes out once.
- **Ask runs a local model** (Ollama, optional in compose) with a rule-based fallback, so it still works when the model is off and in the public demo. It answers by calling LifeHub's own read-only queries rather than guessing numbers. It may draft a task or reminder, but nothing is saved until the owner confirms. No hosted AI.

## 026 · Reminders leave the app only through channels the owner sets up

- **Three optional channels, all off by default:** ntfy push (free app; your own server or ntfy.sh), email over SMTP with STARTTLS (e.g. a Gmail app password), and iPhone Shortcuts through the existing token API (`/api/v1/reminders`: list due, add, done, snooze). Nothing is paid and nothing is a hosted AI.
- **Secrets stay server-side:** the ntfy token and SMTP password are Docker secrets (`ntfy_token`, `smtp_password`); empty files leave the channel off. Settings shows only on/off and the destination host or address.
- **Each occurrence goes out once.** A background pass every minute sends due reminders to every configured channel and records the occurrence in `SentFor`. If every channel fails it is tried again on the next pass. Occurrences more than 12 hours old are skipped, so switching a channel on doesn't send a backlog. Snoozing or the next repeat counts as a new occurrence.
- **All-day reminders go out at 08:00**, not midnight. In the app they still count as due from the start of the day.
- **Messages carry the title, the time, the notes and a link back** (`Reminders:PublicUrl`, set from `LIFEHUB_DOMAIN`). The reminder text is never written to logs. On the public ntfy.sh server anyone who knows the topic can read it, so the deploy guide says to use a long random topic or your own server.
- **The public demo never sends**: the dispatcher isn't registered and the test buttons are hidden.
- **Shortcuts can't attach links** when creating a reminder, so a token can't plant a link that opens somewhere else.

## 027 · Insight cards are rules over your own data, worked out on every load

- **Rules, not a model.** Each card is a plain rule in `InsightRules` with a minimum amount of data before it speaks: sleep against tasks done (14+ check-ins in 60 days, 5+ on each side), planning past capacity (3 of the last 7 days), tasks lingering over a week (Someday and Waiting don't count), habit trends (habits 4+ weeks old), spending pace by category (day 5 onward, 125%+ of the usual pace and $50+ over), net worth trend (4+ snapshots), goal pace, records owned 180+ days with no play in a year, and this month's listening.
- **Every card shows its basis**: the numbers it came from, in words, plus a link to the rows behind it. Its tone is written out ("Worth a look", "Going well", "Good to know"); color is only a second cue.
- **Nothing derived is stored.** Cards are worked out on every visit. The one thing stored is a dismissal (`in_dismissed`): a key that includes the period ("finance.pace.dining out.2026-12"), so a card you put away comes back when the pattern shows up in a new month. "Show them again" clears them.
- **No finance cards from sample figures.** With no budget sheet connected (outside the demo), the Finance rules are skipped rather than describing made-up money.
- **Demo history:** the demo seeds 40 days of check-ins and done tasks, and older habits, so the cards have something to say there.

## 028 · Ask: a model may read the question, only LifeHub states the answer

- **Two readers, one set of answers.** A question goes either to the built-in rules (`AskRules`: keywords, dates like "tomorrow at 5" or "last month", and the owner's own category and artist names) or, if set up, to a local Ollama model. Both produce the same thing: one of a fixed set of read-only queries (spending, net worth, bills, tasks due, sleep, reminders, plays) or a draft. `AskAnswers` runs the query on the owner's rows and writes the sentence. A model never writes a number, so it can't make one up.
- **The model is local and optional.** Ollama runs as a compose service under the `ask` profile, with no published port. It is told the question, today's date and the names a question might mention (budget categories, habits and goals, since decision 033), and nothing else (no transactions, tasks, amounts or titles). Its reply has to fit a JSON schema; anything else, a timeout (30 s), or a shrug that the rules can answer, falls back to the rules. The question is never logged. The public demo never calls a model.
- **Llama 3.2 3B by default**: free, runs on a CPU in about 3 GB of memory, and is good at picking one option from a list. It can be swapped with `Ask:Model`.
- **Draft, you confirm** (the owner's choice). "Remind me to…" and "Add a task to…" come back as a draft with every field editable. Only Save writes, through the same services the rest of LifeHub uses. Discard leaves nothing behind.
- **Every answer says how it was read** ("Looked up: Spending on Dining out, this month · read by built-in rules") and links to the rows behind it, so a misread question is easy to spot.
- **No chat history is stored.** Answers live on the page until it is closed (the last 20). They are derived values, so there is no reason to keep them.

## 029 · Home page and Insights follow the frontend-design guidance

- **Plan:** the subject is one person's day. The one bold element is the date, set large as the page headline, with the day summed up in one plain sentence under it ("6 tasks left today and 2 reminders due. Now: Case study writing, until 7:30 PM."). Today's list is the single main panel; reminders, money, tonight's pick and one insight sit in a quiet column beside it, separated by space and headings rather than five identical cards. It stacks into one column below 1100px.
- **Removed from the new pages:** all-caps tracked labels (insight tone now reads "Going well in LifeOS"), meta joined with middle dots ("Looked up spending on Dining out, this month, read by the built-in rules."), arrows after link text (links name the action: "Open Finance", "Log a play"), and the big-number-with-small-label figure (money is a sentence: "You've spent $1,164.04 so far in December.").
- **Kept:** Inter and the existing color tokens. They are the app's identity from Phase 0, and changing them is a whole-app decision for the owner.

## 030 · Calendar feed: a secret link, read-only, without amounts

- **The token sits in the address.** Calendar apps subscribe to a plain URL and can't sign in or send a header, so the feed link is `/feeds/calendar/<token>.ics`. Tokens use the same hashed store as Shortcuts tokens, with their own scope and prefix (`lhcal_`): a feed link can't call the API and a Shortcuts token can't open the feed. Turning a link off in Settings stops it at once.
- **It reads, never writes.** The feed is rebuilt on each fetch from the same entries the Calendar page shows (30 days back, 180 ahead), so nothing derived is stored. Done items are left out.
- **Less in it than the app shows.** Titles name what each item is ("Bill: Rent", "Due: Taxes") so the kind isn't carried by another app's color. Bill amounts, notes and details are left out, because Google Calendar and iCloud fetch subscriptions through their own servers.
- **Any wrong address is a plain 404**, the same answer as a revoked link, the wrong scope or the demo, so the endpoint doesn't confirm which links exist. Fetches are rate-limited (30 a minute), marked `private` for caches and `noindex` for search engines.

## 031 · Installable app without a service worker

- **Install, don't cache.** LifeHub ships a web app manifest and icons, so it can be added to a phone's home screen or installed from Chrome and Edge as its own window, with shortcuts to Ask, Reminders, Calendar and Log a play. It has no service worker, so nothing personal is ever cached on the device for offline use. It is a live Blazor Server app, so offline pages would only be stale copies of private data.
- **What that costs:** no offline screen beyond the browser's own, and no web push. Push already goes through ntfy (decision 026), which works with the app closed.
- **Icons** are the favicon's "LH" tile, rendered to PNG at 192 and 512 with a full-bleed maskable version and a 180px Apple touch icon. They are public static files, like the stylesheet; they hold nothing personal.

## 032 · Weekly digest: off by default, sent through the reminder channels

- **Off until the owner turns it on** in Settings › Weekly digest, which sets a day and an hour (Sunday at 6:00 PM by default). It goes out through ntfy and email, the same channels as reminders (decision 026), so there is nothing new to set up and no new secret.
- **Written fresh, never stored.** The digest is built when it is sent, from the same answers Ask gives (tasks due and planned in the next 7 days, tasks finished in the last 7, reminders, sleep with 3+ nights logged, plays), plus bills by name and day and one "Worth a look" insight. Only the last slot sent is stored, so each week goes out once.
- **No amounts.** Bills are listed by name and day only, and there is no spending figure, because a digest may pass through the public ntfy.sh server or a mail provider. The app has the numbers.
- **No backlog.** Turning it on, or changing the time, marks the most recent slot as sent, and a slot more than 12 hours old is skipped, so a server that was down over the weekend doesn't send a stale digest on Monday afternoon. If every channel fails, that week is skipped rather than retried every minute.
- **Settings shows a preview** of exactly what would be sent, and "Send it now" sends one immediately. The demo shows the preview and never sends.

## 033 · Ask: habits, goals, the wishlist and comparisons

- **Three more read-only queries.** Habits counts the days each habit was done against its weekly target (the last 7 days unless a span is named). Goals reports each goal the way the Goals page does, with Finance figures for goals linked to the sheet and a weekly pace for dated goals. Wishlist lists open wishlist records by priority with the latest Discogs low price, and can filter by price ("under $30").
- **Names are matched to the owner's own.** A habit or goal is found by its whole name or one of its distinctive words with a rough stem ("meditate" finds "Meditation"). A name the model returns that isn't one of the owner's is dropped. "How did I sleep" stays a sleep question unless a habit is named in full, so a habit called "Sleep by 11" doesn't take it over.
- **Comparisons are always against the span just before** (this month against last month, this week against last week, the last 7 days against the 7 before). "More than", "vs", "compared to" and similar turn them on for spending, sleep and plays. In a comparison the span asked about is read from the words before "than" or "vs". Comparing two arbitrary spans or two categories is left out to keep answers predictable.

## 034 · Year in review is counted, not summarised

- **A page at /insights/year**, a fourth Insights tab, for the current year so far or any earlier year (`?year=`). It is built on every visit from stored rows (tasks finished, habit logs, goals, check-ins, plays, copies added, and the budget sheet when connected), so nothing about it is stored.
- **Plain sentences, not stat tiles.** Each module gets a few sentences ("You finished 54 tasks, the most in November (48).") and a link to the page with the rows, followed by one month-by-month table. Months with no spending on the sheet say "none logged" rather than $0.
- **Thresholds keep it honest.** Sleep needs 7 nights logged in the year; finance highs and lows need 3 months; net worth needs two snapshots in the year. A module with nothing to say is left out.

## 035 · The design pass reaches every tab

- **Extends decision 029 to the whole app.** All-caps tracked labels are gone everywhere: sidebar group, palette groups, MediaVault facts, kickers, list and grading-table headers. They are now sentence case, set slightly larger to keep their weight.
- **No middle-dot meta strings.** Details are joined the way a sentence would join them ("Top 3, Money, 5 min"; "VG+ (Very Good Plus)"; "Wednesday, December 9 (today)"). Browser-tab titles keep their separator.
- **Finance opens with two sentences, not four number tiles**: the net worth line is the headline, and cash, this month's spending and upcoming bills follow in one muted paragraph. The weekly review states what got done as a sentence too.
- **Still kept: Inter and the colour tokens.** Changing the typeface is a change to the app's identity, so it stays the owner's call.

## 036 · Atkinson Hyperlegible Next for text, Fraunces for headlines

- **The owner's pick** from a side-by-side of five options (Inter, Atkinson Hyperlegible Next, IBM Plex Sans, Fraunces with Atkinson, Bricolage Grotesque with Inter). Replaces Inter, which decisions 029 and 035 had left to the owner.
- **Atkinson Hyperlegible Next is the body face** (`--font-family-sans`). It was designed for low-vision readers, so 1, l and I and 0 and O are clearly different. It has fixed-width digits, so `.num` still lines amounts up. Its zero is slashed everywhere, which is part of the design and not a setting.
- **Fraunces is the display face** (`--font-family-display`), only for page titles (h1) and the headline sentences: the home date, the Finance net-worth line, the year-in-review title and the weekly review lead. It is set at weight 600 with a soft, slightly irregular style. Fraunces has no fixed-width digits, so it is never used for tables or amount columns.
- **Self-hosted under the SIL Open Font License**, with each licence beside the files in `wwwroot/fonts`. Latin and Latin Extended are split by `unicode-range`, as before, and only the body face is preloaded.
- **One knock-on fix:** Atkinson is narrower than Inter, so the "LifeOS" breadcrumb fell to 41px wide. Breadcrumb links now have a 44px minimum width.

## 037 · MediaVault Stats and Discover

- **Both were out of scope for v1** (decision 006); the owner asked for them after v1 shipped. They are two more MediaVault pages, in the sidebar and as buttons on the Library page so they can be reached on a phone.
- **Stats is counted, never stored**, from the library and play log on every visit. It opens with one sentence ("8 titles on 10 copies…"), then short sections in prose: formats and decades, the most-played titles and artists, genres and labels, and what was paid. Plays by month for the last twelve months is a plain table. There are no stat tiles or charts, in line with decision 029. Counts are per title (one library tile), so two pressings of an album count once and its copies twice.
- **Discover is "Rediscover your shelf" first**, the owner's pick of the options. It uses only your own data and makes no outside call. Up to five sections, each album in at most one, music only:
  - other albums by artists you've played this month;
  - favourites (4 or 5 stars) silent for six months;
  - records never played (ignoring the last two weeks' purchases);
  - records not played in over a year;
  - the decade, among those with at least two albums, that has gone longest without a play.
- **"More from your artists" asks MusicBrainz, and only when you press the button.** It looks up the six artists with the most plays in the last six months, then the most albums owned. It lists their studio albums (type Album, no Live or Compilation) that are neither owned nor wishlisted.
  - **Requests:** only artist names (or stored MusicBrainz ids) are sent, one a second, and answers are cached for a day.
  - **Name matching:** an artist without a stored id must match exactly, ignoring case, with a MusicBrainz score of 95 or more. A near miss shows "no exact match" rather than someone else's albums.
  - **Albums you already have:** albums are matched by group id, then by a loose title, because records imported from Discogs carry Discogs master ids.
- **Propose, don't execute:** each suggestion is a "Find a pressing" link into the Add page's search. You choose the pressing there and can add it to the wishlist. Nothing is added from Discover itself.
- **The offline fake** adds a few fictional albums per demo artist, so the demo has something to show here.

## 038 · Finance finds patterns in your own transactions

- **The owner asked for "what the personal finance connector does".** They picked four: repeating charges, unusual charges, a cash-flow forecast, and spending against their usual with a savings rate. Everything is worked out in Core (`MoneyPatterns`) from the sheet snapshot when a page is shown. Nothing is stored, nothing new is read, and nothing leaves the server.
- **Two new Finance tabs, Spending and Cash flow, plus a card on Recurring.** The dashboard gets up to four one-line notes ("2 charges stand out…") with links, shown only when there's something to look at.
- **Repeating charges:** at least three evenly spaced payments to one merchant from one account. The gaps must all be weekly (6–8 days), every two weeks (13–15) or monthly (27–33). Every payment but the latest must be within 15% of the usual amount. The latest may differ, which is reported as a price change. A charge stops counting after one and a half periods without a payment. Merchants are matched with store numbers and punctuation dropped. A charge counts as tracked when it shares a word with a row of the recurring table or the bill calendar.
- **Unusual charges** (last 45 days), each with the reason in words. Checked in this order:
  - twice the usual and $20 over, at a merchant paid three or more times;
  - three times the usual and $30 over, in a category with five or more earlier charges;
  - a first charge of $50 or more, once the sheet has 60 days of history before it.
  The wording says these are worth a second look, not that anything is wrong.
- **Cash flow** covers checking only (Account type "Checking"), over 30 days. What it counts:
  - Pay is projected only after arriving on a steady schedule three times.
  - Unpaid bills come from the bill calendar; late ones count today.
  - The recurring table covers what the calendar doesn't. Charges seen being paid by card are left out.
  - Payments out of checking that repeat in the transactions are counted when neither table has them.
  Card purchases can't be dated to a card payment, so the card balance is stated beside the forecast instead of guessed into it. Under $500 is called thin, and below zero gets a warning in words and an icon, not colour alone.
- **Spending against usual** compares this month so far with the average of up to three earlier months at the same day. Only months the sheet covers from their first week count, so a half-recorded month doesn't lower the usual. The savings rate is (money in − spending) / money in for each of the last three full months with money in. Savings transfers aren't spending, so they count as kept.
- **Sample data** gains a storage plan that went up a dollar and isn't on the recurring table, a record-shop splurge and a first visit to a garage, so the demo shows each pattern.

## 039 · Light theme

- **A token swap, as planned in tokens.css.** A `[data-theme="light"]` block re-points the semantic tier and the few shell tokens that used primitives directly (the avatar, the tab bar's add button, the amber banner). Components don't know which theme is on. Light-only primitives are darker hues, so that text stays at 4.5:1 or better on pale surfaces. TokenContrastTests checks both sets.
- **Accent fills keep dark text** in both themes. The fills stay mid-tone (blue-500, teal, purple), while text in an accent colour uses the darker -700 hue.
- **Who decides:** Settings → Appearance offers *Match this device* (the default), *Light* or *Dark*. The choice is saved per browser in localStorage, so a phone and a laptop can differ. *Match this device* follows `prefers-color-scheme` and keeps following it when the device switches at sunset.
- **No flash:** `js/theme.js` loads in `<head>` as a plain script (the CSP allows only same-origin scripts, not inline ones) and sets `data-theme` before the body paints. It also updates `<meta name="theme-color">` from `--shell-theme-color`.
- **MudBlazor** still runs with `IsDarkMode="true"`. mud-overrides.css points every palette variable LifeHub uses at the tokens, so MudBlazor follows the theme the same way module accents do.
- **The accessibility audit** runs every screen in both themes (`THEMES=dark` or `THEMES=light` runs one), using the browser's colour scheme. This also checks that *Match this device* follows it.
- **Not changed:** the iOS home-screen status bar stays `black`. iOS reads that setting only when the app launches, so it can't follow the theme.

## 040 · NFC stickers

- **Two kinds of sticker, no extra app.** A sticker by the turntable opens `/media/played?via=nfc`: one list for every record, then one more tap. A sticker in a sleeve opens `/media/tap/{releaseId}`, which shows that record and a **Log a play** button. Both are plain URL stickers, so they need no Shortcut, and they work on Android too.
- **A link never logs a play on its own.** Opening `/media/tap/…` only asks. A GET that changed data could be triggered by any link, prefetcher or preview, so it's one tap to confirm, as elsewhere in LifeHub (propose, don't execute). The tap target is 64px tall and the button has focus when the page opens.
- **One tap, no confirm, needs a token.** An iPhone automation calls `POST /api/v1/plays` with `source: nfcTag`, using a Shortcuts token (decision 017). iOS identifies each sticker by its own id, so this means one automation per record. The NFC tags page fills in the release id.
- **Double reads count once.** A tag play of the same release within 5 minutes of its last play (from any source) returns that play, marked already logged, rather than adding another (`LibraryEditor.LogPlayOnceAsync`). Five minutes is shorter than any side of a record. Manual, list and Shortcut plays are unaffected, because those are deliberate.
- **Writing stickers:** Chrome on Android writes them straight from the page with Web NFC. On iPhone, Safari can't write NFC, so the page gives steps for a free tag app.
- The links use the address LifeHub is reached at (`NavigationManager.BaseUri`). Behind a proxy, write stickers from the public address.

## 041 · Spotify and Steam sync

- **Your own developer app, server-side.** Spotify uses the authorization-code flow with the app's client secret kept on the server. The refresh token is stored encrypted with ASP.NET Data Protection; the OAuth `state` is a time-limited protected value (10 minutes). If Spotify refuses the token, or the key ring is lost, LifeHub disconnects and says so in Settings rather than retrying forever. Steam needs only a Web API key and a SteamID64; it never leaves the server.
- **Stats, not just plays.** Each Spotify sync stores recently played tracks, top artists and tracks for all three spans (4 weeks, 6 months, all time) and saved albums. Each part is fetched and reported on its own, so one refused endpoint (Spotify's February 2026 development-mode limits: Premium owner, five users) doesn't stop the rest.
- **When streaming counts as a play.** Spotify only lists the last 50 tracks, so syncing runs every 30 minutes. Tracks of one album with gaps under 30 minutes are one sitting. A sitting counts as a listen of the album when it has half its tracks, at least 2 and at most 5 (5 when the track count is unknown; singles never count). A listen of an album on the shelf logs a play with source Spotify, dated when the sitting started, with no copy: the vinyl wasn't on the turntable.
- **Matching** is by artist and cleaned title: edition notes in brackets or after a dash (Deluxe, Remaster, 2024 …) are dropped. Steam games match only PC copies (no platform, PC, Steam, Windows, Mac, Linux), so a console copy of the same game isn't credited.
- **Steam days.** Steam reports lifetime minutes only, so LifeHub keeps one row per game per day and takes differences; the first sync is a baseline. A day of 15 minutes or more on an owned game logs one Steam play for that day.
- **What to buy next** scores albums not on the shelf or wishlist: 3 per listen in the last 30 days, 2 if saved, 1 per top track. A score of 3 is needed. It's a suggestion with its reasons and a link to Add; nothing is added on its own.
- **PS5 and Switch** aren't synced: neither has a public API. The unofficial routes use account tokens equal to a password (PSN's NPSSO) and break without notice.
- **Demo** uses fake clients with fictional albums and games, and connects the fake Spotify account itself.

## 042 · Game sessions logged by hand

- **Why:** Switch, PlayStation and Epic have no supported way to read playtime (decision 041). Logging time by hand is the reliable option.
- **A play can have a length.** `Play.Minutes` is optional, 1 to 1440 (one day). On a game's page, **Log a session** offers 30 min, 1 h, 2 h and 3 h, any number of minutes, or a play with no time. Records keep **Played this**.
- **Steam plays carry that day's time,** and later syncs on the same day update it. So a game's **Time played** adds up Steam days and hand-logged sessions without counting anything twice.
- **Shortcuts:** `POST /api/v1/plays` takes `minutes`, and `mediaType: "game"` makes a title search look through games. A timer Shortcut on the phone can log a session when it stops. Tag plays with minutes aren't merged as repeats: a session with a length is deliberate.
- **Spotify & Steam page:** under Games, **Logged by hand** lists the last 30 days of sessions that didn't come from Steam, with the platform, so a Switch copy and a Steam copy of the same game stay apart.

## 043 · Spotify beyond its own page

- **Wishlist.** An album on the wishlist shows any Spotify sign from the last 90 days (played through, saved, top tracks) with the reasons. A single sign is enough here, since the album is already wanted. Within each priority, albums with more signs come first. The priority you set still comes first.
- **Year in review** gains a **Spotify & games** part:
  - Hours streamed, with "since {month}" when syncing began during the year, and the artist streamed most.
  - The albums played through most.
  - How many album listens were of records you own. This counts the listens that logged a play (their tracks point at it), not every play marked Spotify, so sample or imported plays don't count.
  - Hours of games: Steam days plus sessions logged by hand. A Steam play isn't counted again, since its time is the Steam day's.
- **Plays of records** in the review now count music only, so Steam days and game sessions don't show up as "records played".

## 044 · Prices for what to buy

- **What to buy next → Check prices** looks each album up on Discogs only when you press it. It searches for the album and artist, keeps results whose cleaned title matches, prefers a vinyl release, and reads that release's lowest listing and how many are for sale. Results are kept for a day (in memory), so pressing again costs no Discogs calls. A failed lookup isn't kept, so the next press tries again. It needs the Discogs token, like every Discogs price. Without one, the page says so.
- **These are pointers, not pressings.** The pick is the first matching vinyl release Discogs returns, not necessarily the pressing you'd want. So the line names the format, and **Find it** still opens Add to choose.
- **Wishlist → Plan a shop.** Given a budget, it picks the order to buy in: priority, then Spotify signs (decision 043), then the cheaper record. It skips anything that doesn't fit what's left, so a cheaper record further down can still fit. It uses each record's latest lowest-listing snapshot from the price check. Records without one are listed separately, never guessed. Nothing is bought or changed.

## 045 · Shelf map, dividers and labels

- **Shelves come from each copy's Shelf field.** No new data is stored. Shelves sort naturally (Shelf 2 before Shelf 10). Copies with no shelf come last under "Not on a shelf", with a pointer to Edit copy.
- **Filing order:** within a shelf, by the primary artist's sort name (Discogs and MusicBrainz give "Okafor, Mira"), then year, then title. A divider's range is the first and last letter in that order. Accents are ignored, and anything not A–Z files under #.
- **Three printable views** at `/media/shelves`: **Map** (two columns on paper), **Dividers** (two to a page, big letters), and **Labels** (three across, one inch tall, close to Avery 5160 / L7160). Any view can be narrowed to one shelf. The **Print** button opens the browser's print dialog. A small module does this, since the CSP allows no inline handlers.
- **Print styles** hide the app around the page (demo banner, navigation, tab bar, controls) and print black on white whatever the theme.

## 046 · People, Journal and Study in LifeOS

- **People** (`/lifeos/people`) puts two lists side by side. **Waiting on** is a view, not a table: open tasks in the Waiting state or with a Waiting On name, grouped by that name. **Follow up today** adds a 5-minute task for today. **Keep in touch** is a small table of people, each with an optional cadence (every 2 weeks to every year) and the day you last talked. People who are due come first. A Waiting On note matches a person by full or first name, so "Dana" counts toward Dana Lee.
- **Journal** (`/lifeos/journal`) has two tabs. **Decisions:** what, why, what you expect, and a day to look back (90 days by default). When that day comes, the decision asks for what happened and a verdict (good call, mixed, not a good call), or asks again in a month. **Work wins:** what, why it mattered, a tag and a date, grouped by month. A plain-text summary for the last 3, 6 or 12 months is ready to copy into a review.
- **Study** (`/lifeos/study`) has flash cards in decks, spaced Leitner-style. A right answer moves a card up one of 5 boxes (back in 1, 3, 7, 14, then 30 days). A miss sends it to box 1, due tomorrow. New cards are due the day they're added. No streaks, so nothing resets.
- **All four tables** (`lo_connections`, `lo_decisions`, `lo_work_wins`, `lo_study_cards`) are in the LifeOS JSON export.
- **Import from the Command Center.** The Decision Log comes across as decisions: Decision becomes the title, Decision Date the date (or the day the row was made), Review Date the look-back day. The rule, notes, what it applies to, a status other than Active and the link go into "why", one paragraph each, so nothing is lost. Waiting On rows become tasks in the Waiting state, with Counterparty as who, Expected By as the due date and Follow-Up Date as the day it's planned. Resolved or cancelled rows come in as done or dropped. Both tabs use "Record ID" rather than "_Record ID", and re-imports skip rows by it, as with the other tabs. They are read in a second request that may fail, so a backup without them still imports the rest.
- **The Connections tab is not imported.** In the backup it lists services and integrations (GitHub, Gmail, Airtable…), not people, so it doesn't belong in Keep in touch.

## 047 · Writing to Google Calendar

- **One way, LifeHub to Google.** The same entries as the Calendar page and the feed (schedule blocks, planned and due tasks, goal deadlines, bills, reminders), from 14 days back to 120 ahead, are written as events in one Google calendar. Nothing is read back: LifeHub stays the place to edit, and changes made in Google are written over.
- **The service account, not OAuth.** The owner shares a calendar with the Finance service account ("Make changes to events") and sets `GoogleCalendar:CalendarId`. No sign-in flow, no refresh tokens, and the account can reach only calendars shared with it. Its token asks only for event writes and read-only calendar access.
- **Writing without a confirmation each time.** Decision 024 held back because every write would need confirming. Here the owner opts in once by sharing a calendar and setting the id. LifeHub then touches only events it created: each carries a private `lifehub=1` property, and listing, updating and deleting go only through those. A calendar of its own is recommended, but other events in a shared calendar are safe.
- **Ids from the item.** Each event's id is "lh" plus the same hash the feed's UID uses (kind, day, start time, title), so a re-run updates instead of duplicating. Each event also stores a hash of what was written, and an unchanged event isn't written again. Google keeps deleted ids, so an item that comes back gets a 409 on insert and is restored with an update.
- **When.** A minute after start, then every 15 minutes. Adding a block on the Calendar page or the Timeline asks for a sync about 20 seconds later. Settings has **Sync now**. At most 300 writes per run, so a first sync can't flood Google; the rest follow about 20 seconds later.
- **Less in it than the app shows**, like the feed: titles name the kind ("Due: Taxes"), and bill amounts and notes are left out. All-day items are marked free, so they don't block time. Logs carry counts and status codes, never titles. Off in the demo.

## 048 · People, Journal and Study beyond their pages

- **Today** has an **Also today** card. It shows only when something is due: study cards due (by deck), people due a catch-up, decisions ready to look back on, and who you're waiting on. Each line opens its page. Nothing new is stored. Everything is worked out from the four tables and open tasks (`LifeOsLogs.Nudges`).
- **The bell** lists people due a catch-up, decisions ready to look back on, and study cards due. What you're waiting on stays off the bell: it has no due moment, and the bell is for things that are.
- **The digest** adds counts: cards due, people to reach out to, decisions ready, and who you're waiting on. Decision titles and work wins are left out, with wins given only as a count for the week. The digest leaves LifeHub by email, and decisions and wins are often work matters the owner may not be free to share. Names of people due a catch-up stay in.
- **Ask** gains five tools: *waiting* ("What am I waiting on?"), *people* ("Who should I reach out to?"), *wins* ("What were my wins this quarter?", 3 months by default), *decisions*, and *study*. The rules run after habits and before money, and the words are narrow, so "dining out with friends" is still spending. "This/last/next quarter" is a calendar quarter for every tool. The local model can pick the same tools. As always, it reads only the question, and the numbers are counted from rows.

## 049 · Lending records

- **A loan is a row, kept after it ends.** `mv_copy_loans` holds who has the copy (as written), the day it was lent, an optional back-by day, an optional note, and the day it came back. A copy is out while its loan has no return day. A copy can be out on only one loan at a time. Returned loans stay as history ("Lent before: Dana, Oct 3 to Oct 20"). **Lent by mistake…** deletes a loan outright. Removing a copy removes its loans. Loans are in the JSON export under each copy.
- **Who is free text, matched to People.** The name box suggests People first, then anyone lent to before. A loan counts toward a person by full or first name, the same rule as Waiting On (decision 046), so "Priya" shows as "Has 1 of your records" on Priya Nair. No link is stored, so loans don't depend on the People list.
- **Where it shows.** A line under the record's title and in its Copies tab, with **Got it back**, **Another month** (pushes back-by 30 days from today or from the back-by day, whichever is later) and **Lent by mistake…**. Also: a **Lent out** page under MediaVault (out now, then the last 20 back), "lent to …" on the shelf map, and a count on People.
- **Reminders only past the back-by day.** Once that day passes, the loan rings the bell, shows on Today's Also today, and gets a line in the digest ("Ask Sam for Harbour Lights back."). A loan with no back-by day never nags; it is just listed. Ask answers "Who has my records?". Its words skip money ("borrowed money", "student loan"), so finance questions stay with finance.

## 050 · Snap to add: the barcode on the phone, a local model for the rest

- **Goal:** one or two photos of a record (back sleeve, label) bring up the likely Discogs pressings, best match first. The owner still picks the pressing, as with every other way of adding.
- **Barcode first, on the device.** The zxing library already shipped for the live scanner also reads a still photo, at a few sizes and turned sideways. That's exact, free and needs no model, and when it pins a pressing the model isn't asked at all.
- **A local vision model reads the rest** (`IRecordPhotoReader`; `OllamaPhotoReader`). Like Ask (decision 028), the model only reads: artist, title, label, catalog number, barcode digits, format words and runout text per side, each with a confidence. It answers as JSON that has to fit a schema. LifeHub drops anything off-shape, placeholder words ("unknown") and barcodes that fail their check digit. A timeout (120 s), an error or no reader set up falls back to the barcode or to Match later. Photos and readings are never logged.
- **Qwen3-VL 2B (instruct) by default**: about 2 GB, so it fits on the free Oracle VM beside Postgres once the VM is resized to the free 2 OCPUs and 12 GB. Qwen models read printed text best among the small local models compared. `Photos:Model` swaps it (4B reads small print better; a PC at home over a private link is the fallback if the VM is too slow). The model is optional: without it, photos still work for any record with a barcode.
- **Searches in order of precision**: barcode, then catalog number, then artist and title, through the same `LookupCoordinator` as typed searches. It stops once a barcode or catalog number agrees. Candidates are ranked by how many printed details they agree with (barcode 4, catalog number 3, label, artist and title 1 each, times the reader's confidence), and each says what it matched.
- **"What was read" is editable** above the candidates. A misread is one fix and **Search with these** away; anything typed counts as sure.
- **The runout check gets "Read it from a photo".** It fills the side boxes, never over typed text, and runs the existing `RunoutMatcher`. The photos become the copy's sleeve, label and runout photos, filed by what the reader says each shows.
- **Match later reads photo entries in the background** (when saved, then every 30 minutes, three tries at most). It keeps up to five suggestions with each entry, so the queue reads "Is it one of these?". One tap opens Add with that search, the suggestion marked and first.
- **The phone sends photos through the installed web app** (Add › From a photo), as the plan suggested. A Shortcuts upload endpoint (`POST /api/v1/photos`, with its own token scope) waits until matching has proved reliable on the real shelf.
- **Discogs attribution.** The API terms ask for "Data provided by Discogs" next to Discogs data, and a not-affiliated and trademark notice. The first is beside add results, the record page, collection value and the wishlist; the notice is on Settings › Discogs and in the README.
- **Discogs data age.** The terms ask apps not to show Discogs content more than 6 hours older than the site, and not to keep it longer than needed. Prices and marketplace data are restricted data; release details (titles, tracks, labels, catalog numbers, barcodes) are CC0. The owner chose (Dec 16): prices are checked every 6 hours and only the newest check is kept. A check that finds nothing clears the old price, a failed one keeps the last, and prices for records no longer owned or wanted are dropped. Release details stay as stored. The record page's "Data provided by Discogs" links to that pressing's Discogs page; lists of many records link to Discogs itself.
- **The demo never calls a model.** A sample reader stands in. It reads every photo as one of the fictional sample pressings, chosen from the photo's bytes, and says so on the Add page and in Settings.

## 051 · Shortcuts for People, Journal and Today

- **Four calls on the existing token API** (decision 017), so a Shortcut or Siri can log the moment it happens: `POST /wins`, `POST /decisions`, `POST /people/talked` and `GET /today`. They use the same Shortcuts token and scope as plays and reminders, and are off in the demo like the rest of `/api/v1`.
- **Wins** take a title, and optionally why it mattered, a tag and a day. The day defaults to today and can't be in the future. **Decisions** take a title, why, what you expect, and `reviewInDays` (90 when left out, the Journal page's default; 1 to 730). Verdicts are given on the Journal page, where the decision is in front of you.
- **"Talked to someone" never guesses.** A name matches People the same way Waiting On does (decision 046): a full name, or a first name for "Dana Lee". An exact full name wins. If more than one person still matches, the call returns 409 with the matches and changes nothing, like an ambiguous title in `POST /plays`. An unknown name returns 404 rather than adding someone, so People isn't filled with typos said to Siri.
- **Today reads out the Also today card.** It uses the bell's wording for people, decisions and study cards, then adds who you're waiting on and records past their back-by day, as the card does. `summary` joins the lines' titles into one sentence for Siri; `lines` keeps each title and detail. Nothing new is stored.
- **What a Shortcut can't do here:** add a person, review a decision, answer study cards or delete anything. Those stay on their pages.
- **A missing or wrong token gets a plain 401 on every call.** The not-found page no longer re-runs for `/api` paths: re-running it for a POST failed its antiforgery check and turned the 401 into a 400, which would tell a Shortcut its request was wrong rather than its token.
- **The photo upload call** (`POST /photos`, decision 050) still waits on the shelf test.

## 052 · The server runs images CI publishes, and pulls its own updates

- **Built once, by CI.** After every push to `main` that passes all four checks, CI publishes the app and backup images to GitHub's container registry (`ghcr.io/<owner>/lifehub`, `lifehub-backup`) for amd64 and arm64, tagged `main` and `sha-<commit>`. Pull requests never publish. Building .NET on the free VM's two Arm cores was slow and took most of its memory. Building on the server still works when `LIFEHUB_IMAGE` is empty.
- **The server pulls; nothing pushes to it.** `deploy/update.sh` pulls, and does nothing more if no image changed. Otherwise it backs up, restarts, waits for `/healthz`, and on failure re-tags the previous images and prints the restore command for the backup it just took. A nightly systemd timer (opt-in, `server-setup.sh --auto-update`) runs it. GitHub holds no SSH key to the server, and the server needs no open port beyond 80/443.
- **Rolling back is the image, not the data.** Migrations only go forward, so a failed update that already migrated needs `restore.sh` with the pre-update backup. The script says so rather than restoring on its own.
- **One model at a time.** Ollama keeps one model loaded and serves one request at a time, capped at `OLLAMA_MEMORY_LIMIT` (6 GB), so Ask and the photo reader share the 12 GB server with Postgres and the app. `COMPOSE_PROFILES=ask` in `.env` keeps it in every `up`, including updates.
- **`server-setup.sh` for a fresh Ubuntu 24.04 server:** security updates on, Docker from Docker's repository with rotating logs, 80/443 open in the host firewall, swap, and `.env` plus `secrets/` created with a new Postgres password. It never overwrites a secret and never starts LifeHub.

## 053 · Finance: what "to review" means, cards at full amount, pace net of reimbursements

- **Blank on purpose isn't waiting.** Income and Transfer rows (paychecks, card payments, Venmo cashouts) leave Category blank because they aren't spending, and a $0.00 placeholder has nothing to categorize. None of them count as "to review" any more, on the dashboard, the bell or the weekly review. The badge shows the real count, not the 25 rows listed.
- **Confirm sets a typed Budget section too.** In the owner's sheet Budget section is a typed value, not a formula, so a row stayed "Uncategorized" after its category was written. When that cell is blank or "Uncategorized", Confirm writes the section the same category already uses elsewhere in the sheet. A formula is still never overwritten.
- **Cards are paid in full.** A card's "Minimum payment" row in Recurring Bills shows the statement balance: the "<card> statement" line of the Next 30 days table, or else the card's balance on Accounts & Goals. The Paid tick still writes to the same row.
- **Category pace is what went out.** Net spending is used, so a housemate's reimbursement (a Refund row) comes off the category, and a row counts in its Spending Month, as the sheet's totals do.

## 054 · Ask is one chat, a tap away everywhere

- **One thread, always there.** A chat button in the top bar (phones included), Quick add and Alt+A open Ask as a panel over any page: a tall bottom sheet on phones, a panel down the right edge on desktop. The Ask page, the Home ask box and the command palette add to the same thread. Oldest at the top, the box at the bottom.
- **Kept in server memory, per signed-in user.** The thread survives moving between pages, reloads and other devices. It is never written to the database or the browser (decision 031: nothing personal cached on the device), so a server restart clears it, a thread left alone for a day is dropped, and it keeps the last 50 questions. Clear chat empties it. In the demo each visit has its own thread, so visitors never see each other's questions.
- **Follow-ups.** A short question, or one starting "and", "what about", "compared to", is read against the last one when the rules can't place it alone: "and last month?" keeps the question and changes the period, "what about groceries?" changes the category, "compared to last month?" turns on the comparison. It's done by the rules, so it is instant and works with the model off. The answer says it was read as a follow-up.
- **Drafts remember.** A drafted task or reminder that was saved or discarded stays that way when the panel is reopened, so it can't be saved twice.
- **The model is unchanged** (Llama 3.2 3B). A larger local model such as `qwen2.5:7b` (about 4.7 GB) fits under the 6 GB Ollama cap and picks tools more reliably, but is slower on the VM's two cores and pushes the photo reader's model out of memory. Try it with `ASK_MODEL` and Settings' "Try a question" before switching.

## 055 · Scanning, games, how a copy came to you, and a calmer Finance on phones

- **The scanner opens the camera itself.** It starts only once its video element is on the page (starting straight away handed the camera to the element from the last scan: the black preview), stops every track when done, and stops any earlier scan before a new one. It reads the middle band of each frame, with the browser's own barcode reader where there is one and ZXing elsewhere (Safari), and a code counts only when it's read twice in a row with a valid check digit. A sweeping line shows it's looking; the frame turns green when a code is in view; on a read the picture freezes with a spinner, then the results page shows "Looking up…".
- **Games by barcode or title** come from UPCitemdb's free lookup (no key, about 100 lookups a day from the server's address). Only items that read as a game for a known platform are kept (consoles, controllers and gift cards are dropped); the platform ("PS5", "Switch") is stored and Switch games are cartridges. Text goes there only when it names a platform ("zelda switch"), and an ISBN never does, so the daily allowance isn't spent on records and books. Box art comes from the big retailers' image servers, which are added to the cover allowlist. Books were already found by ISBN through Open Library.
- **Grades fit the format.** A CD asks for a disc grade and a case & insert grade, a cassette for tape and case & J-card; the Goldmine scale is the same. Books, films and games aren't graded.
- **How you got it**: Bought (the default), Gift, Inherited or Don't know. Gifts and inherited copies have no price; "Bought at" becomes "From" and the date "Date you got it". Don't know asks for nothing more. Stored as `Acquired` on the copy (null = not said) and included in the export.
- **Notifications clear with a swipe** (or the × on each, or Clear all). A cleared one is stored by what it says, in the same list as put-away insight cards, so it comes back when its text changes (a new count, a new due date).
- **Finance on phones**: accounts are grouped (Cash, Investing, Other, Credit cards, Loans) with each group's total, debts shown as amounts owed and $0 accounts counted but not listed. To review shows five rows at a time, its chips on one sideways-scrolling line, and "Auto-sort" confirms every suggested row at once. When no sheet rule matches, a description seen before suggests its usual category (two or more past rows, three quarters agreeing). Transactions group under day headings, fold their filters behind one button and collapse long notes to a line. Review Inbox notes longer than a couple of lines fold behind More.

## 056 · Settings is a list, with one page per section

- **Why:** Settings had grown to 17 cards on one page, with everyday choices between server notes, and on a phone it could only be reached through search.
- **A short list in four groups** (Everyday, Connections, Your data, On your server), each row opening its own page. Rows for things that connect say whether they do ("Spotify connected", "Last backup failed"), so checking doesn't take opening them. Signing out is at the bottom of the list.
- **A gear in the phone's top bar, on every screen.** On a computer the sidebar lists the sections under Settings. Search finds each one by name.
- **Old links still work.** `/settings#tokens` and the other anchors open the matching page (`SettingsSections`).
- **Server steps fold away.** On Reminders, environment variable names sit behind "Turn a channel on or change it".
- **On phones** every control is at least 44 px tall and text boxes are 16 px, because iPhones zoom the page in on anything smaller. The accessibility audit checks every section.

## 057 · Ask knows stores, accounts, the collection and the calendar

- **Why:** of 32 everyday questions, the rules understood about 9, confidently misread 9 ("How many records do I own?" answered with this month's plays, "How much did I spend at Costco?" with all spending) and missed 14.
- **New lookups:** the collection (how many by format, genre or artist; whether a title is owned; what it's worth; what's newest, unplayed or ungraded), spending at one store, account balances, income, recurring charges, and the calendar ("am I free Friday?", "when is my dentist appointment?").
- **Never pass off a total as the answer.** "How much on parking?" with no such category or store says so before giving the total. Stores match the way banks write them ("Trader Joe's" is "TRADER JOE S #552").
- **The model can correct a loose reading.** Rules still go first. When they placed a question on a vague word alone ("records", "money", "worth"), the model may move it to another lookup, but not turn it into a draft. Store names, accounts, titles and artists are never in its prompt, and an artist it names must be in the library.
- **One named day is that day.** "What's due Friday?" used to answer for today.
- **The calendar answer is LifeHub's own calendar.** LifeHub writes to Google Calendar but doesn't read events from it, so answers say "your LifeHub calendar".

## 058 · A shelf session is one tap per record

- **Picking the edition adds it** with the session's shelf and grades, and the camera opens again when it was used for the last one. It used to take four taps: pick, add, add another, start camera. The barcode just added is passed over until it has left the picture for two seconds, or another one is read.
- **Undo stays on screen** for the last record, with a link to change its grades.
- **An edition already owned still stops at "Your copy"**, because it is most likely the same record scanned twice. With "Check the runout" on, choosing the pressing is the tap that adds it.
- Adding outside a session is unchanged: nothing is added until "Your copy" is confirmed.

## 059 · Fixes from the December audit

- **An emoji in a title is just another character.** Folding text for search and matching kept the two halves of an emoji apart and threw on them, so one emoji broke search, paste import and Spotify and Steam syncing. They are now kept as they are.
- **A stuck Google holds a page for seconds, not a minute and a half.** A sheet read gives up after `Finance:ReadTimeout` (10 seconds), and a timeout or an open circuit is shown as a problem instead of an error page. Pages waiting on the same read share its answer.
- **A bad Google key never stops LifeHub from starting.** A missing key file, broken JSON or an unreadable private key turns Finance off with the reason on the Finance pages; everything else works.
- **A failed read shows no figures.** The Finance pages show the problem only, never $0 totals or "Inbox zero" that could be taken as real.
- **The sign-in limit covers every way of writing its path,** "/account/login/" and other casings included.
- **Two reads of one sticker at once log one play.**

## 060 · Every section is one tap from the phone's tab bar

- **Why:** the tab bar was written out by hand, so Calendar and Insights, and most MediaVault pages, could only be reached on a phone through search, and search stopped at 30 rows. That went against decision 005.
- **A sixth slot, More.** The tab bar is Home, LifeOS, Quick add, Media, Finance and More, in that order, so nothing that was already there moved. At 320 px wide each slot is still over 44 px. More opens a sheet: Calendar, Insights and Settings as big buttons, then every page of Insights, Finance, LifeOS and MediaVault in two columns, with the current page marked. More shows as the current tab on any page without a tab of its own.
- **Built from NavRegistry.** The tabs are `NavRegistry.PhoneTabs`, and the sheet lists every section that isn't a tab and every sub-page, so a page added to the sidebar is on the phone at once. Tests check that every page LifeHub routes to is in NavRegistry (sign-in, setup and error pages aside), that each one can be reached from the tab bar or More, and that one tab is current on every page.
- **Pages that were missing:** Played this (`/media/played`) and NFC tags (`/media/tags`) are in the sidebar and More, and Bulk add's three pages are below it, so their breadcrumbs end at the page.
- **Pages under another one.** A record (`/media/item/…`) belongs to Library and a sticker tap (`/media/tap/…`) to Played this (`NavItem.AlsoUnder`). The sidebar marks that page, and the breadcrumb ends with a link back to it. The sidebar used to look for `/media/release`, an address that no longer exists.
- **Search keeps every section.** The palette still lists at most 30 search results, but commands, "Go to" rows and Ask are never cut.
- **Focus goes back where it was** when a sheet closes, to the button that opened it, unless a link in the sheet already moved it to the new page's heading. The sheet used to lose track of it because its element was gone by then.
- **Desktop is unchanged** apart from the two new MediaVault rows and the record page fix.

## 061 · Tasks can be edited and repeat, and the week has its own page

- **Why:** a task could be added and ticked, but not renamed, moved to another day, given a due date or deleted, and nothing came back on its own (rent, a filter, a yearly renewal). Quick add gave no sign the task landed, and Home and Today didn't update after it.
- **One editor for every task.** An Edit button beside each task on Today, the Board and the new Week page opens a sheet with name, planned day, due date, estimate, priority, repeat, project, goal, area and notes. "New task" opens the same sheet. Delete asks once in the same sheet. Quick add stays one line, shows "Added to Today" and stays open for another; "More options" carries the text into the full editor.
- **Repeats are one row per occurrence.** A repeating task is an ordinary task with a rule (every N days, weeks, months or years). Finishing it, skipping it ("Skip this time") or dropping it in the weekly review makes the next copy, linked by `RepeatedFromId`; reopening it removes the copy if that copy is still open, so nothing doubles. History, the Board and the review keep working on plain rows.
- **Counted from the calendar or from when it's done.** "The calendar" keeps a fixed rhythm from an anchor day: rent on the 1st stays on the 1st if paid on the 28th, the 31st becomes the last day of short months (as reminders do, decision 025), and missed months are skipped rather than piled up, so a late task is one overdue task, not three. "When it's done" counts from the day it's finished, for things like a furnace filter.
- **The weekly routine is its own table** (`lo_routine_blocks`): a name, days of the week and wall-clock start and end times, the same every week. It is shown on the Week page, the Timeline and Home's "next", and never written out day by day, so changing the gym from 4 to 5 PM changes every week at once, and 4 PM stays 4 PM across a daylight-saving change. A block that ends before it starts runs past midnight. Skipping one week's gym isn't possible yet; a one-off block on the Timeline still is.
- **The Week page** shows Monday to Sunday: each day's routine and blocks, its tasks (planned for it, or due that day when not planned), the copies repeating tasks will make (shown after today only), and the minutes planned against the day's capacity. In the current week anything carried over or overdue sits on today, as on Today. Tasks with no day and no due date sit in a "No day yet" tray with a day picker. It's added to the LifeOS sections after Today.
- **A Timeline block at a time that doesn't exist** (2:30 AM on the day clocks go forward) is saved an hour later instead of failing.
- **The export** includes each task's repeat rule, goal and the copy it came from, a Repeats column in the tasks CSV, and the weekly routine.
- **The demo** has a sample routine (gym, an evening walk, reading before bed) and three repeating tasks. Nothing is added to a real database.

## 062 · Learning: a skill a day, quizzes and a log

- **Study now has three tabs.** Learn is today's skill and the cards; Cards is adding, drafting and editing cards; Progress is what you've learned.
- **One skill a day.** Your own "things you want to learn" come first, oldest first, then a built-in embedded engineering track of 47 short lessons (C and memory, interrupts and timers, peripherals, buses and radios, RTOS, debugging, power, testing and tools, boot and updates, design). Each has a summary, something to try on a board and two cards. The day's pick stays put. "Not today" moves on and the skipped skill comes back after everything new; an open pick carries over to the next day. "Learn another" offers the next one once the day's is answered.
- **Learning it logs the minutes and adds its cards** to the Embedded deck, due tomorrow, skipping any already there. "I know this already" counts it as covered with no cards or time.
- **Quiz me** asks 10 cards from any deck, the shakiest first, due or not. A right answer leaves the card's schedule alone (a quiz is extra practice); a miss sends it back to box 1, due tomorrow. Study and quiz rounds log their minutes and score.
- **No streaks** (decision 046 still holds). Progress shows days with some learning in the last 30, minutes this week and month, skills learned, cards you know well (box 4 and up) and how far through each area of the track you are. Any other learning (a chapter, a course, a lab) can be logged by hand.
- **The local model drafts cards, it doesn't save them.** On the Cards tab, with Ask's Ollama model set up, notes or today's lesson can be turned into up to 5 draft cards. The prompt says to use only facts in the text. Nothing is saved until you tick the ones to keep. Without a model the section isn't shown.
- **Today** lists today's skill under "Also today" until it's answered. The Week page will show learning minutes once it is in.
- **Export** carries learning topics, daily skills and the learning log.

## 063 · One local model for Ask and photos, kept loaded

- **Why:** Ask (Llama 3.2 3B) and the photo reader (Qwen3-VL 2B) shared an Ollama container that holds one model, so each use of one pushed the other out, and Ask kept its model for only 10 to 15 minutes. Most questions likely met a cold model, and a cold load on two cores can pass Ask's 30 seconds, when the rules quietly answer instead.
- **One model, Qwen3.5 4B, for both** (`OLLAMA_MODEL`, default `qwen3.5:4b`, about 3.4 GB under the 6 GB cap). It reads images, follows a JSON schema and picked tools far more reliably than other small models in a published test. `ASK_MODEL` or `PHOTOS_MODEL` still gives one feature its own model; they then take turns as before.
- **Kept loaded.** Requests send `keep_alive` from `OLLAMA_KEEP_ALIVE`, now `-1` (until stopped); study card drafts (decision 062) send the same. Ollama still unloads an idle model when a different one has to load, so the two-model setup keeps working.
- **No thinking.** Qwen3.5 thinks before answering unless asked not to, which would cost hundreds of tokens and use up the photo reader's token cap. Both send `"think": false`; models that can't think accept it.
- **Ask asks for less.** Only `tool` is required in the schema and the prompt says to leave out fields that don't apply, so a reply is the query and its two or three fields instead of ten mostly empty ones. A cap of 128 tokens stops a looping model. `ASK_TIMEOUT_SECONDS` now reaches the app.
- **A test set for the model.** `AskModelEval` holds 44 everyday and loosely worded questions with the lookup each should map to. It asks a real model only when `LIFEHUB_ASK_EVAL_URL` is set and prints accuracy and seconds per question. Settings › Ask › Try a question still times the model on the server itself.

## 064 · Collection stickers: one tap opens a part of the library

- **Why:** a sticker on the shelf should open that shelf's list (the vinyl, the CDs, the movies, games or books) with one tap, and a sticker on a shelf that gets rearranged shouldn't have to be written again.
- **The sticker holds only a short link, `/t/{code}`.** The code is six characters from lowercase letters and digits, leaving out ones that are easy to misread (0/o, 1/l/i), so it fits the smallest NTAG213 sticker with room to spare. What the code opens is a row in `collection_tags`, so a sticker can be pointed at another collection, or renamed, on the NFC tags page without touching the sticker. Codes are matched in any case, because some tag apps change it.
- **What a sticker can open:** vinyl, CDs, cassettes, all music, movies & TV, games, books, the wishlist or the whole library. Each is a library tab (`/media?tab=music`) and, for a format, a new `format=` link that picks that format's chip (`/media?tab=music&format=vinyl`). The page offers the five that were asked for (vinyl, CDs, movies, games, books) in one button, and any of the others one at a time.
- **Opening it.** `/t/{code}` is behind sign-in like everything else (decision 004). Signed out, the sign-in page brings you back to the same sticker afterwards. On an iPhone the sticker's banner opens Safari, which keeps its own sign-in apart from the Home Screen app; "Keep me signed in" lasts 30 days and renews with use. The response is never cached, so a change on the page takes effect on the next tap.
- **A sticker that isn't set up** (written from another LifeHub, or removed here) opens the NFC tags page with "This sticker isn't set up yet" and a picker, and saving keeps the sticker's own code. An empty collection says "No vinyl yet" with Add by barcode, not "No matches".
- **No `mv_` prefix on the table.** Each tap stamps "last tapped", and a write to an `mv_` table drops the shared library snapshot (`LibraryCacheInterceptor`), which would make every tap reload the library. Stickers aren't part of that snapshot.
- **Not done:** a sticker for one shelf, genre or game platform. The `format=` link and the collection list are where those would go.

## 065 · Tonight's pick changes every day

- **Why it got stuck.** The daily shuffle added the same amount to every record's hash each day, so records whose keys differ only in the last digits (most albums are `discogs-master:` followed by a number) stayed in the same order and the same one won nearly every day. The pool was also at most three records within 60 points, which a single five-star record you hadn't played filled on its own.
- **Now the best seven take turns.** Records rated 3 stars or more (or not rated) that haven't been played in the last 14 days are scored as before (rating first, then how long since a play), and the top seven share the pick. Each gets one day per round, and every round is shuffled with a well-mixed hash of the album and the round. A new round never opens with the record that closed the last one, so the pick is never the same two days running when there's more than one record to suggest. With only recently played or low-rated music left, the pick falls back to all music.
- **It still holds for the whole day** on Home, the Library, the "What's on the turntable?" list and the Shortcuts `GET /pick`, which all call the same code. "Another pick" on the Library still steps past the ones you've skipped.
- **The day turns over at midnight in the server's time zone** (the `TZ` setting in `deploy/.env`). With `TZ=UTC` that's 7 PM in New York in winter.

## 066 · The Week page suggests exercise, winding down, hobbies and days for tasks

- **Why:** the Week page showed the plan but didn't help make one. Griffin asked for a recommended schedule and hobby ideas.
- **Fixed rules, not a model.** Suggestions come from `WeekSuggestions`, which reads the routine, the week's blocks and the open tasks. The same week always gives the same suggestions, and each says why in one line. A small local model isn't reliable at fitting times around a week, so Ask isn't used here; it could be asked later to word the reasons.
- **Four kinds:**
  - **Exercise.** With no exercise in the routine, one weekly block is offered (Monday, Thursday and Saturday for three days, spread the same way for other counts, 5:30 to 6:30 PM, skipping days the routine already fills). With some, but fewer exercise days this week than the target, one-off sessions are offered at the usual time, on days not next to another session where possible. Exercise is recognised by the block's name (gym, run, yoga and the like).
  - **Winding down.** With nothing like reading or winding down in the routine, "Read to wind down" is offered every free night, 45 to 15 minutes before bedtime.
  - **Hobbies.** Up to two evenings a week, the quietest ones with a free hour between the evening start and an hour before bedtime, each with a different hobby from a list that changes week to week.
  - **Tasks with no day.** Up to three, by priority, each offered the lightest day after today, never past the day's capacity.
- **Nothing changes until it's added.** Add puts a weekly suggestion in the routine, a one-off on that day's timeline, or plans the task for the day. Dismiss hides it. Both are remembered by key (`lifeos.suggestions.handled`), and each rule counts what was added or dismissed this week against its limit, so a dismissed hobby evening isn't replaced by another one. Keys older than eight weeks are dropped. "Bring back dismissed" clears the list.
- **Settings on the Week page:** on or off, bedtime (8 to 11:30 PM, default 11 PM), when evenings start (default 6:30 PM), exercise days a week (default 3, 0 for none) and the hobby list (one per line, up to 30). They're one setting (`lifeos.suggestions`), so no table or migration was needed. The defaults are generic; nothing personal is filled in.
- **Only this week and later.** A past week shows no suggestions, and today only gets slots that haven't started.

## 067 · Nobody else can lock you out, and you can sign out everywhere

- **Why:** the December audit found that five wrong passwords locked the one account for 15 minutes, so anyone who reached the sign-in page could keep the owner out. There was also no way to change the password or end sessions on a lost phone, and revoking a token happened on one tap.
- **No account lockout.** Five wrong passwords in 15 minutes pause sign-in from that address (an IPv6 address counts as its /64) until the oldest of them is 15 minutes old. Fifty wrong passwords from all addresses together pause sign-in for new devices the same way. The 10-a-minute limit per address stays (decision 020). The account itself is never locked.
- **Devices you've signed in on are never paused.** A successful sign-in leaves a `lifehub.device` cookie (180 days, `/account` only, encrypted with the app's key ring) holding the account's security stamp. A browser with a valid one skips both pauses, so a guesser sharing your phone carrier's address can't keep you out.
- **Forwarded headers only from Caddy.** X-Forwarded-For, -Proto and -Host are believed only from this machine and private networks (`SecurityExtensions.TrustedProxyNetworks`), where Caddy reaches the app on the compose network. From anywhere else they are ignored, so a visitor can't make up a new address for every guess.
- **Settings › Account** changes the password (current password, then the new one twice, at least 12 characters) and signs out everywhere (after asking once). Both are plain form posts to `/account/password` and `/account/sign-out-everywhere`, because both write the sign-in cookie. The password form shares the sign-in rate limit.
- **Within a minute everywhere.** Both change the account's security stamp. Sign-in cookies are checked against it every minute (it was every 30), and so are open pages, which close and go to sign-in. A password change keeps the browser it was made on signed in and remembered; signing out everywhere includes this browser and forgets every device. iPhone Shortcuts tokens and calendar links are separate and keep working.
- **Revoking a Shortcuts token or turning off a calendar link asks once**, because whatever uses it stops at once.
- **The demo** can't change its shared password or sign out everywhere; the Account page says so.
- **Not covered here:** backups hold the key ring and the password hash, so the offsite copy should be encrypted (an rclone crypt remote, deploy/README.md).

## 068 · Every page shares one frame

- **One frame on every page.** `PageFrame` gives each page its heading, one lead line, at most one primary button, the section's tab row and its browser-tab title. Finance, LifeOS, Insights, MediaVault, Calendar and Settings all use it, so they look and behave the same. Home and a record's page keep their own big headline inside the frame.
- **Tabs come from the menu.** The tab row is read from `NavRegistry`, the same list as the sidebar, phone tabs and breadcrumbs, so it can't drift. MediaVault's tabs are its 7 browsing pages: Library, Discover, Stats, Spotify & Steam, Shelf map, Lent out and Wishlist. Add a record, Bulk add, Log a play, NFC tags and Match later stay as buttons and sidebar rows. Settings has no tab row (decision 056 still holds).
- **One title format.** The browser tab reads page, then section, then LifeHub ("Spending · Finance · LifeHub"), leaving out a part that repeats the one before ("Calendar · LifeHub", "Home · LifeHub").
- **One loading look, one empty card and one problem banner.** `PageLoading`, `EmptyState` and `PageProblem` replace the per-module versions (`fin-problem`, `lo-tabs`, `fin-tabs` and the MediaVault empty card).
- **A page that breaks doesn't take the app with it.** An error boundary around each page shows "This page couldn't be shown" with Try again and a link Home, in place of the app-wide error bar. Moving to another page clears it.
- **12-hour times everywhere** a person reads a time (Calendar, reminders, Finance's read time, copy history), from one helper, `Clocks`.
- **Names.** Overview is now Home everywhere, "Played this" is now Log a play, and the add page's first step is Add a record.

## 069 · Learning: questions first, explain it back, skip what you know

- **Why:** the daily skill was read and then ticked, which works about as well as rereading notes, one of the weakest ways to learn. Practice testing and spaced practice are the strongest (Dunlosky and others, 2013), and answering questions before a lesson improves memory of what it covers (pretesting research, 2023). The track also started every area at the basics, though Griffin already works as an embedded engineer.
- **Questions first.** A built-in lesson now opens with its first three cards as questions. You type an answer or a guess, then check them, then read the lesson. "I knew all of these" marks it known from there. Opening the lesson is saved (`ReadAt`), so a reload doesn't ask again.
- **Explain it back.** After reading, the lesson is hidden and you write it in your own words. "Learned it" needs a sentence or two (20 characters). With the local model set up, "Check it" lists what you covered, what you left out and anything the lesson says otherwise, using only the lesson and its cards. A small model can misjudge, so it only points things out and you still decide. Without the model the lesson comes back to compare. The explanation is kept with the day's skill and in the learning log.
- **Skip what you know.** On the Learn tab, pick an area for a quick check: one question per lesson you haven't covered, shown, then "Knew it" or "Didn't know it". Nothing changes until you choose to skip the lessons you knew. They're marked known (`FromCheck`), are never the day's skill and don't show as picks; if today's skill is one of them, today moves on.
- **Better cards.** Each lesson has five cards instead of two: the original two plus three that ask why, when to use it, what goes wrong, or how two things differ. Lessons already learned offer their new cards on the Cards tab, added only when you ask, so a card you deleted doesn't come back by itself. The model's card drafts ask for the same mix, up to 6, with at most one card on what a term means.
- **Unchanged:** Leitner boxes, quizzes and no streaks (decisions 046 and 062).

## 070 · Apple Health fills the check-in's sleep and movement

- **Why:** you wanted the check-in to use your Apple Health data. A web app can't read HealthKit, so an iPhone Shortcut reads Health and sends it to `POST /api/v1/health` with an iPhone Shortcuts token (decision 051). Steps are in [`apple-health.md`](apple-health.md).
- **Only what the check-in asks for.** Health fills sleep hours and movement minutes (exercise minutes). Steps, heart rate and workouts aren't sent or kept, because nothing in LifeHub uses them yet. The 1 to 5 ratings stay yours.
- **Sleep is worked out in LifeHub, not on the phone.** The Shortcut sends the night's samples (start, end, stage), one a line. LifeHub counts asleep stages between noon the day before and noon that day, in LifeHub's time zone (so a nap after noon counts toward the next night), and merges overlaps so a watch and a phone recording the same night count once. "In Bed" time is used only when there's no asleep time. Times must carry their offset. Only the total is stored; the samples are never kept or logged.
- **Your own numbers win.** Each check-in remembers whether its sleep and movement came from Health (`SleepFromHealth`, `MovementFromHealth`, `HealthUpdatedAt`). Health fills a number only when it's empty or Health filled it before; changing one yourself makes it yours. The card says "from Health" next to Health's numbers.
- **A send that finds nothing changes nothing.** An empty night (a locked phone can't read Health) and no exercise minutes is a 400, never a blank. A date can be today or up to 7 days back.
- **You can take it all back.** Settings › Daily plan › Apple Health counts the check-ins with Health numbers and removes them after asking once, keeping your ratings and typed numbers. A check-in left empty is deleted.

## 071 · Quick add sits in the middle of the phone's tab bar

- **Why:** with More as a sixth slot (decision 060), the + sat third of six, off center.
- **The tab bar is Home, LifeOS, Quick add, Media, Finance**, five equal columns, so + is in the middle. A test checks there are as many tabs on each side of it.
- **More moved to the top bar** on phones, in the gear's place, as a grid button. It opens the same sheet, and it's highlighted on any page without a tab of its own. Settings is the sheet's third big button, so it's still two taps away; nothing else moved.
- **Desktop is unchanged.**

## 072 · Home fills an empty day and leads with color

- **Why:** on a day with nothing planned, Home was mostly blank (a "0 min planned" card and a long empty column) and every section was plain text.
- **At a glance.** Three tiles under the Ask box, one per module in its color: today's tasks done (LifeOS), spent this month and bills this week (Finance), plays this month (MediaVault). Each opens its module. On a phone they scroll sideways.
- **An empty day suggests something.** With nothing on today's list, Home shows up to three open tasks worth pulling in (soonest due first, then priority, then what's under way; Someday and Waiting are left out), each with **Do today**. With no such tasks, it says it's a free day.
- **Habits on Home.** Today's habits sit under the list as chips you tap to tick.
- **Coming up.** The next 7 days in one list grouped by day, with a colored dot per module: unpaid bills (past due ones under Today), reminders on a later day and tasks due or planned after today. It replaces the bills list in the old Money section. Today's reminders show above it only when there are some.
- **Tonight's pick leads with the cover**, large, on a purple-tinted card, with Log a play beside it.
- `HomeViews.PullInIdeas` and `HomeViews.ComingUp` are in Core with tests.

## 073 · Learning: one focused FreeRTOS path first

- **Why:** the daily skill walked through 47 short lessons in 10 areas, so it jumped from volatile to bootloaders to power in a couple of weeks. You wanted fewer, deeper lessons, starting with RTOS.
- **FreeRTOS in depth.** Eight longer lessons, in order: tasks and the scheduler; ticks, delays and timers; queues; from an interrupt to a task; sharing resources; event groups; memory and stacks; seeing what the system is doing. Each has headed sections with code, the usual bug, five cards and about 30 minutes logged.
- **One project runs through it.** Each lesson's "Build it" is the next step of a sensor logger on your ESP32 (an STM32 works too), from two tasks to a stats task with the watchdog, so every day adds to the same thing.
- **The path comes first.** The daily skill picks from it until it's done, then carries on with the broad survey, minus its six short RTOS lessons, which the path replaces. Your own topics still come first, as before. History and cards from survey lessons you've already learned are kept.
- **Explain it back** checks against the whole lesson, sections included. The lesson shows "lesson 3 of 8" instead of how many are left in the track.

## 074 · Dependencies and CI, Dec 21

- **MudBlazor 9.14.0 → 9.16.0** and **Playwright 1.63.0 → 1.66.1** for the accessibility audit. Nothing has a known vulnerability. The 11.0 packages need .NET 11, so they wait for a move off .NET 10 of their own.
- **GitHub Actions on Node 24.** checkout, setup-dotnet and setup-node move to v5 and upload-artifact to v6, so CI stops warning that Node 20 is deprecated before GitHub turns it off.
- **Workstation GC.** LifeHub serves one person on a small server beside a model that now stays loaded (`OLLAMA_KEEP_ALIVE=-1`). Server GC keeps a heap per core and held 7 GB after the Dec 16 stress test; workstation GC keeps the app near what it uses.

## 075 · Shortcuts can add a task and mark a habit done

- **Why:** you asked for more Shortcuts beyond Apple Health. Adding a task and ticking a habit were the two things you do every day in LifeHub that had no Shortcut.
- **Add a task.** `POST /api/v1/tasks` puts a task in the Inbox, or on Today's list with `today`. It takes a due date, minutes, notes and a link, so a Share Sheet Shortcut can save the page you're reading as a task. Only `http` and `https` links are kept, since the task page shows them as links.
- **Mark a habit done.** `POST /api/v1/habits/done` takes a habit's name or the start of it. Unlike the chip on Home, it only ever marks done, so an automation that runs twice (arriving at the gym, a workout ending) can't untick it. A name that fits two habits changes nothing, as with People.
- **Running by themselves.** docs/shortcuts.md now lists automations that suit LifeHub: arriving at the gym, a workout ending, the morning and evening Health sends, and hearing the day in the morning.
- **Not added yet:** more Apple Health numbers (steps, resting heart rate, weight). Each is more health data kept, so it waits for your say.

## 076 · A Cavs hub for season-ticket games

- **Why:** Griffin has a Cavs season plan with a ticket exchange, and wanted one page that shows his home games and member events and nudges him to swap the games he can't make, as automatically as possible.
- **The schedule reads itself.** Home games come from the NBA's public season schedule (`Cavs:ScheduleUrl`, no key), read a minute after start-up when due and then every 12 hours. Only games at Rocket Arena count; a "home" game played abroad isn't covered by the plan. A game the league hasn't timed yet sits at 7 PM on its date and says "time to be set". Development, the tests and the demo use an offline season around today.
- **Which games are his is one pass of ticks.** The plan's games are only listed in his SeatGeek account, and the team's game-day mails arrive a day or two before each game, too late to swap. So each home game has **In my plan**, ticked once. After that the sync moves dates and times and never touches his ticks, choices or notes. A future game that drops out of the schedule is marked gone, not deleted, so a choice on it comes back with it.
- **Each plan game has a plan:** Going, Can't make it, Swapped or Passed on, starting at Not sure.
- **The exchange window.** The exchange stops taking a game 48 business hours before tip-off. LifeHub counts that as weekday hours only, so a Monday 7 PM game closes the Thursday before at 7 PM; holidays aren't known, so the page says "about". Plan games still Not sure or Can't make it are listed first, soonest closing first; in the last 7 days they ring the bell; **Remind me** makes an ordinary reminder for 9 AM the day before (so ntfy, email or Shortcuts send it if they're set up). After the window closes the game says transfer or resale still works.
- **Member events are added by hand** (title, date, times, place, notes, going). LifeHub has no mail reader, and the invites come by mail. Events that are on a calendar LifeHub reads can be brought in later.
- **Kept out:** the hub doesn't sign in to SeatGeek or touch tickets; the button only opens the site. It isn't on the shared Calendar yet, so changes to calendar code stay in their own work.
- Tables `cv_games` and `cv_events`, with migrations for SQLite and Postgres. Cavs is a tool beside Calendar and Insights, so the phone's More sheet has four big buttons.

## 077 · Learning: videos for lessons, study sessions on the calendar

- **Why:** you asked for videos on lesson topics and for study time to go on your calendar by itself.
- **Videos.** Each lesson has a Watch list under the reading. Twelve lessons have hand-picked videos from DigiKey's Introduction to RTOS series (an ESP32 with FreeRTOS, like the path's project): tasks, timing, queues, interrupts, sharing, memory, and the matching survey lessons. Every lesson and your own topics also get a YouTube search for the title, with "embedded" or "FreeRTOS" added for built-in lessons. Videos open on YouTube in a new tab, never embedded, so the page loads nothing from Google. Picked links live in `LessonVideos`, with a test that each belongs to a real lesson.
- **Study sessions.** Off until you turn it on in the Study sessions card on the Learn tab. Pick days, a start time and a length (15 to 90 minutes, 30 by default). LifeHub then keeps a week ahead filled: one schedule block a day on the days you picked, called "Study: <today's lesson>" for today and "Study session" for later days. If something is already there (a block, or the routine), the session moves to just after it, up to three hours later and never past 11:30 PM; otherwise that day gets none.
- **They're ordinary blocks.** They show on the Timeline and the Calendar, in the calendar feed, and in Google Calendar when that's set up (decision 047), so no second calendar link was built. A sync is asked for after each change.
- **Yours to change.** Each session carries a `study:<date>` key and LifeHub only changes or removes those. A day gets one session: move or delete it and it isn't put back. A session you renamed keeps its name. Changing the days or time moves sessions that haven't started; turning it off removes them. The days already given a session are kept for two weeks (`lifeos.study.placed`), the choices in one setting (`lifeos.study.sessions`), so there's no migration.
- **When.** A minute after start, then hourly, and each time the Learn tab opens.

## 078 · Sleep and movement fill themselves, and a short night lightens the day

- **Why:** you wanted the check-in as automated as possible. Apple Health already sends sleep and movement (decision 070), but the check-in still asked you to type both.
- **Health's numbers, not boxes.** Once Health has sent in the last two weeks, the check-in shows "From Apple Health: 7.2h of sleep and 35 min of movement" in place of the two number boxes. **Correct sleep or movement** brings the boxes back for a wrong number. A number you type stays for that day only; Health fills the next day as usual. Saving a rating keeps Health's numbers as Health's.
- **Without a Shortcut, nothing changes:** the boxes stay, as before.
- **A short night lightens the day.** With no energy rating, under 6 hours of sleep plans today at about two thirds of your usual hours, the same as a low-energy check-in, so the day adjusts even when you skip the check-in. A rating always wins. `LifeOsViews.ShortNightHours` holds the 6, with tests.
- **Still yours to rate:** energy, mood and sleep quality. Health has no honest stand-in for how you feel, and its sleep stages vary too much by device to score sleep quality.

## 079 · LifeHub looks like Apple Health

- **Why:** you like the new Apple Health app's look and wanted LifeHub to match it. The change is in the shared tokens, the page frame and the shell, so every page picks it up without page-by-page edits.
- **True black, floating cards.** The dark theme's page is black (`#000000`), cards are `#1C1C1E` and sheets, dialogs and popovers `#2C2C2E`, Apple's own grays. Cards have 22px corners, a faint hairline instead of a border, and a soft shadow. Text is white, with `#AEAEB2` and `#98989F` grays; every pair still clears 4.5:1 (the contrast test lists them). MediaVault keeps its slightly purple black.
- **Bold headlines.** Page titles and the headline sentences use Atkinson Hyperlegible Next at weight 800 with tight spacing, in place of Fraunces (decision 036), because Health's titles are a heavy sans. The lead line under a title is larger and gray, like Health's subhead. Fraunces stays in `wwwroot/fonts` so this is a one-line change back (`--font-family-display`).
- **Colours kept.** The blue accent and each module's colour (Finance blue, LifeOS teal, MediaVault purple) are unchanged. A faint glow in the module's colour sits behind the top of each page, like Health's tinted backdrop.
- **Pills.** Buttons, the search button and a section's tab row are pill shaped. The selected tab is a filled white pill with heavier text, not colour alone.
- **The phone's tab bar floats.** It's a frosted capsule 12px in from the screen's edges, with the selected tab in a darker capsule, its icon in LifeHub's blue and its label heavier. Quick add is a round button in the middle (decision 071 unchanged). Pages, snackbars and MediaVault's sticky buttons leave room above it.
- **Alerts like Health's.** `PageProblem` is a card with a filled red strip holding the icon and heading, and the details on the card below.
- **Rings and summary chips.** `Ring` draws a progress ring like Health's activity rings; it's a picture only, so the figure is always written beside it. Home's three "at a glance" tiles are summary chips: today's tasks show a ring, Finance and MediaVault an icon in their colour. `.stat`, `.stat-row`, `.chip-row` and `.summary-chip` are ready for pages that want Health's big-number layout.
- **Light theme** follows the same shapes on Apple's light gray (`#F2F2F7`) with white cards.

## 080 · Finance fills itself in from your mail, through one mail link

- **Asked Dec 21, 2026:** "Finances that update themselves": read pay, bills and charges from mail so the dashboard stays current, automatically.
- **The sheet stays the master** (decision 022). Its formulas, budget sections and plan are the point of it, and LifeHub doesn't re-implement them. LifeHub adds rows to it rather than keeping a second set of finance rows.
- **One mail link for all of LifeHub.** `IMailbox` in Core, `ImapMailbox` in Infrastructure, registered by `AddMail`. Any feature that reads mail (Finance here, follow-up suggestions next) uses it, so there is one setup step. Gmail over IMAP with an app password (`Mail:Imap:User`, `Mail:Imap:AppPassword`): the service account can't read a personal Gmail, and an OAuth app in testing mode loses its sign-in every 7 days. All Mail is opened read-only (EXAMINE), so nothing is marked read, moved or deleted, and Gmail's own search runs on the server (X-GM-RAW). MailKit does the IMAP and MIME work; parsing mail by hand isn't worth the bugs.
- **Rules, not a model.** A mail counts only with an amount beside a word like Total, Payment amount, Amount due, or Venmo's "You paid … $11.00". Promotions, social, sent mail, shipping and delivery notices, declines and sales are left out. Receipts and orders become Expense rows, refunds and "paid you" become Refund rows, card payment confirmations become Transfer rows on the matching card.
- **Added under the last transaction, never over anything.** The rows below must be empty, the last row's formulas (Net spending, Cash Month) are carried down, Cleared? is unticked, Source reads "Email • LifeHub • date", and the notes carry a short tag of the mail. Category and Need / Want come from the sheet's Categorization Rules or the row's history; without one, Need / Want is "Review", which the sheet already counts as to review.
- **Never twice.** A mail is skipped when its tag is in a row's notes, when a row has the same amount within three days before to a week after (a statement row that got there first), or when LifeHub handled it before, so a row the owner deletes isn't added back. The handled tags (hashes, no amounts) and the last check's counts are the only things stored, in app settings.
- **Bills and pay statements are shown, not written.** A bill with an amount and due date that isn't on the sheet's bills shows under Coming up and Needs you. A pay statement with no deposit near it says so; pay statement mails carry no amount, so nothing is guessed.
- **Every 2 hours** (`Finance:Mail:Every`), 10 days back (`Finance:Mail:LookbackDays`), and "Check now" on the Finance page. `Finance:Mail:AddToSheet=false` shows what was found without writing. Off in a copy with no sheet; the demo uses sample mail against sample figures.
- **What's read stays on the server.** Mail is held in memory while it's read. No card or account numbers, addresses or order numbers are taken: only the merchant (with long digit runs removed), amount, date, due date and the name of a sheet account the mail names.

## 081 · Finance leads with what's left this month

- **Asked Dec 21, 2026:** clean up how Finance presents money, after reading up on it, and make anything big easier to take in.
- **What the reading pointed to:** lead with one spendable figure and a plain status rather than raw totals (Financial Health Network's review of spending tools); give each number context against a target, flag only what needs attention with one accent, and cut decoration (Stephen Few); show summaries first with details folded, say how fresh the data is, and never use colour alone (dashboard UX guidance).
- **The first thing on the page is "$358 left to spend"**, taken from the sheet's own Dashboard tiles so LifeHub and the sheet agree, with a per-day figure, the plan, and one bar with a mark where an even pace would be today. The status is a word with an icon: On track, Running ahead of plan, Over plan. Without a Dashboard tab it falls back to what's been spent.
- **Needs you** comes next: transactions to sort, bills past due, bills found in mail, a pay statement without a deposit, balances more than a week old and Review Inbox items, each one line with one button, or "Nothing needs you right now". Unusual charges and price changes fold under "more worth a look".
- **Folded by default:** bills after this week, each account group (its total shows), and each Review Inbox item. "Spending by section" became "Where it went": the top five categories and the rest as one line.

## 087 · Liquid Glass on the bars, menus and sheets

- **Why:** you wanted LifeHub to feel more like Apple's own apps, with Liquid Glass. This follows Apple's guidance in the Human Interface Guidelines (Materials): glass is for the layer of navigation and controls that floats above the content, it's used sparingly, and content itself stays solid.
- **What's glass.** The phone's tab bar, the top bar, the desktop sidebar (now a panel floating in from the window's edges), a section's tab row, sheets, menus, the command palette, dialogs, tooltips and snackbars. Cards, chips and lists are content and stay solid, as decision 079 drew them.
- **How it's drawn.** A translucent fill over a blur of what's behind it, a bright rim along the top edge (Apple's specular highlight), a soft sheen and a soft shadow. Text-heavy glass (sheets, menus, the sidebar, the top bar) uses a thicker, more opaque fill, as Apple's "regular" variant does, so text stays readable over anything. The selected tab sits on a brighter lens, and Quick add is the one tinted (blue) glass button, Apple's way of marking the main action.
- **Scroll edges.** Content fades out under the top bar and above the floating tab bar, in place of a hard line.
- **Floating sheets on phones:** inset from the screen's edges with every corner rounded.
- **Press feedback:** tabs and big buttons give a little when pressed.
- **Your device's settings win.** Reduce transparency turns glass into solid fills with no blur; Increase contrast makes it solid black or white with a visible border; Reduce motion drops the press animation. All of it is in `tokens.css`, so these swaps are one place.
- **Blur only where it's cheap:** the fixed bars, the sidebar and open sheets. The section tab row sits on the plain page, so it's glass without blur, which keeps scrolling smooth on a phone.
- **What a web page can't copy:** real lensing (glass bending what's behind it), highlights that move with the phone's motion, glass that flips light or dark by itself from what's under it, and controls morphing into one another. Not every browser tells a web page about Reduce transparency (Safari didn't when this was written), so on iPhone that one setting may not reach LifeHub; Increase contrast and Reduce motion do.
- **Old colour names kept.** The slate colours from before decision 079 are aliases for the new grays, so a page written against them still draws.

## 082 · Health sets sleep quality and estimates energy

- **Why:** you wanted sleep to come from Health's own sleep measure and the check-in to use more of what Health has, so less is left to rate by hand.
- **Apple's scores are closed.** Apple's Sleep Score and Readiness score can't be read by Shortcuts or any other app (Apple's developer forums, Sep 2025; Readiness has no HealthKit type). The data under them can be: sleep stages, heart rate variability and resting heart rate. So LifeHub works out its own two ratings from that.
- **Sleep quality** comes from the night's stages, following the two Sleep Score parts the samples carry: how long you slept and how long you lay awake in the middle. 7.5 hours or more is 5, down to 1 under 5 hours; 30 minutes awake takes one off, an hour two. Bedtime regularity, Apple's third part, would need past bedtimes kept, so it's left out.
- **Energy** is estimated like a readiness score: this morning's heart rate variability and resting heart rate against the middle of your last 30 mornings, and last night's sleep, starting from 3. It waits for 7 mornings of readings. Today says "Health estimates energy" so a lighter day never reads as something you rated.
- **More is kept.** To have a usual to compare with, each check-in now keeps that morning's resting heart rate and heart rate variability. Remove Health numbers in Settings takes them off too.
- **Yours wins.** Pick another energy or sleep quality number and it's yours for the day; Health fills the next day as usual. Mood stays yours.
- `HealthImport.SleepQuality` and `HealthImport.EstimateEnergy` are in Core with tests. New columns on `lo_check_ins`: `SleepQualityFromHealth`, `EnergyFromHealth`, `RestingHeartRate`, `HeartRateVariability`.

## 083 · A Sunday review that fills itself in

- **Why:** you wanted one page each Sunday with your sleep and gym trend, what you learned, new records and the week ahead, as automated as possible. The weekly digest is a few lines for push or email, and the guided weekly review asks you to work through it; neither shows the week at a glance.
- **Insights › Sunday review** (`/insights/week`). Five tiles (sleep, exercise, learned, collection, tasks), the seven days as a strip (sleep bar, minutes moving, active or rest), a four-week trend table, the week ahead beside it, then a few plain sentences per part and your habits against their aim. Earlier weeks are one tap back.
- **Nothing to press, nothing stored.** Like Year in review (decision 034), it's worked out on every visit from the rows you already log: check-ins (Apple Health fills sleep and movement, decision 070), habits, finished tasks, the day's skill and study sessions, Study cards, copies added, plays and work wins. It opens on the same week as the guided review: from Saturday the current week, otherwise the week just finished.
- **An active day** is 20 or more minutes moving, an exercise habit ticked or an exercise task done, using the Week page's exercise words (decision 066). The exercise tile reads against the Week page's exercise days setting.
- **The week ahead** comes from the Week page for the next week: one-off blocks and exercise from your routine with their times, then tasks and repeats, four a day and a count of the rest (other routine blocks repeat daily and would crowd it). Bills due show by name only. It shows only on the latest week, since an older week's "next week" is history. Your top three from the guided review show under it; until you've done the review there's a button to start it.
- **It finds you.** The Saturday-to-Monday bell nudge now opens the Sunday review, which leads into the five-minute guided review, so there's still one nudge. The weekly digest's push or email link opens it too.
- **Lessons you marked known in an area check don't count as learned**, and a lesson picked twice counts once.

## 085 · LifeHub reads your Google and Apple calendars, and the routine has common blocks

- **Why:** you asked for your Google and Apple calendars to link to LifeHub on their own, and for the usual week (work 8 to 5 and the like) to be there, so the Week page knows when you're busy. Until now LifeHub only sent its calendar out (decisions 030 and 047) and read nothing back.
- **One way in for both: the calendar's private link.** Google Calendar's "Secret address in iCal format" and an iCloud calendar's public link are both plain iCalendar feeds, so one reader covers both. Google's other route (OAuth, or sharing your main calendar with the service account) needs a Google Cloud sign-in flow or exposes the calendar to the service account's key; Apple has no web API at all, and a Shortcut would have to run on the phone every day. A link is pasted once in **Settings › Calendar › Calendars LifeHub reads** and read every 30 minutes on the server. Steps are in [`linked-calendars.md`](linked-calendars.md).
- **The link is a secret.** Anyone with it can read that calendar, so it's encrypted with the app's key ring (the same as Spotify's token) and never shown again; Settings shows only its host. Only https is taken (webcal:// is turned into https://), and nothing from it is logged but an id and a count.
- **Read-only, and less than the calendar holds.** LifeHub keeps each event's title and times, never notes, places, guests or alarms. The copy covers 7 days back to 120 ahead and is replaced on every read, at most 2,000 events per calendar and 10 calendars. A read that fails keeps the last copy and says why in Settings. A link is read before it's saved, so a wrong one never sits there looking linked. The demo never reads a calendar.
- **What the reader understands:** timed and all-day events, time zones by IANA or Windows name, DTEND or DURATION, repeats (RRULE with FREQ, INTERVAL, COUNT, UNTIL, BYDAY with ordinals like 2TU or -1FR, BYMONTHDAY and BYMONTH), EXDATE, moved or cancelled copies (RECURRENCE-ID) and cancelled events. Repeats keep their wall-clock time across a clock change. Events marked free still show but don't block time. Events from LifeHub's own feed (`…@lifehub`) are skipped so nothing shows twice.
- **Where they show:** the Week page (timed events in each day's schedule, labelled with the calendar's name; all-day ones above it), the Timeline, Home's "next up" and the Calendar page, which gets a "Your calendars" filter. They're read-only in LifeHub. Week suggestions (decision 066) plan around them, so a hobby evening won't land on a dinner that's already in Google.
- **Never sent back out.** The feed (030), the Google Calendar sync (047) and Ask (057) keep using only LifeHub's own rows, so another calendar's events are never written into Google or a subscribed feed.
- **For other features:** `LinkedCalendarService.EventsAsync` and `BusyAsync` give the events or the busy stretches for a range of days, so anything that picks a time, like study sessions, can avoid them. Study sessions saved as schedule blocks already go out to the phone through the feed and the Google sync.
- **Common blocks for the routine.** The Week page's routine card has **Common blocks**: Work (weekdays 8 to 5), Commute, Lunch, Gym, Dinner, Read before bed and a Sunday reset, each with times to change before adding. Ones already in the routine are greyed out. The times are ordinary defaults written in code, since this repository is public; nothing personal is filled in.

## 088 · Closer to Apple Health, element by element

- **Why:** on your iPhone the bottom bar floated well above the screen's edge, and you wanted every element as close to Apple Health as it can be. Each element was compared with the current Health app (your screenshot and Apple's own pictures) and Apple's Human Interface Guidelines. The shared pieces are in one stylesheet, `css/apple.css`, loaded after the module stylesheets, so every page follows it.
- **The bottom bar sits lower.** On an iPhone it now sits inside the home-indicator area, about 26pt from the bottom, where Health's does, rather than 12px above all 34pt of it. On screens without that area it keeps a 10px gap. Content, snackbars, sheets and sticky buttons clear it from one token, `--shell-tabbar-clearance`. The selected tab's label turns blue with its icon, as in Health.
- **The device's own typeface.** San Francisco on Apple devices (Segoe UI or Roboto elsewhere), in place of Atkinson Hyperlegible Next (decision 036). Body text is 17 on phones, large titles 34 bold and section titles 22 bold, iOS's sizes. Atkinson stays as the last fallback, so it's one line to bring back.
- **Top bar like an iOS navigation bar (phones).** No strip or line: content fades and blurs as it scrolls under it. The small page title appears once the big title has scrolled under the bar. The bar's buttons sit together in one glass capsule, as iOS 26 groups toolbar buttons.
- **Buttons:** gray capsules with no outline; plain buttons ("Open Today", "Calendar") are tinted text. **Segmented controls:** a gray track with a raised selected segment. **Filter chips:** gray capsules, filled when chosen. **Switches:** the on/off rows in Settings are iOS switches. **Checkboxes:** round, as in Reminders. **Coming up** on Home is a grouped list in a rounded card. **Search:** Home's Ask field is a capsule with a magnifier. **Summary chips** are more compact. **Badges** are Apple's red with a white count. **Empty states** are centered. **Progress bars and charts:** rounded bars without an outline, and a light dashed grid.
- **Left different from Health, on purpose.** Text fields keep a visible outline, and a switch that's off keeps a faint one: WCAG 1.4.11 asks for 3:1 edges on controls that have no words, and Apple's gray-on-gray fields don't meet it. Buttons can drop theirs, since their words show they're there. The green of a switch that's on is Apple's darker green in the light theme, so it still stands out on white.

## 090 · More Liquid Glass, with glass cards to try
Griffin asked for the design to be more Liquid Glass than 087 and 088 made it.
- **Clearer glass.** The bars and controls let more of the page through (less gray fill, a stronger blur that
  lifts the colour behind) and catch the light on every edge, not only the top.
- **Colour behind the glass.** Each page has the module's colour and a warm pink glowing at the top, as Health
  tints the top of its pages, and a faint wash lower down, so the tab bar always has colour to pick up. On a
  plain black page there was nothing for the glass to show.
- **Glass controls.** Buttons, segmented controls, chips, the Ask field and Quick add get the glass sheen and
  edges. They sit on the page, so they don't blur.
- **Motion.** The selected tab's lens slides to the next tab (js/glass.js measures it), controls swell a little
  when pressed, and the phone's tab bar shrinks while you scroll down and comes back when you scroll up or
  move focus into it, as iOS 26's does. Every tab stays a 44px target. Reduce motion keeps the states and
  drops the movement.
- **Glass cards are a choice, not the default.** Apple keeps glass for the controls that float over content,
  so cards stay solid. Settings > Appearance > Cards: Glass makes cards see-through too, for anyone who likes
  it. A card inside a card stays plain so glass never stacks.
- **Accessibility settings still win.** Reduce transparency, Increase contrast and a browser that can't blur
  all turn the glass, glass cards included, back into solid fills.
- **Pictures.** Chromium draws backdrop blur in CI screenshots; Playwright's Linux WebKit doesn't, so review
  pictures come from Chromium, and nothing here has been checked in Safari on an iPhone by the test run.

## 086 · A hobby roundup, matched to your collections

- **Why:** you asked for a curated roundup of fun things around your hobbies, as automatic as possible.
- **Insights → Hobby roundup.** Stories from a few feeds, grouped by hobby, at most four per hobby and twenty in all, from the last two weeks. Stories that name something you own or want come first and say so ("Mentions Mac Miller, on your shelf"). **Hide** removes a story for good.
- **Starting feeds**, one or two per hobby, all public RSS: Pitchfork album reviews and news (music), Brickset (LEGO), Nintendo Life news (Nintendo and Pokémon), PC Gamer (Steam and PC games), Cavs Nation (Cavs) and Book Riot (books). You edit the list on the page, one "Hobby | https address" per line; up to 20, https only. An empty list turns the roundup off.
- **Matched against what LifeHub already knows:** artists and authors of releases you own, titles of games and books you own, and everything on your wishlist. A name only counts as a whole word or phrase, names under four letters and ones like "Various Artists" are ignored, and the longest name wins.
- **Read on your server.** Feeds are fetched two minutes after start, then every six hours, or with **Check for new stories**. Each read has a 20-second limit and a 2 MB cap, DTDs and external entities are off, and only https links are kept or shown. Titles and summaries are stored as plain text. Matching happens on the server, so the sites never see your collections. Stories are kept three weeks (`in_roundup_items`). Not in the demo.
- **Not done yet:** a short write-up by your local model. Follow-ups from your email come next, on the shared Gmail link (decision 080).

## 089 · Learning: explain it again, and what to study next

- **Why:** retelling a lesson from memory some days later is what makes it stick, and you asked for recommendations on what to learn next.
- **Explain it again.** A week after you learn a built-in lesson, the Learn tab asks you to explain it again from memory, with only its title showing. Your model checks it against the lesson where it's set up; otherwise you compare. You say how it went: **I remembered it well** moves it on to a month, then three months, and after three good ones in a row it's done. **It was shaky** starts it over at a week and brings that lesson's cards back tomorrow. **Later** leaves it for another day. Lessons learned before the FreeRTOS path still count.
- **Stored as a review in the learning log** (`LearningKind.Review`, with the lesson's key in a new `SkillKey` column), so the minutes count toward your week and the explanation is kept for next time. Nothing else is scheduled or stored.
- **Up next for you.** A card on the Learn tab with up to three tips from fixed rules, each with its reason and a link: a lesson ready to explain again; the area whose track cards you miss most (3 misses or more); an area you haven't started once you've covered something; a nudge after 3 days without learning; and study sessions if they're off. The same history always gives the same tips.
- The lesson's text is one shared component now, so the day's lesson and a review show it the same way.

## 084 · Price watch: the most you'd pay, and an alert when it's reached

- **What:** MediaVault → Price watch (`/media/price-watch`, also a button on the Wishlist). Each item has the most you'd pay. LifeHub checks every 6 hours and, the first time an item's price is at or under that, sends one alert through the reminder channels (ntfy, email) and shows it in the notifications panel. A further drop alerts again; a rise above the target re-arms it. Its link opens the page in LifeHub, which links on to the listing. **Nothing is ever bought.**
- **Where prices come from**, official APIs only:
  - **Records and CDs:** the lowest Discogs listing that the 6-hourly price check already stores for the wishlist (decision 050). No extra calls; only wishlist records with a Discogs pressing can be watched.
  - **Steam games:** IsThereAnyDeal's free API (a key from an app registered on isthereanydeal.com), the cheapest of Steam and the authorised PC stores it follows. Its terms ask for caching and staying well under the rate limit: the game lookup is cached for a week, prices are asked every 6 hours.
  - **LEGO sets and Switch 2 or other console games:** the cheapest new Buy It Now listing on eBay, shipping included, through the Browse API (a free eBay developer production keyset). It searches the LEGO Complete Sets and Video Games categories; a listing counts only when its title has every search word and isn't instructions, an empty box or a case; prices under a fifth of the target are skipped as parts. eBay's API license asks that listing prices shown be at most 6 hours old and kept apart from other sites' offers: each watch shows one source's price.
- **Not used, and why:** store pages (LEGO.com, Nintendo eShop, Amazon, Target, Walmart, Best Buy's site) aren't scraped: their terms forbid automated access. Nintendo has no public price API. Best Buy's API refuses keys for free email addresses. Amazon's needs an affiliate account with sales. BrickLink and Brickset don't give current shop prices for a sealed set.
- **Newest price only.** Each check replaces the last; a failed check clears the price (an old one can't be shown as current) but keeps the alert state, so the same price isn't pushed twice. Watches live in `mv_price_watches`; removing a record removes its watch.
- **Off until set up.** Each source says on the page when its key is missing. The demo and tests never call IsThereAnyDeal or eBay. Setup: [`docs/price-watch.md`](price-watch.md).

## 091 · Mail to follow up

- **Why:** you asked for LifeHub to look at your email for follow-ups you should make.
- **Insights → Mail to follow up**, through the one mail link (decision 080). Two kinds, by fixed rules: a mail from a person in the last two weeks that asks you something (a question mark, or "can you", "let me know" and the like, in their own words above any quoted reply), a day old or more, with nothing from you on the same subject since; and a mail you sent that asks something, three days old or more, with no answer on that subject. Subjects match with "Re:" and "Fwd:" dropped. Mail from services and lists (no-reply, notifications, receipts and the like) and Gmail's promotions, social, updates and forums tabs are left out. At most eight, replies first.
- **You choose what happens.** **Add as a task** makes a 10-minute task for today ("Reply to Dana: Saturday plans") in the Mail area. **Hide** drops it. Nothing is sent, marked, moved or labelled in your mail.
- **What's kept:** mail is read into memory, checked at most every half hour unless you press **Check again**, and dropped. Only a short hash of each follow-up you hid or turned into a task is stored (`insights.followups.handled`).
- **Setup:** the same app password as Finance (`Mail:Imap:User`, `Mail:Imap:AppPassword`). Without it the card says so.

## 092 · A closet, scanned one piece at a time

- **Why:** Griffin wants to scan his closet, see what he owns and in which sizes, get ideas for what to wear and see what's missing. This is the first part: photograph, check, save, browse.
- **The model he already runs.** Clothes are read by the same Qwen3.5 4B as record photos and Ask (decision 063), with the same settings, so there's nothing new to set up and closet photos stay on the server. Published tests on clothing photos, all with larger hosted models, scored about 0.57 to 0.70 (macro F1) on what a piece is, 0.42 to 0.56 on pattern and 0.36 to 0.52 on fabric, and the priciest model led the cheapest by about 10 points overall ([arXiv 2601.15711](https://arxiv.org/abs/2601.15711)). So a paid model would still need every piece checked. No published clothing test of Qwen3.5 4B was found, and it hasn't been tried on real clothes yet.
- **Ask only what a photo can show.** A photo of the piece gives its type, color, pattern and any brand printed on it, each picked from a short fixed list (brand aside), because free wording turns one color into three. Size and fabric can't be seen, so they're read only from a photo of the tag, copied as printed, or typed. A "size" that isn't shaped like one is dropped.
- **You have the last word.** Nothing read counts until you save it. Fields the model was unsure of say so, and a brand read off the piece always does. Saving ends any reading still to come, and a tag only fills fields that are empty.
- **In the background, one at a time.** A photo takes a minute or two on two cores, so you photograph a stack, leave, and check them later; **Save, next** goes through the stack. A photo that fails is tried three times, half an hour apart, then left for you to fill in. Two failures in a row end the round, so a model that's down doesn't use up every photo's tries. Ask waits its turn behind a photo and may fall back to its rules meanwhile.
- **Works without a model.** Photos then go straight to "to check" with nothing filled in, and pieces can be typed in without a photo.
- **One piece to a photo, not a whole rail.** On a rail most of each piece is hidden, and one wrong split makes two wrong entries. A rail photo may come back later as a way to check nothing was missed.
- **Stored** in `cl_items` with photos beside the others (1024 px, plus a small one for the grid), so backups and the demo reset cover them. Settings › Export has a CSV.
- **Next:** what to wear, and gaps (decision 093).

## 093 · What to wear, and what's missing

- **Why:** the second half of what Griffin asked for in decision 092: outfit ideas for the day, and the gaps in the closet.
- **Rules, not a model.** Every choice is a rule that can be read and tested: what suits the weather and the occasion, how long since each piece was worn, and colors that go together (neutrals and blue jeans with anything, one loud color and one pattern at a time). The same closet and day always give the same ideas, at once, on two cores. A model would take minutes and couldn't say why.
- **Weather in five steps,** from hot (80° and up) to cold (below 40°), by the middle of the day's range between 7 AM and 9 PM. Cool days add a layer, cold ones a coat too. A tap on another step overrides it.
- **The forecast is the National Weather Service's.** Griffin chose it over picking the weather by hand. It's free, US only and needs no account. The server sends it an area rounded to a tenth of a degree (about 6 miles), under the app's name, and nothing about its owner or the clothes. The area is typed once in Settings and rounded before it's saved, so the exact spot isn't kept either. The browser isn't asked for its location, which LifeHub blocks everywhere. A forecast is kept an hour; when the service is down the last one does for 12 hours. With no area or no answer, the page starts from the usual for the month and says so.
- **The occasion comes from the day.** Something like a wedding or an interview on a calendar means dressed up; a block or routine called Work, or in the Work area, means work; otherwise everyday. The page says what set it, and a tap changes it. On the day of a Cavs game marked Going, pieces with Cavs in their name, brand or notes come first.
- **Wear this** logs the outfit for that day (`cl_wears`, one row per piece and day). A top then rests a week, pants and layers three days, shoes one; coats don't rest. A resting piece can still come up when there's little else, last. The closet export has a "Last worn" column.
- **Gaps are counted, never guessed.** From ten checked pieces up, each gap shows its count and what it means for getting dressed: none of something, too few to get through the rest days, or pieces in another size than most. No brands, products or shops. **Add to my tasks** makes a task to decide about it, and **Not for me** puts the gap away until it changes.
- **Not in it:** weather outside the US, more than one outfit a day, dress codes finer than three steps, and learning taste from what gets picked. The log is there if that's wanted later.

## 094 · A colour for each tab, and a lens you can drag
Griffin asked for the phone's tabs to have their own colours again when selected, and for the sliding highlight
on the bottom bar.
- **Colours.** In the repository's history the selected tab was never coloured by module: it was light gray
  before 079 and LifeHub's blue after. So each tab now takes its module's colour, as the sidebar's dots do:
  green for LifeOS, purple for MediaVault, blue for Finance, and pink for Home so all four differ. Dark mode uses
  lighter versions of those colours, light mode the darker 700s, so the label stays 4.5:1 on its lens
  (TokenContrastTests checks all eight).
- **The lens.** The glass behind the selected tab takes a light tint of the same colour, and the tint blends
  from one tab's colour to the next as the lens slides. The lens slides on the bottom bar itself: pages change
  inside the running app, so the bar isn't redrawn and nothing jumps.
- **Dragging.** As on an iPhone, a finger can press a tab, drag the lens along the bar and let go over another
  tab to open it. A press that barely moves (under 8px) is an ordinary tap. Tabs stay links, so keyboards and
  screen readers use them as before.
- Reduce motion keeps the colours and drops the movement.

## 095 · Panels blur what's behind them, and the page shifts colour as you scroll
- **Blur.** On Griffin's iPhone the notifications panel let the page show through sharp. A backdrop filter only
  blurs what's inside its nearest backdrop root, and any element with a backdrop filter is one. The panel opens
  inside the top bar's glass button capsule (phone) or the glass top bar (computer), so it could only blur
  those. Their glass now sits on a `::before` behind them instead, which isn't an ancestor of the panel, so the
  panel blurs the page. Safari and Chrome behave the same way here. Sheets, the command palette, menus and
  dialogs open outside any glass element, so they already blurred.
- **Colour down the page.** As Health's background shifts from section to section, LifeHub's page now moves
  through soft bands below the top glow: red, then purple, then blue, spanning the page's height and scrolling
  with it, so the colour behind the cards changes as you scroll. Cards stay solid. The bands are faint (11% in
  dark mode, 6% in light), so text on the page keeps its contrast, and nothing moves on its own, so Reduce
  motion has nothing to stop.

## 096 · A pill-shaped tab bar
Griffin asked for the phone's bottom bar and its buttons to be pill shaped: straight top and bottom edges and
fully round ends. The bar is slimmer (58px, was 64), the selected tab's highlight is a wide, flat pill that sits
with even space inside the bar, and Quick add is a blue pill of the same height instead of a circle. Shrunk on
scroll, the bar is a little wider than before (78% of the screen, was 70%) so the highlight stays a pill rather
than a circle. Every tab stays at least 44px tall, and the highlight is measured again whenever the bar or a tab
changes size, so it fits when the bar shrinks, grows back or is dragged across.

## 097 · The bars stay put after the phone's keyboard closes
On an iPhone, the installed app could leave the tab bar stuck partway up the screen, with the top bar gone and
empty space under the page. While the keyboard is open the page can scroll past its end by the keyboard's height,
and the installed app sometimes kept that extra scroll after the keyboard closed. Everything fixed to the screen
(the tab bar, the fade behind it, the top bar) moved up with it. Now, once nothing is being typed in (after the
field loses focus, the visible area grows back, the app comes back to the front or the phone turns), js/glass.js
takes back any scroll past the page's end and folds a visible area left below the page back into its scroll.
It never moves the page while a finger is down, while a field has focus, or while the page is still moving
(a scroll or the bounce at either end): it waits until the page has been still for a quarter of a second. Pinch
zoom is left alone. tests/a11y/viewport.mjs plays the keyboard's part in WebKit and Chromium (focus a field,
shrink the window by a keyboard's height, scroll to the end, close it, restore the window) on Home, LifeOS, Media
and Finance, and checks the tab bar is at the bottom, the top bar at the top and the page inside its end. Neither
engine can open an iPhone keyboard, so the test guards the fix but couldn't show the fault itself.

## 098 · Pull a sheet down to close it
Every sheet (Quick add, What's on the turntable, the editors, the More menu) comes from Shared/Sheet.razor and
shows a grab handle on a phone, but none could be swiped away. Now pulling down on the handle or the title moves
the sheet with the finger, and so does pulling down on its content once that is scrolled to its top; otherwise
the content scrolls as usual. Let go past about a third of the sheet, or with a quick flick, and it slides away
and closes through its own Close button, so focus goes back to what opened it; let go early and it springs back.
Touch only: a mouse and the keyboard still use the X, the backdrop and Escape. Reduce motion drops the slide.
tests/a11y/sheets.mjs sends touch events to check all of this.

## 099 · Moving between a section's tabs
Tapping Library then Discover in Media (and the same in LifeOS and Finance) felt like a reload. Measured from the
tap, the next page arrives in about a tenth of a second and never shows a blank screen, even on a slow
connection, but each page draws its own tab row: the new row appeared with the highlight already on the new tab
(it never slid), scrolled back to its start sideways, and the content swapped in one frame, sometimes with a
frame of grey loading lines. Now a tap moves the highlight to the tapped tab at once and bolds its label, the
next page's row starts from where the highlight and the sideways scroll were and slides to the tab (placed
before it is first painted, so it never shows a frame in the wrong place), and only what's under the title and
the tabs fades in, by opacity alone. Reduce motion keeps the same states without the slide or the fade. Back,
scroll position and focus are left to the router as before. The tab row still sits under each page's own title
and buttons, so it can move up or down between pages whose headers differ, such as Library's two buttons.

## 100 · The background takes its colour from what's on screen
Decision 095's bands were the same red, purple and blue on every page, painted once, so the background looked
static. Now js/ambient.js keeps one fixed layer behind everything with three soft glows, near the top, the
middle and the bottom of the screen. Each glow takes the colour of what fills that part of the screen: a cover
first (its main colour, picked from the picture by hue and saturation once per cover and remembered on the
device), otherwise a card's own accent (Today green, Finance blue, Media purple) or anything marked
data-ambient (Home's reminders are amber). An empty part takes its neighbour's colour or the page's accent. The
colours fade into each other over 0.9 s as you scroll or change page. It looks again only after the page moves,
at most about eight times a second, and changes nothing when the colours stay the same. Cards stay solid, so the
colour shows around and between them. Reduce transparency and Increase contrast turn the layer off; Reduce
motion keeps the fade, since nothing moves. Without the script, decision 095's bands stay.
In dark mode the installed iPhone app now draws under the clock and the Dynamic Island
(apple-mobile-web-app-status-bar-style black-translucent), so the colour runs to the top of the screen instead
of stopping at a black strip; the top bar already leaves room for the safe area. Light mode keeps a plain bar
("default"), because the clock's text is white over a translucent bar. js/theme.js picks between the two, and
an installed app reads it when it opens.
Badges such as "Needs input" use the control fill instead of the page's black and stay on one line.

## 101 · The tab bar shrinks and grows as one piece
Griffin asked for the bottom bar to scale when it gets bigger and smaller. Frame by frame, it didn't change as
one thing: Quick add snapped to its new size at once, the labels were gone before the bar had moved far, and the
selected tab's highlight slid on its own slower curve, so it lagged the bar. Now the bar's ends and height, every
tab, the icons, the labels and Quick add all change size together on the same 320ms curve, and while the bar
changes size the highlight is measured on every frame and follows it exactly, then slides as usual once the bar
has settled. It stays a pill with the highlight inside at every size, every tab stays at least 44px tall, and
Reduce motion still switches between the two sizes with no animation.

## 102 · A section's tab row that scrolls sideways
On an iPhone, LifeOS's row (Today, Week, Timeline, Board, Habits, Goals) is wider than the screen. Scrolled
sideways, its bright edge, drawn as ::after inside the row, scrolled with the tabs and showed as a curved line
through a tab; the row now keeps only its fixed rim. A touch screen keeps :hover on whatever was last tapped, which
left a second tab tinted as if selected, so the hover tint is for a mouse or trackpad only. When a page opens, or
its current tab changes, the row brings that tab to the middle if it isn't fully in view.
Griffin saw the highlight jump instead of slide on his iPhone (Reduce motion off). With a slow connection, and in
WebKit, the next page's row took over part way through the slide and either started it again or stood still
while the phone put the new page together. Now the slide runs on the Web Animations API, which the browser keeps
moving while the page's script is busy; the new row picks it up at the point it had reached by then and finishes
it in the time left, and the old row no longer scrolls while its page is on the way. Reduce motion still moves
the highlight with no slide. A desktop WebKit can't show an iPhone's timing, so the iPhone is the final check.

## 103 · Finance rows, health trends and a money review

- **Finance rows:** Bills use a two-column grid at every width, including narrow cards on a desktop. Names and status share the flexible column; amounts and actions have their own space. Long transaction notes clamp only a preview inside a 44px-or-larger summary; the summary stays visible after expansion so the note can be closed. Missing categories are text, not empty outlined pills. Transfers carry no sign because the sheet does not encode their direction, and are excluded from the list's in/out totals.
- **Writes:** FinanceStore serializes reads and writes under one gate and invalidates both cached answers after every write attempt. Mark paid compares name, date and amount so another month's same-name bill cannot be marked by a stale confirmation. Transactions apply changed query parameters when Ask navigates within the current page.
- **Health:** `/lifeos/health` reads the existing 28-day check-ins, with no new tables or hosted AI. Seven-day comparisons need three logged days on both sides; missing values are never zeroes. Four-week summaries and raw daily readings link to the existing Sunday review. The in-bed fallback now ignores asleep stages outside the selected night.
- **Money review:** `/finance/review` derives actions and contribution-only goal timelines from the current sheet. Adding a task is explicit; matching open Finance tasks are reused, and sample findings never create personal tasks. The cash-flow page adds 60- and 90-day views and states its exclusions.
- **Connections:** The owner wants direct health and financial connections explored. `docs/direct-connections.md` records the native HealthKit route and optional Plaid route, their prerequisites and the reconciliation needed. No bank connection, paid service or native companion is enabled by this change.
- **Regression checks:** Five widths, enlarged text, both themes, long notes, neutral transfers, and same-page query navigation are covered by `tests/a11y/finance.mjs`; new pages are in the shared accessibility and page-frame checks. Unit tests cover health coverage, sleep fallback, bill identity, cache ordering and savings timelines.

## 104 · Home care, guided debugging and stopping recurrence

Home chores reuse LifeTask recurrence and history, with optional room, effort and responsibility metadata. Storage notes have their own small directory. Starter chores and short-reset plans require explicit selection. Week suggestions open a recurring editor without saving automatically.

Stopping a task marks the selected occurrence and descendants stopped, retaining completed states and dropping open work. Reminders retain an anchor and stopped timestamp, and stopped reminders are excluded from calendar/delivery. Finance stopping writes only an identity-checked, non-formula Status cell to Inactive, preserving the row and Paid state. It never cancels an external service. Existing bills and recurring definitions remain separate records.

Debugging practice uses bounded deterministic models and the existing Learning history. It never compiles submitted code; scoring reflects first choices and explanations remain ungraded. SQLite/PostgreSQL migrations add the metadata, reminder lifecycle fields and storage table. Existing task effort starts at Normal.

Phone chrome uses the navy shell color instead of black. Notifications dismiss on outside pointer/click events without blocking the outside action, ignore inside events and keep Escape focus behavior. `tests/a11y/home.mjs` exercises the flows in desktop/phone browsers; new screens and dialogs join the accessibility audit.

## 105 · Finance reporting periods and separate budget measures

The Dashboard's selected month is now read from its explicit Month label. A successful read in a new month does not establish the reporting period. Closed-month headings say complete, suppress a today pace marker and per-day allowances, and use that same month for category totals and transaction links. If the summary's month cannot be established, the app uses current dated transactions without a plan comparison and explains the missing period.

The sheet's Left to spend tile measures the discretionary budget, while Spent so far and its plan note cover overall spending. These are displayed separately. Overall remaining/overspend comes only from the overall plan note. A plan inferred from a rounded note is approximate and is no longer presented as an exact total alongside the headline. Unit and rendered-page tests cover year rollover, a missing period and conflicting discretionary/overall measures. The workbook is read only for this correction.

## 106 · Previewable home packs with existing-work checks

Home care now offers organization, everyday care and one-time room-reset packs. They start unselected; drafts can be adjusted before adding. Repeating tasks reuse the task engine and one-time resets have no default deadline. The Home room filter clears after adding a pack so its newly added work is visible.

Existing open/stopped LifeOS tasks and saved linked-calendar occurrences are matched by normalized names and known aliases. Room labels distinguish separate rooms when both are known. Calendar intervals are inferred only from at least three regular saved occurrences; bounded coverage, stale readings and unknown cadence are explicit. Existing upkeep calendars are read only. Possible overlaps require acknowledgement, and a changed overlap refreshes the preview without a partial add.

Pack markers reuse the task ImportKey namespace and persist through home-task successors, renames, completion and stopping. Replays skip existing markers instead of reviving work; the owner uses Add chore for an intentional extra copy. PCC successor behavior is unchanged. New packs use an atomic serializable transaction and share field application with the existing task editor, with no model migration.

## 107 · Stopped recurrence survives ordinary edits; financial writes use source identity

A stop timestamp is lifecycle history, not a side effect of the repeat selector. Task/reminder edits preserve it and its recurrence/delivery history; a new item is the explicit way to start separately. Stopped recurrence and roomless Home effort remain exportable.

Card-bill display projection keeps the raw nullable source amount for stale-row checks. Inactive recurring definitions suppress only one exact product/amount/cadence/account match; ambiguous matches stay visible. An optional Account column belongs to the recurring table, never its neighboring accounts table. Existing Sheets reads and positional writes still cannot isolate concurrent external editors. See [recurring lifecycle quality](recurring-lifecycle-quality.md).

## 108 · Inbox capture, simpler task editing and owner-selected automatic routines

Tasks gains Inbox, Today and Lists over the existing area/project fields. Title-only capture defaults to Inbox; dates stay optional. The shared editor exposes When, List and Repeat progressively and preserves unopened fields. Plan, move and complete can act on a selected batch under a serializable transaction. A full-scalar comparison guards temporary Undo, including any generated recurring successor. Later edits or stopped series prevent Undo from erasing newer work.

Automatic setup offers 24 routines across home, admin, health and learning. Selection and activation are explicit; no startup seeding or new background worker is introduced. Existing recurrence maintains one next occurrence. The preview reads saved tasks, habits, Study preferences, internal schedule/routine blocks and bounded linked-calendar readings, then rechecks advisory matches before atomic activation. Stable markers survive rename, completion and stopping; Home routines share pack identity. See [Tasks and automatic routines](task-workspace.md).
