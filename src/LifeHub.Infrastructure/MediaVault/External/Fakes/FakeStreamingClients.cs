using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Streaming;

namespace LifeHub.Infrastructure.MediaVault.External.Fakes;

/// <summary>
/// Offline Spotify for the demo and development (decision 041). Listening is generated from
/// fixed times relative to the clock, so repeated syncs report the same plays and nothing doubles.
/// Albums are the fictional sample catalog: some on the demo shelf, some only findable in Add.
/// </summary>
public sealed class FakeSpotifyClient(TimeProvider clock) : ISpotifyClient
{
    public const string FakeCode = "sample-code";

    private static readonly (string Id, string Album, string Artist, int Tracks)[] Albums =
    [
        ("blue", "Blue Hours", "Ada Brightwater Quartet", 8),
        ("salt", "Salt & Static (Deluxe Edition)", "Mira Okafor", 12),
        ("kettle", "Kettle Pond", "Juniper Vale", 9),
        ("second", "Second Kettle - 2024 Remaster", "Juniper Vale", 10),
        ("harbour", "Harbour Lights", "The Lantern Choir", 11),
        ("orbit", "Satellite Hymns", "Low Orbit", 10),
        // In the sample catalog but neither owned nor wishlisted: the demo's "what to buy next".
        ("monsoon", "Monsoon Letters", "Saffron Tide", 12),
    ];

    // Per day (counting back from today): which album, from what UTC hour, how many tracks.
    private static readonly (int DaysAgo, string Album, int Hour, int Tracks)[] Sittings =
    [
        (0, "blue", 7, 6), (0, "kettle", 12, 5),
        (1, "salt", 18, 7), (1, "kettle", 21, 6), (1, "orbit", 9, 1),
        (2, "second", 20, 5), (2, "harbour", 8, 2),
        (3, "kettle", 19, 9), (3, "monsoon", 9, 6), (4, "blue", 20, 4), (5, "second", 21, 6),
    ];

    public bool IsConfigured => true;

    public Uri AuthorizeUrl(string state, Uri redirectUri)
    {
        ArgumentNullException.ThrowIfNull(redirectUri);
        // No Spotify to visit: go straight back, as if the owner had approved.
        return new Uri($"{redirectUri}?code={FakeCode}&state={Uri.EscapeDataString(state)}");
    }

    public Task<SpotifyTokens> ExchangeCodeAsync(string code, Uri redirectUri, CancellationToken cancellationToken) =>
        code == FakeCode
            ? Task.FromResult(new SpotifyTokens("sample-access", "sample-refresh", clock.GetUtcNow().UtcDateTime.AddHours(1)))
            : throw new SpotifyApiException(System.Net.HttpStatusCode.BadRequest, "Spotify refused the sign-in (400).");

    public Task<SpotifyTokens> RefreshAsync(string refreshToken, CancellationToken cancellationToken) =>
        Task.FromResult(new SpotifyTokens("sample-access", refreshToken, clock.GetUtcNow().UtcDateTime.AddHours(1)));

    public Task<string?> DisplayNameAsync(string accessToken, CancellationToken cancellationToken) => Task.FromResult<string?>("Sample listener");

    public Task<IReadOnlyList<SpotifyPlayedTrack>> RecentlyPlayedAsync(string accessToken, DateTime? afterUtc, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var list = new List<SpotifyPlayedTrack>();
        foreach (var (daysAgo, albumId, hour, tracks) in Sittings)
        {
            var album = Albums.Single(a => a.Id == albumId);
            var start = now.Date.AddDays(-daysAgo).AddHours(hour);
            for (var i = 1; i <= tracks; i++)
            {
                var at = start.AddMinutes(4 * i);
                if (at > now || (afterUtc is { } after && at <= after)) continue;
                list.Add(new SpotifyPlayedTrack(at, $"fake-{albumId}-{i}", $"{StripEdition(album.Album)}, part {i}", 240_000, "fake-" + albumId, album.Album, album.Tracks, album.Artist));
            }
        }
        // Spotify only remembers the last 50.
        return Task.FromResult<IReadOnlyList<SpotifyPlayedTrack>>([.. list.OrderByDescending(t => t.PlayedAtUtc).Take(50)]);
    }

    public Task<IReadOnlyList<SpotifyTopEntry>> TopAsync(string accessToken, SpotifyTopKind kind, SpotifyTimeRange range, CancellationToken cancellationToken)
    {
        IReadOnlyList<SpotifyTopEntry> list = kind == SpotifyTopKind.Artist
            ? Rotate(["Juniper Vale|folk,pastoral folk", "Ada Brightwater Quartet|jazz,chamber jazz", "Mira Okafor|art pop,electronic", "The Lantern Choir|chamber pop", "Low Orbit|shoegaze,dream pop"], range)
                .Select((a, i) => new SpotifyTopEntry(i + 1, "fake-artist-" + i, a.Split('|')[0], null, null, a.Split('|')[1].Split(',')))
                .ToList()
            : Rotate(["Reedbed|Kettle Pond|Juniper Vale", "Night Window|Blue Hours|Ada Brightwater Quartet", "Lowland Drift|Second Kettle - 2024 Remaster|Juniper Vale",
                      "Copper Sky|Salt & Static (Deluxe Edition)|Mira Okafor", "Tide Table|Harbour Lights|The Lantern Choir", "Signal Fires|Satellite Hymns|Low Orbit", "Paper Lanterns|Monsoon Letters|Saffron Tide"], range)
                .Select((t, i) => { var p = t.Split('|'); return new SpotifyTopEntry(i + 1, "fake-track-" + p[0], p[0], p[2], p[1], []); })
                .ToList();
        return Task.FromResult(list);
    }

    public Task<IReadOnlyList<SpotifySavedAlbumEntry>> SavedAlbumsAsync(string accessToken, int max, CancellationToken cancellationToken)
    {
        var today = clock.GetUtcNow().UtcDateTime.Date;
        IReadOnlyList<SpotifySavedAlbumEntry> list =
        [
            new("fake-kettle", "Kettle Pond", "Juniper Vale", 1971, 9, today.AddDays(-12)),
            new("fake-second", "Second Kettle - 2024 Remaster", "Juniper Vale", 1973, 10, today.AddDays(-40)),
            new("fake-monsoon", "Monsoon Letters", "Saffron Tide", 2019, 12, today.AddDays(-5)),
            new("fake-salt", "Salt & Static (Deluxe Edition)", "Mira Okafor", 2016, 12, today.AddDays(-200)),
        ];
        return Task.FromResult<IReadOnlyList<SpotifySavedAlbumEntry>>([.. list.Take(max)]);
    }

    private static IEnumerable<string> Rotate(string[] items, SpotifyTimeRange range) =>
        items.Skip((int)range).Concat(items.Take((int)range));

    private static string StripEdition(string album) => Core.MediaVault.Services.StreamingMatch.CleanTitle(album);
}

/// <summary>Offline Steam: a few fictional games whose totals grow a fixed amount each day.</summary>
public sealed class FakeSteamClient(TimeProvider clock) : ISteamClient
{
    private static readonly DateTime Epoch = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

    // Minutes per weekday, Monday first.
    private static readonly (int AppId, string Name, int Base, int[] Week)[] Games =
    [
        (900001, "Starfall Tactics", 1260, [0, 45, 0, 30, 0, 120, 90]),
        (900002, "Lighthouse Keeper", 380, [20, 0, 25, 0, 35, 0, 0]),
        (900003, "Orchard Valley", 2400, [0, 0, 0, 0, 0, 60, 0]),
        (900004, "Paper Moons", 95, [0, 0, 0, 0, 0, 0, 0]),
    ];

    public bool IsConfigured => true;

    public Task<IReadOnlyList<SteamOwnedGame>> OwnedGamesAsync(CancellationToken cancellationToken) =>
        Task.FromResult(TotalsAt(clock.GetUtcNow().UtcDateTime));

    /// <summary>What Steam would have reported at a moment: lets the demo start with a month of days.</summary>
    public static IReadOnlyList<SteamOwnedGame> TotalsAt(DateTime now) =>
        Games.Select(g =>
        {
            var total = g.Base;
            DateTime? last = null;
            for (var day = Epoch; day <= now.Date; day = day.AddDays(1))
            {
                var minutes = g.Week[((int)day.DayOfWeek + 6) % 7];
                // Today counts only as far as the evening session has got.
                if (day == now.Date) minutes = (int)(minutes * Math.Clamp((now.Hour - 17) / 4.0, 0, 1));
                if (minutes > 0) { total += minutes; last = day.AddHours(21); }
            }
            return new SteamOwnedGame(g.AppId, g.Name, total, last);
        }).ToList();
}
