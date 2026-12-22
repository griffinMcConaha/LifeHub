# Development notes

## Migrations

Every model change needs a migration for **both** providers:

```bash
dotnet tool restore
cd src/LifeHub.Infrastructure
dotnet ef migrations add <Name> --context SqliteLifeHubDbContext   --output-dir Data/Migrations/Sqlite
dotnet ef migrations add <Name> --context PostgresLifeHubDbContext --output-dir Data/Migrations/Postgres
```

The app applies pending migrations at startup. CI fails if either set is behind the model.

## Fake vs real metadata clients

`LifeHub:ExternalClients` is `Fake` by default: MusicBrainz, the Cover Art Archive and Discogs are
replaced by fixture-backed fakes (`Infrastructure/MediaVault/External/Fakes`). Set it to `Real` to
call the APIs. Demo mode always uses fakes.

## Visual checks

Purely visual interactions (card flip, spinning record, filter transitions) live in
`wwwroot/js/mediavault.js` and CSS; they never round-trip to the server. Check them with
`prefers-reduced-motion: reduce` too: every animation must have a still alternative.

## Shared helpers

Look here before writing a small helper in a page or service:

- `Core/Common/Phrases`: "3 tasks", "twice", "a, b and c", "21st".
- `Core/Common/Dollars`: "$1,234.50" and "$1,235". Finance pages use `Web/Finance/Cash`, which adds signed amounts and dates.
- `Core/Common/Clocks`: a time of day (decision 068). `LocalTime`: a stored UTC time on the owner's clock, and back.
- `Core/Common/TypedText`: trims what someone typed, or cuts it to its column.
- `Infrastructure/Insights/Ask/OllamaRequest`: anything sent to the local model.
- `Web/MediaVault/PhotoUpload`: a photo picked on a page.

The Shortcuts API is one partial class, `Web/Startup/ApiEndpoints`, with a file per area.
