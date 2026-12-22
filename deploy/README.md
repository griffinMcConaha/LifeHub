# Deploying LifeHub

This guide puts LifeHub on a free Oracle Cloud ARM VM, reachable only over HTTPS and only
after sign-in. It costs nothing. Allow about an hour the first time.

The stack (`docker-compose.yml`):

| Service | What it does | Reachable from |
| --- | --- | --- |
| `caddy` | HTTPS with automatic Let's Encrypt certificates, security headers | The internet (80/443) |
| `app` | LifeHub | Caddy only |
| `db` | Postgres 17 | The app and the backup job only (no internet route) |
| `backup` | Nightly `pg_dump` + covers/photos archive, kept on the server and copied off it | — |

Nothing personal is in the image or the repo: your data lives in Docker volumes, your
secrets in `deploy/secrets/` and `deploy/.env` (both git-ignored).

## 1. A free VM

1. Create an Oracle Cloud account (a card is needed for identity checks; Always Free
   resources are never charged).
2. **Compute → Instances → Create instance.**
   - Image: **Ubuntu 24.04** (or Oracle Linux; commands below assume Ubuntu).
   - Shape: **VM.Standard.A1.Flex** (Ampere ARM). 1 OCPU and 6 GB is plenty for LifeHub
     alone. For the local models (Ask, the photo reader), take the whole free allowance:
     2 OCPUs and 12 GB. Oracle's free tier allows 2 OCPUs and 12 GB in total.
   - Boot volume: up to 200 GB is free in total; 50–100 GB leaves room for backups and models.
   - Add your SSH public key.
3. In the instance's **subnet → security list**, add ingress rules for TCP 80 and 443 from
   `0.0.0.0/0`. Leave 22 as it is. Nothing else.
4. On the VM, open the same ports in the host firewall (Oracle's Ubuntu images ship with
   iptables rules that block them). The new rules must go **above** the image's `REJECT`
   rule, whose position differs between images, so find it first:

   ```bash
   REJECT=$(sudo iptables -L INPUT -n --line-numbers | awk '$2 == "REJECT" {print $1; exit}')
   sudo iptables -I INPUT "$REJECT" -m state --state NEW -p tcp --dport 443 -j ACCEPT
   sudo iptables -I INPUT "$REJECT" -m state --state NEW -p tcp --dport 80 -j ACCEPT
   sudo netfilter-persistent save
   sudo iptables -L INPUT -n --line-numbers   # dpt:80 and dpt:443 must be listed before REJECT
   ```

   If 80 and 443 show up after `REJECT`, they never match: delete them with
   `sudo iptables -D INPUT <num>` and run the lines above again.

5. Install Docker:

   ```bash
   curl -fsSL https://get.docker.com | sudo sh
   sudo usermod -aG docker $USER   # then log out and back in
   ```

**Or let a script do 4 and 5 and more.** On a fresh Ubuntu 24.04 server,
`deploy/server-setup.sh` installs security updates and turns on automatic ones, installs
Docker from Docker's own repository with log rotation, opens 80/443 in the host firewall,
adds swap, and creates `deploy/.env` and `deploy/secrets/` with a new Postgres password and
an empty file for every optional secret. It's safe to run again and never starts LifeHub.

```bash
git clone https://github.com/griffinMcConaha/LifeHub.git lifehub
lifehub/deploy/server-setup.sh              # add --auto-update for nightly updates (section 4)
```

> **Idle free servers.** Oracle says it may reclaim an Always Free instance that stays idle
> for 7 days (CPU, network and, on Arm, memory all under 20%). A personal app is quiet most of
> the day, so keep the off-server backup copy (section 5) set up: it's what lets you rebuild
> on a new VM with `restore.sh`.

## 2. A domain name

**DuckDNS (simplest):** sign in at duckdns.org, create a subdomain such as
`my-lifehub.duckdns.org`, and set its IP to the VM's public IP. Caddy gets a certificate for
it on first start.

**Cloudflare Tunnel (alternative):** if you'd rather not open ports 80/443 at all, or the VM
has no public IP, run `cloudflared` instead of exposing Caddy. Create a tunnel in the
Cloudflare Zero Trust dashboard pointing your hostname at `http://caddy:80`, remove the
`ports:` block from the `caddy` service, add a `cloudflared` service with
`command: tunnel run` and the tunnel token as a Docker secret, and change the Caddyfile's
site address to `http://{$LIFEHUB_DOMAIN}` (Cloudflare terminates HTTPS). This needs a
domain on Cloudflare (free plan).

## 3. Configure

```bash
git clone https://github.com/griffinMcConaha/LifeHub.git lifehub
cd lifehub/deploy
cp .env.example .env            # then edit it
mkdir -p secrets && chmod 700 secrets
openssl rand -base64 32 | tr -d '/+=' > secrets/postgres_password
printf '%s' 'YOUR_DISCOGS_TOKEN' > secrets/discogs_token   # or leave the file empty
touch secrets/finance_key                                     # filled in below, or left empty
touch secrets/ntfy_token secrets/smtp_password                # reminders by push or email, or left empty
touch secrets/tmdb_token                                      # film and TV lookups, or left empty
touch secrets/spotify_client_secret secrets/steam_api_key     # Spotify / Steam sync, or left empty
touch secrets/itad_api_key secrets/ebay_client_secret         # price watch (docs/price-watch.md), or left empty
chmod 600 secrets/*
```

- The Discogs token is a free personal access token (Discogs → Settings → Developers). It
  stays on the server as a Docker secret and is never sent to the browser. Without one, the
  Discogs features are hidden with a note.
- `MUSICBRAINZ_CONTACT` is sent in the User-Agent, as MusicBrainz asks of API clients. Open
  Library (book lookups by ISBN or title, no key) receives it too.
- Films and TV are looked up on TMDB. Create a free account at themoviedb.org, then Settings →
  API, and put the "API Read Access Token" in `secrets/tmdb_token`. Without it, film and TV
  search is off with a note. This product uses the TMDB API but is not endorsed or certified by TMDB.

### Connect your budget sheet (optional, free)

Finance reads your Google Sheets budget, which stays the master copy: you keep using it as
before, and LifeHub shows it in its own views. LifeHub signs in as a Google *service account*,
a robot account that can open only the sheets you share with it. No billing account is needed.

1. In the [Google Cloud console](https://console.cloud.google.com/), create a project (any name).
2. **APIs & Services → Library**: enable the **Google Sheets API**.
3. **IAM & Admin → Service accounts → Create service account**. No roles are needed.
4. Open it, **Keys → Add key → Create new key → JSON**. A `.json` file downloads.
5. Copy that file to the server as `deploy/secrets/finance_key` (`chmod 600`), then delete
   the download.
6. In Google Sheets, **Share** the budget with the service account's email
   (`…@….iam.gserviceaccount.com`) as **Editor**. Viewer is enough if you set
   `FINANCE_ALLOW_WRITES=false`.
7. Put the sheet id from its URL in `FINANCE_SPREADSHEET_ID` in `.env`, and set `TZ` to your
   time zone (for example `America/New_York`) so "due today" means your today.

After `docker compose up -d`, Settings → Budget sheet shows the email it signs in as and whether
the last read worked. The tabs are found by name (Transactions, Accounts & Goals, Recurring
Bills, Net Worth History, Review Inbox, Categorization Rules) and their tables by their header
rows, so adding rows or moving a table on a tab is fine. LifeHub writes only three kinds of
cell, and only when you press Confirm: a transaction's Category and Need / Want, and a bill's
Paid box. It refuses if the row moved since you looked or the cell holds a formula.

### Fill the budget in from your mail (optional, free)

LifeHub can read receipts, refunds, card payments, Venmo, bills and pay statements from your
Gmail every 2 hours and add the charges to the Transactions tab by itself (decision 080). Rows go
under the last one with Cleared? unticked, Source "Email • LifeHub • date" and a short tag in the
notes, so they're easy to find, match to a statement or delete. Bills and pay statements are
shown on the Finance page only. Mail is read on your server, read-only, and never stored.

1. Turn on [2-Step Verification](https://myaccount.google.com/signinoptions/two-step-verification)
   for the Google account, if it isn't already.
2. Make an [app password](https://myaccount.google.com/apppasswords) named "LifeHub". Google
   shows 16 letters once.
3. Put them in `deploy/secrets/mail_app_password` (`chmod 600`; spaces don't matter).
4. Set `MAIL_IMAP_USER` in `.env` to that Gmail address, then `docker compose up -d`.

The Finance page's "From your mail" card shows each check and has **Check now**. To see what it
would add without writing, set `FINANCE_MAIL_ADD_TO_SHEET=false`. To stop, empty the secret file
and revoke the app password in your Google account.

### Import your Command Center (optional, one time)

LifeOS keeps its own data. To start from your Airtable Personal Command Center, use its Google
Sheets backup (one "PCC - …" tab per table):

1. Set up the service account as in the section above (the Finance key is reused).
2. **Share** the backup sheet with the service account's email as **Viewer**.
3. Put the sheet id in `LIFEOS_IMPORT_SPREADSHEET_ID` in `.env` and restart the app.
4. **Settings → Daily plan → Preview import** shows what would be added and which rows would be
   left out. Nothing is written until you press **Import**. Running it again adds only rows
   that are new since last time, and never changes the sheet.

### Spotify and Steam (optional, free)

LifeHub can read what you stream and play and show it beside the shelf (**MediaVault → Spotify &
Steam**). Albums you play through on Spotify, and Steam days of 15 minutes or more, count as plays
of records and games you own.

- **Spotify.** At developer.spotify.com, create an app (Web API). Add the redirect URI
  `https://<LIFEHUB_DOMAIN>/settings/spotify/callback`, put its client id in `SPOTIFY_CLIENT_ID`
  and its client secret in `secrets/spotify_client_secret`. Then **Settings → Spotify & Steam →
  Connect Spotify**. Since February 2026 the app owner needs Spotify Premium, and a development-mode
  app allows at most five users (add yourself under User Management).
- **Steam.** Get a Web API key at steamcommunity.com/dev/apikey and put it in
  `secrets/steam_api_key`. Set `STEAM_ID` to your 17-digit SteamID64, and make *Game details*
  public in your Steam privacy settings. Steam only reports lifetime totals, so daily time starts
  counting from the first sync.

### Reminders on your phone or by email (optional, free)

Reminders always show in LifeHub. To also get each one when it goes off (all-day ones at 8:00):

- **Push with ntfy.** Install the free ntfy app and subscribe to a topic. Either run your own
  ntfy server, or use `https://ntfy.sh` with a long, random topic name (anyone who knows a topic on
  the public server can read it; reminder titles are sent there). Set `NTFY_URL` and `NTFY_TOPIC`
  in `.env`. For a protected topic, put its access token in `secrets/ntfy_token`.
- **Email.** Any SMTP account works. For Gmail, turn on 2-Step Verification, create an *app
  password*, and use `SMTP_HOST=smtp.gmail.com`, your address as `SMTP_USERNAME` and
  `REMINDER_EMAIL_FROM`, and the app password in `secrets/smtp_password`.
- **iPhone Shortcuts.** Create a token in Settings → iPhone Shortcuts. A Shortcut can then
  `GET /api/v1/reminders` (what's due), `POST /api/v1/reminders` with
  `{"title": "…", "date": "2026-12-31", "time": "09:30", "repeat": "weekly"}`, and
  `POST /api/v1/reminders/{id}/done` or `/snooze?until=hour|evening|tomorrow`.

Settings → Reminders & digest shows which channels are on and has a **Send a test** button for each.

Once a channel works, **Settings › Reminders & digest** can also send a short look at the week ahead (off by default; bill amounts left out).

### Ask with a local model (optional, free)

Insights → Ask answers questions about your own data ("how much did I spend on groceries last
month?", "remind me to call the dentist tomorrow at 9"). It works out of the box with built-in
rules. A small local model understands more ways of asking. It runs in a container on this
server, so nothing goes to a hosted AI. The same model reads record photos (next section), so
one model stays loaded for both:

```bash
echo COMPOSE_PROFILES=ask >> .env      # starts the model service with everything else
docker compose up -d
docker compose exec ollama ollama pull qwen3.5:4b
```

Then set `ASK_OLLAMA_URL=http://ollama:11434` in `.env` and run `docker compose up -d` again.
The model (`OLLAMA_MODEL`, Qwen3.5 4B) needs about 3.4 GB of memory and stays loaded
(`OLLAMA_KEEP_ALIVE=-1`), so questions don't wait for it to load; on a small server, leave it off,
or set `OLLAMA_MODEL=qwen3.5:2b` for one half the size. The model only decides
which question you asked. LifeHub looks the numbers up itself, so the model can't get a figure
wrong, and anything it drafts waits for you to press Save. If it's slow (over 30 s) or unsure,
the built-in rules answer instead.

### Reading record photos with a local model (optional, free)

MediaVault › Add › **From a photo** reads a record's barcode on your phone, with no setup. For
records without a barcode (most from before the late 1980s), a small vision model on this server
reads the label, the catalog number and the runout text, and LifeHub searches with what it read.
It uses the same Ollama container and the same model as Ask:

```bash
echo COMPOSE_PROFILES=ask >> .env      # if Ask hasn't already added it
docker compose up -d
docker compose exec ollama ollama pull qwen3.5:4b   # if Ask hasn't already pulled it
```

Then set `PHOTOS_OLLAMA_URL=http://ollama:11434` in `.env` and run `docker compose up -d` again.
Settings › Ask & photo reader says whether it's ready, and **Try a photo** times one photo.

- **Memory and speed.** `qwen3.5:4b` needs about 3.4 GB. On Oracle's free Arm VM, resize it to
  2 OCPUs and 12 GB first (the whole free allowance). Ollama keeps one model in memory at a time
  and is capped at `OLLAMA_MEMORY_LIMIT` (6 GB), so Postgres always has room. Ask and the photo
  reader share that one model; if `ASK_MODEL` or `PHOTOS_MODEL` gives one of them its own, they
  take turns and each load costs time. Expect tens of seconds per photo on 2 cores; past `PHOTOS_TIMEOUT_SECONDS` (120) the
  photo falls back to its barcode or to Match later, where it's read again in the background with
  `PHOTOS_BACKGROUND_TIMEOUT_SECONDS` (600) to finish.
- **What it may do.** The model only copies text off the photo, as JSON that LifeHub checks (a
  barcode must pass its check digit). It never picks a pressing: you do, as with every other way
  of adding. Photos and what was read are never logged or sent anywhere.
- **The Closet uses it too.** With the reader set up, Closet names clothes from their photos, one at a
  time in the background. While it works through a stack, Ask shares the model and may answer from its
  built-in rules. Closet photos stay on this server, and in your backups like every other photo.
- **On a PC at home instead.** Run Ollama there, reach it over a private link (Tailscale or
  WireGuard), and set `PHOTOS_OLLAMA_URL` to its address. Don't expose Ollama to the internet.

### Moving from two models to one

Before December 2026 Ask used `llama3.2:3b` and the photo reader `qwen3-vl:2b-instruct`, which
pushed each other out of memory. To move a server that was set up then:

```bash
docker compose pull ollama                          # Qwen3.5 needs a recent Ollama
docker compose up -d ollama
docker compose exec ollama ollama pull qwen3.5:4b
```

In `.env`, delete the `ASK_MODEL` and `PHOTOS_MODEL` lines (or they keep the old models), add
`OLLAMA_MODEL=qwen3.5:4b`, change `OLLAMA_KEEP_ALIVE` to `-1`, then `docker compose up -d`.
Settings › Ask & photo reader should show `qwen3.5:4b` ready for both; **Try a question** and
**Try a photo** time each one.

To go back, put `ASK_MODEL=llama3.2:3b` and `PHOTOS_MODEL=qwen3-vl:2b-instruct` back in `.env`,
set `OLLAMA_KEEP_ALIVE=10m` and run `docker compose up -d`. The old models stay pulled until
`docker compose exec ollama ollama rm <model>`.

### Your calendar on your phone (optional, free)

Settings › Calendar makes a private link that any calendar app can subscribe to. It shows tasks due, plans, bills, goal deadlines, reminders and your schedule, updated about every hour. It is read-only, and it leaves out bill amounts and notes.

- **iPhone:** open Settings › Calendar on the phone and choose **Subscribe on this device**, or in the Calendar app choose Add Calendar › Add Subscription Calendar and paste the link.
- **Google Calendar:** on a computer, Other calendars › From URL, and paste the link. Google fetches the feed from its own servers, so it sees what's in it, and it may take several hours to refresh.

Anyone with the link can read the feed, so treat it like a password. If it leaks, turn it off in Settings and make a new one.

### Write to Google Calendar (optional, free)

Instead of (or as well as) the feed, LifeHub can write its calendar into Google Calendar as real
events, within a minute of adding a block and every 15 minutes otherwise. It uses the service
account from *Connect your budget sheet*.

1. In Google Calendar on a computer, create a new calendar named **LifeHub** (Other calendars ›
   + › Create new calendar). A calendar of its own keeps LifeHub's events together, so you can
   hide or color them in one go.
2. In that calendar's **Settings and sharing › Share with specific people**, add the service
   account's email (Settings › Calendar shows it) with **Make changes to events**.
3. Copy the **Calendar ID** from *Integrate calendar* into `GOOGLE_CALENDAR_ID` in `.env`, and
   restart the app.
4. Settings › Calendar shows the last sync, and **Sync now** writes at once.

LifeHub only changes or deletes events it wrote itself (they carry a private marker), so
anything else in that calendar is left alone. Edit items in LifeHub: changes made to its events
in Google are written over at the next sync. Bill amounts and notes are left out, as in the feed.

### Put LifeHub on your home screen (optional)

On iPhone, open your LifeHub address in Safari, tap Share, then **Add to Home Screen**. On Android or a computer, use Chrome's or Edge's **Install** option. LifeHub then opens in its own window. On Android, a long press on the icon offers Ask, Reminders, Calendar and Log a play (iPhone doesn't support these shortcuts for home-screen apps). Nothing is stored on the device for offline use, so it needs a connection, just like the website.

## 4. Start

LifeHub can run the images CI publishes, or build them on the server. Building .NET on two
Arm cores takes a while and most of the memory, so the published images are the better
choice. CI publishes them after every push to `main` that passes all four checks, for amd64
and arm64, tagged `main` and `sha-<commit>`.

**Published images (recommended).** Once, on GitHub: open the repository's **Packages**
(`lifehub` and `lifehub-backup`), then **Package settings → Change visibility → Public**, so
the server can pull without a password. (Or keep them private and run `docker login ghcr.io`
on the server with a token that can only read packages.) Then in `deploy/.env`:

```bash
LIFEHUB_IMAGE=ghcr.io/griffinmcconaha/lifehub:main
BACKUP_IMAGE=ghcr.io/griffinmcconaha/lifehub-backup:main
```

**Or build on the server:** leave both empty.

Either way, start it with:

```bash
deploy/update.sh
docker compose logs app | grep -A1 "first-run setup"
```

Open `https://<your domain>/setup`, enter the setup code from the log, and create your
account. The setup page disappears once the account exists.

If `up` says a secret file doesn't exist (for example `secrets/finance_key` after Finance
arrived), create it empty with `touch secrets/<name> && chmod 600 secrets/<name>` and run it
again. An empty secret leaves that feature off.

### Updates

`deploy/update.sh` updates safely. It pulls the newest images (or, with nothing set, builds
this checkout: `git pull` first), and stops if nothing changed. Otherwise it takes a backup,
restarts on the new images (migrations run on start) and waits for the app's health check. If
the app doesn't come up healthy, it puts the previous images back and prints the
`restore.sh` command for the backup it just took, needed only if a migration had already run.

To run it nightly at 04:30 in your `TZ`, after the 02:00 backup, run
`deploy/server-setup.sh --auto-update` (or run it again with the flag later). Check it with
`systemctl list-timers lifehub-update` and `journalctl -u lifehub-update`. To pin a version,
put a `sha-<commit>` tag in place of `main`; to go back, put the older tag and run `update.sh`.

The same run brings Caddy 2 and Postgres 17 up to their newest minor releases, and Ollama to its
newest release.

Once it's running, [docs/phone-check.md](../docs/phone-check.md) walks through checking the home-screen app, the calendar feed, reminders and the digest on a real phone.

## 5. Backups

The `backup` service runs at `BACKUP_TIME` (default 02:00, in `TZ`) and whenever you press
**Back up now** in Settings. Each run writes `deploy/backups/<date_time>/` with:

- `db.dump`: the whole database (`pg_dump` custom format)
- `data.tar.gz`: covers, photos and the keys that keep you signed in
- `SHA256SUMS`

The newest `BACKUP_KEEP` (default 14) stay on the server. Each run is recorded and shown in
Settings → Backups, marked Overdue if the last success is more than 36 hours old and red if the last run failed.

### Off-server copy (strongly recommended)

A backup on the same disk doesn't survive losing the VM. The job uses
[rclone](https://rclone.org), so any free storage works. Two good options:

- **Oracle Object Storage** (20 GB free; same account, different service). Create a bucket
  `lifehub-backups`, then **Profile → Customer secret keys → Generate**. The endpoint is
  `https://<namespace>.compat.objectstorage.<region>.oraclecloud.com`.
- **Backblaze B2** (10 GB free; a different company, so it survives losing the Oracle
  account). Create a private bucket and an application key limited to it.

Write `deploy/rclone/rclone.conf`. Wrap the bucket in a `crypt` remote so the copy is
encrypted before it leaves the server:

```ini
[oracle]
type = s3
provider = Other
endpoint = https://<namespace>.compat.objectstorage.<region>.oraclecloud.com
region = <region>
access_key_id = <key>
secret_access_key = <secret>

[offsite]
type = crypt
remote = oracle:lifehub-backups
password = <run: docker compose run --rm --entrypoint rclone backup obscure 'a long passphrase'>
```

Then set `RCLONE_REMOTE=offsite:` in `.env`, `chmod 600 rclone/rclone.conf`, and
`docker compose up -d backup`. Keep the passphrase somewhere other than the server (a password
manager): without it the off-server copy can't be read. Set a retention rule on the bucket
(for example, delete after 60 days).

### Restoring

```bash
deploy/restore.sh latest          # or a date: deploy/restore.sh 2026-12-09
```

It stops the app, checks the checksums, restores the database and the covers/photos volume,
and starts the app again. On a **new** VM: do steps 1–3 with the same `.env`,
`rclone.conf` and passphrase, then run `restore.sh`. If the backup isn't on the machine,
it's fetched from the off-server copy. You'll need a new Postgres password file; that's fine,
since the restore doesn't depend on the old one.

CI runs `deploy/test-restore.sh` on every push: it starts a throwaway stack, takes a backup
through the same trigger the Settings button uses, deletes the database schema and every
file, restores, and checks that records and file hashes match. Practise a real restore on
a spare VM once in a while anyway.

## 6. Demo mode

`LIFEHUB_DEMO=true` runs a public demo: fictional sample data, offline fake clients, the
Shortcuts API off, a banner that says so, and a nightly reset. Never point a demo at your
real database.

## Security notes

- Everything requires sign-in; there is one account, and it is never locked. Five wrong
  passwords in 15 minutes pause sign-in from that address, and devices you've signed in on
  before are never paused (decision 067). Sign-in and setup also accept at most 10 attempts a
  minute per address, and the Shortcuts API 120 calls a minute.
- Settings → Account changes the password and signs out every device within a minute.
- The app believes X-Forwarded-* headers only from private networks, where Caddy reaches it.
- Only Caddy publishes ports. Postgres has no route to the internet.
- Caddy sends HSTS, a strict Content-Security-Policy and other headers (see `Caddyfile`).
- iPhone Shortcuts use revocable tokens (Settings → iPhone Shortcuts), never your password.
