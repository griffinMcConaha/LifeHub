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
Lockout: 5 failed attempts → 15 minutes. Passwords: minimum 12 characters, no composition rules.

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

## 006 · Calendar and Insights are placeholders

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
