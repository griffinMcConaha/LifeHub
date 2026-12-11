# External API fixtures

- `mb-*.json`: real MusicBrainz responses, recorded 2026-12-09 (public data; CC0).
- `discogs-*.json`: **hand-written** to the shapes in the Discogs API documentation with
  fictional data. Discogs needs a personal token for every call, and none was available
  where these were written. Replace them with recorded responses when one is.

`spotify-*.json` and `steam-owned-games.json` are hand-written to the documented response shapes
with fictional data (decision 041); no account was available while building. Replace them with
recorded responses (personal details removed) once there is.
