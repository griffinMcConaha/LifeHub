using System.Globalization;
using System.Net;
using System.Text;
using LifeHub.Core.Common;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Core.MediaVault.Storage;

namespace LifeHub.Infrastructure.MediaVault.External.Fakes;

/// <summary>Shared search over the fixture catalog, with a little latency so skeletons are visible.</summary>
internal static class FixtureSearch
{
    public static IEnumerable<FixturePressing> Find(LookupQuery query) => query.Kind switch
    {
        LookupKind.Barcode => FixtureCatalog.Pressings.Where(p => p.Barcode == new string(query.Value.Where(char.IsDigit).ToArray())),
        LookupKind.CatalogNumber => FixtureCatalog.Pressings.Where(p => RunoutMatcher.Normalize(p.CatalogNumber) == RunoutMatcher.Normalize(query.Value)
                                                                         || RunoutMatcher.Normalize(p.CatalogNumber).StartsWith(RunoutMatcher.Normalize(query.Value), StringComparison.Ordinal)),
        _ => TextSearch(query.Value),
    };

    private static IEnumerable<FixturePressing> TextSearch(string text)
    {
        var tokens = TextNormalizer.Fold(text).Split([' ', '–', '—', '-'], StringSplitOptions.RemoveEmptyEntries)
            .Select(TextNormalizer.LooseKey).Where(t => t.Length > 0 && t != "THE").ToList(); // LooseKey drops a leading "The" from the haystack
        if (tokens.Count == 0) return [];
        return FixtureCatalog.Pressings.Where(p =>
        {
            var hay = TextNormalizer.LooseKey($"{p.Artist} {p.Title} {p.Label}");
            return tokens.All(t => hay.Contains(t, StringComparison.Ordinal));
        });
    }
}

public sealed class FakeMusicBrainzClient(TimeSpan? latency = null) : IMusicBrainzClient
{
    private readonly TimeSpan _latency = latency ?? TimeSpan.FromMilliseconds(450);

    public LookupSource Source => LookupSource.MusicBrainz;
    public bool IsAvailable => true;

    public async Task<IReadOnlyList<ReleaseCandidate>> SearchAsync(LookupQuery query, CancellationToken cancellationToken)
    {
        await Task.Delay(_latency, cancellationToken);
        return FixtureSearch.Find(query).Where(p => p.MusicBrainzId is not null)
            .Select(p => FixtureCatalog.Candidate(p, LookupSource.MusicBrainz)).ToList();
    }

    public async Task<ReleaseDetails?> GetDetailsAsync(string sourceId, CancellationToken cancellationToken)
    {
        await Task.Delay(_latency / 2, cancellationToken);
        return Guid.TryParse(sourceId, out var id) && FixtureCatalog.ByMusicBrainzId(id) is { } p
            ? FixtureCatalog.Details(p, LookupSource.MusicBrainz)
            : null;
    }

    /// <summary>
    /// Fictional albums that exist only in the fake discography (no pressing in the catalog), so
    /// the demo's "More from your artists" has something to show.
    /// </summary>
    private static readonly (string Artist, string Title, int Year)[] ExtraAlbums =
    [
        ("The Lantern Choir", "Low Tide Hymns", 1976),
        ("The Lantern Choir", "Winter Psalter", 1983),
        ("Mira Okafor", "Paper Satellites", 2019),
        ("Mira Okafor", "Night Bus Choir", 2024),
        ("Ada Brightwater Quartet", "Brightwater at the Crown", 1963),
        ("Juniper Vale", "Orchard Weather", 1975),
        ("Low Orbit", "Second Burn", 2021),
        ("The Night Ferries", "Harbour Lights Out", 1991),
    ];

    /// <summary>The fixture albums credited to the artist, one per album group, oldest first.</summary>
    public async Task<IReadOnlyList<ArtistAlbum>?> GetArtistAlbumsAsync(string artistName, Guid? artistId, CancellationToken cancellationToken)
    {
        await Task.Delay(_latency, cancellationToken);
        var albums = FixtureCatalog.Pressings
            .Where(p => p.MediaType == MediaType.Music && string.Equals(p.Artist, artistName, StringComparison.OrdinalIgnoreCase))
            .GroupBy(p => p.Master)
            .Select(g => g.OrderBy(p => p.Year).First())
            .Select(p => new ArtistAlbum(p.GroupId, p.Title, p.Year))
            .Concat(ExtraAlbums.Where(x => string.Equals(x.Artist, artistName, StringComparison.OrdinalIgnoreCase))
                .Select(x => new ArtistAlbum($"mb-group:fixture-{x.Title.ToLowerInvariant().Replace(' ', '-')}", x.Title, x.Year)))
            .OrderBy(a => a.Year).ThenBy(a => a.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return albums.Count == 0 ? null : albums;
    }
}

public sealed class FakeDiscogsClient(TimeSpan? latency = null) : IDiscogsClient
{
    private readonly TimeSpan _latency = latency ?? TimeSpan.FromMilliseconds(700);

    /// <summary>The demo Discogs collection: ten releases, some graded, one ungraded.</summary>
    private static readonly (string Key, string? Media, string? Sleeve)[] Collection =
    [
        ("harbour-us79", "Very Good Plus (VG+)", "Very Good (VG)"),
        ("satellite-cd", "Near Mint (NM or M-)", "Near Mint (NM or M-)"),
        ("rustbelt-lp", "Very Good Plus (VG+)", "Very Good Plus (VG+)"),
        ("monsoon-2lp", "Mint (M)", "Near Mint (NM or M-)"),
        ("papermoons-lp", "Very Good (VG)", "Good Plus (G+)"),
        ("thermal-cd", null, null),
        ("lateshift-lp", "Very Good Plus (VG+)", "Generic"),
        ("chambres-lp", "Very Good (VG)", "Very Good (VG)"),
        ("kettle-second", "Near Mint (NM or M-)", "Very Good Plus (VG+)"),
        ("bluehours-15", "Near Mint (NM or M-)", "Near Mint (NM or M-)"),
    ];

    private readonly HashSet<int> _addedToCollection = [];

    public LookupSource Source => LookupSource.Discogs;
    public bool IsAvailable => true;
    public bool HasToken => true;
    public string? ConfiguredUsername => "demo-collector";

    public async Task<IReadOnlyList<ReleaseCandidate>> SearchAsync(LookupQuery query, CancellationToken cancellationToken)
    {
        await Task.Delay(_latency, cancellationToken);
        return FixtureSearch.Find(query).Select(p => FixtureCatalog.Candidate(p, LookupSource.Discogs)).ToList();
    }

    public async Task<ReleaseDetails?> GetDetailsAsync(string sourceId, CancellationToken cancellationToken)
    {
        await Task.Delay(_latency / 2, cancellationToken);
        return int.TryParse(sourceId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && FixtureCatalog.ByDiscogsId(id) is { } p
            ? FixtureCatalog.Details(p, LookupSource.Discogs)
            : null;
    }

    public async Task<DiscogsCollectionPage> GetCollectionAsync(string username, int page, CancellationToken cancellationToken)
    {
        await Task.Delay(_latency, cancellationToken);
        var items = Collection.Select((c, i) =>
        {
            var p = FixtureCatalog.ByKey(c.Key)!;
            return new DiscogsCollectionItem(
                900_000 + i,
                FixtureCatalog.Candidate(p, LookupSource.Discogs),
                Grades.ParseDiscogsMedia(c.Media),
                Grades.ParseDiscogsSleeve(c.Sleeve),
                null,
                new DateTime(2024, 3, 1).AddDays(i * 17));
        }).ToList();
        return new DiscogsCollectionPage(items, 1, 1, items.Count);
    }

    public Task<IReadOnlyList<DiscogsPriceSuggestion>> GetPriceSuggestionsAsync(int releaseId, CancellationToken cancellationToken)
    {
        if (FixtureCatalog.ByDiscogsId(releaseId) is not { } p) return Task.FromResult<IReadOnlyList<DiscogsPriceSuggestion>>([]);
        IReadOnlyList<DiscogsPriceSuggestion> list = Grades.MediaScale
            .Select(g => new DiscogsPriceSuggestion(g, Math.Round(p.BasePrice * ConditionFactor(g), 2), "USD"))
            .ToList();
        return Task.FromResult(list);
    }

    public Task<DiscogsMarketStats?> GetMarketStatsAsync(int releaseId, CancellationToken cancellationToken) =>
        Task.FromResult(FixtureCatalog.ByDiscogsId(releaseId) is { } p
            ? new DiscogsMarketStats(Math.Round(p.BasePrice * 0.72m, 2), "USD", 4 + p.DiscogsId % 9)
            : null);

    /// <summary>Offline: nothing is sent; a stable fake instance id comes back.</summary>
    public Task<int?> AddToCollectionAsync(int releaseId, CancellationToken cancellationToken)
    {
        _addedToCollection.Add(releaseId);
        return Task.FromResult<int?>(90_000_000 + releaseId % 10_000_000);
    }

    internal static decimal ConditionFactor(MediaCondition g) => g switch
    {
        MediaCondition.Mint => 1.6m,
        MediaCondition.NearMint => 1.3m,
        MediaCondition.VeryGoodPlus => 1.0m,
        MediaCondition.VeryGood => 0.7m,
        MediaCondition.GoodPlus => 0.45m,
        MediaCondition.Good => 0.3m,
        MediaCondition.Fair => 0.2m,
        _ => 0.1m,
    };
}

/// <summary>
/// Draws fixture covers as SVG instead of downloading. Only answers for the fixture host, so
/// a real URL can never be "faked".
/// </summary>
public sealed class FixtureImageFetcher : IImageFetcher
{
    public Task<StoredImage?> FetchAsync(Uri url, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (url.Host != FixtureCatalog.CoverHost) return Task.FromResult<StoredImage?>(null);
        var file = Path.GetFileNameWithoutExtension(url.AbsolutePath);
        var key = file[..file.LastIndexOf('-')];
        var p = FixtureCatalog.ByKey(key);
        return Task.FromResult<StoredImage?>(p is null ? null : new StoredImage(Encoding.UTF8.GetBytes(Svg(p.Title, p.Artist, p.Palette.A, p.Palette.B, p.Master)), "image/svg+xml"));
    }

    /// <summary>A placeholder cover drawn at the item's own shape (square for music, portrait for games and books), so nothing is cropped.</summary>
    public static string Svg(string title, string artist, string a, string b, int seed, int width = 600, int height = 600)
    {
        var t = WebUtility.HtmlEncode(title);
        var ar = WebUtility.HtmlEncode(artist);
        var cx = 120 + seed % (width - 340);
        var cy = 140 + seed * 7 % Math.Max(60, height - 380);
        // Long titles shrink to fit the width instead of running off the edge.
        var titleSize = Math.Min(44, (width - 80) * 1.9 / Math.Max(1, title.Length));
        var artistSize = Math.Min(26, (width - 80) * 1.9 / Math.Max(1, artist.Length));
        var ts = titleSize.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        var asz = artistSize.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        return $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {width} {height}">
              <defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="{a}"/><stop offset="1" stop-color="#0B0D12"/></linearGradient></defs>
              <rect width="{width}" height="{height}" fill="url(#g)"/>
              <circle cx="{cx}" cy="{cy}" r="150" fill="{b}" opacity=".85"/>
              <circle cx="{cx + 60}" cy="{cy + 40}" r="70" fill="none" stroke="#F1F5FA" stroke-width="3" opacity=".6"/>
              <text x="40" y="{height - 100}" font-family="Atkinson Hyperlegible Next, sans-serif" font-size="{ts}" font-weight="800" fill="#F1F5FA">{t}</text>
              <text x="40" y="{height - 52}" font-family="Atkinson Hyperlegible Next, sans-serif" font-size="{asz}" font-weight="500" fill="#F1F5FA" opacity=".85">{ar}</text>
            </svg>
            """;
    }
}
