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
