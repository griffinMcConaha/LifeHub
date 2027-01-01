# LifeHub

A self-hosted personal platform: one signed-in shell with three modules, a shared calendar, a closet and insights.

- **MediaVault**, a collection app for vinyl, CDs, games and books, with vinyl first. Add a
  record by barcode, by typing, or **from a photo** of the sleeve and label: the barcode is read
  on your phone, and an optional local model reads the rest, including the runout. **Stats**
  counts the shelf and what gets played; **Discover** digs out records that have gone quiet and,
  when you ask, lists your artists' other studio albums from MusicBrainz.
- **Finance**, a new view of your Google Sheets budget. The sheet stays the master copy; LifeHub
  reads it, shows net worth, spending, bills and goals, and writes back only a category or a
  bill's Paid box or a recurring row's stopped status after you confirm. It also works out, from your own history: spending against
  your usual by this day of the month, your savings rate, charges that stand out, repeating
  charges (with price rises and ones missing from the sheet) and a 30/60/90-day checking forecast.
- **LifeOS**, a daily planner: Today with a capacity that follows your morning check-in, a
  Week page with your weekly routine (common blocks like work 8 to 5 are a tap away) and suggestions you can add or dismiss, a timeline, a task board, tasks you can edit and that can
  repeat (every few days, weekly, monthly, every few months or yearly), habits, goals (including Finance goals), a guided weekly review, People (waiting on and keep in
  touch), a Journal of decisions and work wins, and Study flash cards. [Tasks](docs/task-workspace.md) adds Inbox capture, a compact editor, lists, bulk organization with guarded Undo, and previewable automatic routines for home, admin, health and learning. Home care adds room checklists, short resets and a searchable storage directory; Debugging labs adds guided embedded practice. See [Home care and labs](docs/home-care-and-labs.md). [Home task packs](docs/home-task-packs.md) add previewable room resets and organization tasks with existing-work and linked-calendar checks.
  It can import your Airtable Command Center once, from its Google Sheets backup, after you
  confirm.
- **Calendar** puts everything with a date in one place: LifeOS schedule blocks, planned and
  due tasks, goal deadlines and Finance bills, by month or week. A private, read-only feed link
  puts it in your phone's calendar too (amounts left out). It also reads your Google and Apple
  calendars through their private links, so their events show on the Week page and the Calendar
  ([steps](docs/linked-calendars.md)).
- **Cavs** keeps your season-ticket home games in one place. The schedule comes from the NBA's public
  schedule twice a day; you tick the games your plan covers once, then mark each one going, can't make
  it, swapped or passed on. Plan games you haven't settled show when the ticket exchange stops taking
  them (48 business hours before tip-off), ring the bell in the last week, and can set a reminder.
  Member events sit beside them.
- **Closet** keeps what you own to wear. Photograph a stack of clothes, one piece to a photo; the
  local photo model works out each one's type, color and pattern in the background, you check it and
  add the size (typed, or read off a photo of the tag), and then you can browse and search it.
  **Outfits** puts what to wear together for the day's weather and what's on your calendar, and
  leaves out what you wore lately. **Gaps** counts what it runs short of. The weather is the US National
  Weather Service's, for the rough area you set in Settings › Weather; without one you pick it yourself.
- **Insights** holds reminders (one-off or repeating, with snooze) that show in the bell, on
  Today and on the Calendar, and can go out by ntfy push, email or iPhone Shortcuts. Insight cards
  point out patterns across modules (sleep and tasks done, spending pace, habits, records you
  never play), each showing the numbers behind it. A **Sunday review** fills itself in each week: sleep and exercise
  by day with a four-week trend, what you learned, what you added to the collection, habits and the week ahead. **Ask** answers plain questions about your data
  and drafts tasks or reminders for you to confirm, with built-in rules or a small local model.

- **Private by default.** One owner account, HTTPS everywhere, nothing personal in the image, the
  repository or the seed data.
- **No paid services, no hosted AI.** Metadata comes from MusicBrainz, the Cover Art Archive and
  (optionally, with a free personal token) Discogs. All three have offline fakes, so the app,
  the tests and the public demo run without network access. The photo reader has one too.
  LifeHub uses Discogs' API but is not affiliated with, sponsored or endorsed by Discogs.
- **Propose, don't execute.** Lookups only ever *suggest* releases; you pick the pressing.

### Health and money reviews

**LifeOS → Health trends** compares the last seven days with the previous seven, shows four weeks
of sleep and movement, and lists daily readings. Missing readings stay missing; a comparison needs
at least three logged days in each week. It uses the existing Apple Health Shortcut and check-ins.
The **Weekly summary** button opens the Sunday review.

**Finance → Money review** brings together categorization, overdue bill records, dated balances,
low checking forecasts, unusual charges and recurring-charge changes. **Add task** explicitly adds
an item to the LifeOS inbox; reading the page changes nothing. Savings-goal timelines use only the
sheet's monthly contribution plans. Cash flow can look 30, 60 or 90 days ahead, with exclusions shown.
Transfers have no inferred direction and are separate from the transaction list's in/out totals.

Direct native HealthKit and bank connections are explored in [docs/direct-connections.md](docs/direct-connections.md).
They are not active integrations; the current data sources remain Shortcuts and Google Sheets.

## Stack

| Layer | Choice |
| --- | --- |
| UI | Blazor Web App (.NET 10 LTS), Interactive Server, MudBlazor restyled from design tokens |
| Domain | `LifeHub.Core`: plain C#, no EF or HTTP |
| Data | EF Core 10: SQLite in development, PostgreSQL in production; migrations for both |
| Auth | ASP.NET Core Identity (single owner), revocable API tokens for iPhone Shortcuts |
| Tests | xUnit |
| Ops | Docker Compose (app, Postgres, Caddy, backups), GitHub Actions CI |

## Repository layout

```
LifeHub.sln
src/LifeHub.Web             Blazor app: shell, pages, components, wwwroot (tokens.css, mediavault.js)
src/LifeHub.Core            Entities, enums, domain services (pure C#)
src/LifeHub.Infrastructure  EF Core DbContext + migrations, external API clients, file storage, backups
tests/LifeHub.Tests         Unit tests for Core, Infrastructure and Web helpers
tests/a11y                  Accessibility audit (axe-core, 44px targets, visible focus), run in CI
deploy/                     docker-compose.yml, Caddyfile, backup + restore scripts, deploy guide
docs/                       decisions.md (why things are the way they are), development notes
```

Each project has a `MediaVault`, a `Finance` and a `LifeOs` folder.

## Run it locally

Prerequisites: the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project src/LifeHub.Web
```

Open the URL it prints (http://localhost:5249). On first run there is no account yet: the server
log prints a line like

```
LifeHub first-run setup: open /setup and enter this code: 3F9A12C0DE
```

Open `/setup`, enter the code, and create your account. Development uses SQLite (`lifehub.db` next
to the project) and the offline fake metadata clients.

### Run the tests

```bash
dotnet test
```

### Run the accessibility audit

The audit signs in to a demo instance and checks every screen at desktop and phone size: axe-core's
WCAG 2.2 AA rules (contrast included), 44×44 px touch targets, and a visible focus indicator on
everything Tab reaches. CI runs it on every push. Locally, start the demo in one terminal:

```bash
LifeHub__Demo=true ConnectionStrings__LifeHub="Data Source=demo.db" LifeHub__StoragePath=demo-storage dotnet run --project src/LifeHub.Web
```

and run the audit in another:

```bash
cd tests/a11y && npm ci && npx playwright install chromium && npm run audit
```

## Configuration

Settings come from `appsettings.json`, then user-secrets (development) or environment variables
and Docker secrets (production). `src/LifeHub.Web/appsettings.Example.json` lists every key with
empty values. **Never commit real values.**

| Key | Meaning | Default |
| --- | --- | --- |
| `LifeHub:Database` | `Sqlite` or `Postgres` | `Sqlite` |
| `ConnectionStrings:LifeHub` | Database connection string | SQLite file in the content root |
| `Postgres:Password` | Merged into the Postgres connection string (Docker secret `Postgres__Password`) | — |
| `LifeHub:StoragePath` | Covers, photos, data-protection keys | `storage` |
| `LifeHub:ExternalClients` | `Fake` (offline fixtures) or `Real` | `Fake` |
| `LIFEHUB_DEMO` / `LifeHub:Demo` | Public demo mode: sample data, fake clients, nightly reset | `false` |
| `MusicBrainz:ContactEmail` | Sent in the MusicBrainz User-Agent, as their API asks | — |
| `Discogs:Username` | Your Discogs username | — |
| `Discogs:Token` | Free Discogs personal access token. Server-side only, never sent to the browser | — |
| `Spotify:ClientId` | Client id of your own Spotify developer app. Empty = Spotify sync off | — |
| `Spotify:ClientSecret` | That app's client secret (Docker secret `Spotify__ClientSecret`). Server-side only | — |
| `Spotify:RedirectUri` | Override for the callback the app registers; normally `https://<your domain>/settings/spotify/callback` | from `Reminders:PublicUrl` |
| `Steam:ApiKey` | Steam Web API key (Docker secret `Steam__ApiKey`). Server-side only. Empty = Steam sync off | — |
| `Steam:SteamId` | Your 17-digit SteamID64. Game details must be public on your Steam profile | — |
| `Finance:SpreadsheetId` | Id of your Google Sheets budget. Empty = labelled sample figures | — |
| `Finance:ServiceAccountJson` | Google service-account key JSON (Docker secret `Finance__ServiceAccountJson`). Server-side only | — |
| `Finance:ServiceAccountKeyFile` | Or a path to that key file (handy in development) | — |
| `Finance:AllowWrites` | `false` = read-only; otherwise only confirmed Category, Need / Want and Paid writes | `true` |
| `Finance:CacheFor` | How long one read of the sheet is reused | `00:05:00` |
| `Mail:Imap:User` | The Gmail address LifeHub reads (read-only) for Finance and other mail features. Empty = off | — |
| `Mail:Imap:AppPassword` | A Google app password for it (Docker secret `Mail__Imap__AppPassword`). Server-side only | — |
| `Finance:Mail:AddToSheet` | `false` = show what's found in mail without adding rows to the sheet | `true` |
| `Finance:Mail:Every` / `:LookbackDays` | How often mail is checked, and how many days back each check reads | `02:00:00` / `10` |
| `Reminders:PublicUrl` | Your LifeHub address, for links in pushed or emailed reminders (compose sets it from `LIFEHUB_DOMAIN`) | — |
| `Reminders:Ntfy:Url` / `:Topic` | ntfy server and topic for reminder pushes. Empty = off | — |
| `Reminders:Ntfy:Token` | Access token for a protected ntfy topic (Docker secret). Server-side only | — |
| `Reminders:Email:Host` / `:Port` / `:Username` / `:From` / `:To` | SMTP for reminder emails (STARTTLS). Empty host = off | port `587` |
| `Reminders:Email:Password` | SMTP or app password (Docker secret). Server-side only | — |
| `Ask:OllamaUrl` | A local Ollama server for Insights → Ask. Empty = built-in rules only; never used in the demo | — |
| `Ask:Model` / `Ask:TimeoutSeconds` | The Ollama model (the photo reader's too, so it stays loaded), and how long to wait before the rules answer instead | `qwen3.5:4b` / `30` |
| `Ask:KeepAlive` / `Photos:KeepAlive` | How long Ollama keeps the model after a request: `-1` = always, `10m`, or empty for the server's own setting | `-1` |
| `Photos:OllamaUrl` | A local Ollama server that reads record photos (MediaVault › Add › From a photo) and clothes (Closet). Empty = barcodes only, and clothes are named by hand; never used in the demo | — |
| `Photos:Model` / `Photos:TimeoutSeconds` | The vision model, the same as Ask's by default, and how long one photo may take before falling back | `qwen3.5:4b` / `120` |
| `Photos:BackgroundTimeoutSeconds` | The same for Match later and Closet photos, read in the background with nobody waiting (900 at most) | `600` |
| `LifeOs:ImportSpreadsheetId` | Id of your Command Center backup sheet, for the one-time import. Uses the Finance key. Empty = import off | — |
| `GoogleCalendar:CalendarId` | A Google calendar shared with the Finance service account (Make changes to events). LifeHub writes its calendar there every 15 minutes. Empty = off; never in the demo | — |
| `Cavs:ScheduleUrl` | The NBA's public season schedule the Cavs hub reads every 12 hours (fakes in development and the demo) | NBA's `scheduleLeagueV2.json` |
| `Cavs:ExchangeUrl` | Where the hub's "Open the ticket exchange" button goes | `https://seatgeek.com` |

Development secrets:

```bash
cd src/LifeHub.Web
dotnet user-secrets set "Discogs:Token" "<your token>"
dotnet user-secrets set "Discogs:Username" "<your username>"
dotnet user-secrets set "MusicBrainz:ContactEmail" "<your email>"
dotnet user-secrets set "LifeHub:ExternalClients" "Real"
```

For Finance in development, point at the key file instead of pasting the JSON:

```bash
dotnet user-secrets set "Finance:SpreadsheetId" "<sheet id>"
dotnet user-secrets set "Finance:ServiceAccountKeyFile" "/path/outside/the/repo/key.json"
```

Without a Discogs token, Discogs-dependent features (private collection import, pricing, pushing
records back to Discogs) are hidden with a note explaining why.

## Deploying

`deploy/README.md` is a step-by-step guide for an Oracle Cloud Always Free ARM VM with a DuckDNS
domain (or a Cloudflare Tunnel), Caddy for automatic HTTPS, nightly backups to Oracle Object
Storage, and a tested restore script. `deploy/server-setup.sh` prepares a fresh Ubuntu server, and
`deploy/update.sh` updates it from the images CI publishes, rolling back if the new version
isn't healthy.

## Design system

`src/LifeHub.Web/wwwroot/tokens.css` has three tiers: primitives → semantic → component.
Components only use semantic or component tokens; each module re-points `--accent` on its root
with `[data-module]`, and the shell uses `--shell-*` tokens so it never changes colour.
MudBlazor's CSS variables are re-pointed at the tokens (`css/mud-overrides.css`), so it does not
look like default Material.

Accessibility contract, checked in `TokenContrastTests`: text ≥ 4.5:1; interactive borders, focus
rings and chart marks ≥ 3:1; accent fills carry dark text. Colour is never the only signal, every
control is keyboard-reachable with a visible focus ring, touch targets are at least 44px, and
`prefers-reduced-motion` turns animations off.

## Decisions

Ambiguities in the brief, and how they were resolved, are logged in
[`docs/decisions.md`](docs/decisions.md).

## iPhone Shortcuts API

Create a token in **Settings → iPhone Shortcuts** (it is shown once). Send it as `Authorization: Bearer lh_…`.

| Call | What it does |
| --- | --- |
| `GET /api/v1/pick` | Tonight's pick: `releaseId`, `title`, `artist`, `reason` |
| `GET /api/v1/music?q=salt` | Search music by title or artist (25 max) |
| `POST /api/v1/plays` `{"releaseId": 12}` or `{"title": "Salt"}` | Log a play. An ambiguous title returns 409 with the matches and logs nothing. Add `"source": "nfcTag"` from an NFC automation: a repeat tap on the same record within five minutes returns the first play with `"alreadyLogged": true` instead of adding another. For a game, add `"minutes": 45` (1 to 1440); a title search looks through games when you send `"mediaType": "game"`. |
| `GET /api/v1/reminders` | Reminders that are due now; `?all=true` lists every open one |
| `POST /api/v1/reminders` `{"title": "Call the dentist"}` | Add a reminder for today. Optional `date` (`2026-12-31`), `time` (`09:30`), `repeat` (`daily`, `weekdays`, `weekly`, `monthly` or `yearly`) and `notes`. |
| `POST /api/v1/reminders/{id}/done` | Finish a reminder, or move a repeating one to its next time |
| `POST /api/v1/reminders/{id}/snooze?until=evening` | Snooze a reminder: `hour` (the default), `evening` or `tomorrow` |
| `POST /api/v1/wins` `{"title": "Shipped the restore fix"}` | Log a work win for today. Optional `impact`, `tag` and `date` (`2026-12-31`, not in the future). |
| `POST /api/v1/decisions` `{"title": "Move to the bigger VM"}` | Log a decision. Optional `why`, `expected` and `reviewInDays` (90 by default, 1 to 730). |
| `POST /api/v1/people/talked` `{"name": "Dana"}` | Mark that you talked to someone in People today. A first name works when it fits one person; if it fits more, you get 409 with the matches and nothing changes. |
| `POST /api/v1/tasks` `{"title": "Call the landlord"}` | Add a task to the Inbox, or to Today's list with `"today": true`. Optional `due` (`2026-12-31`), `minutes` (1 to 1440), `notes` and `link` (an `http(s)` address, for the Share Sheet). |
| `POST /api/v1/habits/done` `{"name": "Gym"}` | Mark a habit done for today. The start of a name works when it fits one habit; if it fits more, you get 409 and nothing changes. Sending it twice leaves it done. Optional `date` (up to 7 days back). |
| `GET /api/v1/today` | What Today's Also today card shows: `summary` (one sentence for Siri) and `lines` (`title`, `detail`). |
| `POST /api/v1/health` `{"sleepText": "start\|end\|stage…", "exerciseMinutes": 35}` | Apple Health for today's check-in: last night's sleep (noon to noon, overlaps counted once) and today's exercise minutes, plus optional `restingHeartRate` and `hrv`. LifeHub works out sleep quality from the stages and estimates energy from the heart readings. Numbers you set are kept. Optional `date` (up to 7 days back), or `sleepHours` already summed. See [`docs/apple-health.md`](docs/apple-health.md). |

Step-by-step Shortcuts for the last four calls are in [`docs/shortcuts.md`](docs/shortcuts.md).

NFC stickers can also work without a token: **MediaVault → a record → NFC tag** (or `/media/tags`) gives a link for a sticker by the turntable and one per record, and links for stickers that open a collection (vinyl, CDs, movies, games, books and more) with one tap. See [`docs/nfc-tags.md`](docs/nfc-tags.md).

MediaVault → **Price watch** (`/media/price-watch`) alerts you when a wishlist record, a LEGO set or a Steam or console game drops to the most you'd pay, checking Discogs, IsThereAnyDeal and eBay every 6 hours. It never buys anything. See [`docs/price-watch.md`](docs/price-watch.md).
