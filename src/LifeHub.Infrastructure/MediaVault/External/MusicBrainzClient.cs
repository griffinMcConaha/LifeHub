using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using Microsoft.Extensions.Caching.Memory;

namespace LifeHub.Infrastructure.MediaVault.External;

/// <summary>
/// MusicBrainz web service v2 (JSON), plus Cover Art Archive URLs for covers. No key needed;
/// one request a second and a User-Agent with a contact, as MusicBrainz asks.
/// </summary>
public sealed partial class MusicBrainzClient(HttpClient http, IMemoryCache cache) : IMusicBrainzClient
{
    public const string BaseUrl = "https://musicbrainz.org/ws/2/";
    private static readonly TimeSpan SearchCache = TimeSpan.FromHours(1);
    private static readonly TimeSpan DetailsCache = TimeSpan.FromHours(24);

    public LookupSource Source => LookupSource.MusicBrainz;
    public bool IsAvailable => true;

    public async Task<IReadOnlyList<ReleaseCandidate>> SearchAsync(LookupQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var lucene = query.Kind switch
        {
            LookupKind.Barcode => $"barcode:{Escape(query.Value)}",
            // Catalog numbers are written with and without spaces ("XLLP 324" / "XLLP324").
            LookupKind.CatalogNumber => $"catno:\"{Escape(query.Value)}\" OR catno:\"{Escape(query.Value.Replace(" ", "", StringComparison.Ordinal))}\"",
            _ => Escape(query.Value),
        };
        var url = $"release?query={Uri.EscapeDataString(lucene)}&limit=25&fmt=json";
        return await cache.GetOrCreateAsync("mb:search:" + url, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = SearchCache;
            using var doc = await GetJsonAsync(url, cancellationToken);
            if (doc is null || !doc.RootElement.TryGetProperty("releases", out var releases)) return (IReadOnlyList<ReleaseCandidate>)[];
            return releases.EnumerateArray().Select(ToCandidate).ToList();
        }) ?? [];
    }

    public async Task<ReleaseDetails?> GetDetailsAsync(string sourceId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(sourceId, out var mbid)) return null;
        var url = $"release/{mbid}?inc=artist-credits+labels+recordings+genres+url-rels+release-groups&fmt=json";
        return await cache.GetOrCreateAsync("mb:release:" + mbid, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = DetailsCache;
            using var doc = await GetJsonAsync(url, cancellationToken);
            return doc is null ? null : ToDetails(doc.RootElement);
        });
    }

    public async Task<IReadOnlyList<ArtistAlbum>?> GetArtistAlbumsAsync(string artistName, Guid? artistId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(artistName);
        var id = artistId ?? await FindArtistAsync(artistName, cancellationToken);
        if (id is null) return null;
        var url = $"release-group?artist={id}&type=album&limit=100&fmt=json";
        return await cache.GetOrCreateAsync("mb:albums:" + id, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = DetailsCache;
            using var doc = await GetJsonAsync(url, cancellationToken);
            if (doc is null || !doc.RootElement.TryGetProperty("release-groups", out var groups)) return (IReadOnlyList<ArtistAlbum>)[];
            return ToAlbums(groups);
        });
    }

    public async Task<Guid?> FindReleaseByDiscogsIdAsync(int discogsReleaseId, CancellationToken cancellationToken)
    {
        var resource = "https://www.discogs.com/release/" + discogsReleaseId.ToString(CultureInfo.InvariantCulture);
        var url = $"url?resource={Uri.EscapeDataString(resource)}&inc=release-rels&fmt=json";
        return await cache.GetOrCreateAsync("mb:discogs:" + discogsReleaseId.ToString(CultureInfo.InvariantCulture), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = DetailsCache;
            using var doc = await GetJsonAsync(url, cancellationToken);
            return doc is null ? null : LinkedRelease(doc.RootElement);
        });
    }

    /// <summary>The release a URL entity links to. Null when it links to none, or to more than one (no guessing).</summary>
    internal static Guid? LinkedRelease(JsonElement root)
    {
        if (!root.TryGetProperty("relations", out var rels)) return null;
        var ids = rels.EnumerateArray()
            .Where(r => r.TryGetProperty("release", out _))
            .Select(r => Guid.TryParse(Str(r.GetProperty("release"), "id"), out var g) ? g : (Guid?)null)
            .OfType<Guid>().Distinct().ToList();
        return ids.Count == 1 ? ids[0] : null;
    }

    private async Task<Guid?> FindArtistAsync(string name, CancellationToken ct)
    {
        var url = $"artist?query={Uri.EscapeDataString("artist:\"" + Escape(name) + "\"")}&limit=5&fmt=json";
        return await cache.GetOrCreateAsync("mb:artist:" + name.ToUpperInvariant(), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = DetailsCache;
            using var doc = await GetJsonAsync(url, ct);
            return doc is null ? null : PickArtist(doc.RootElement, name);
        });
    }

    /// <summary>Only an exact name match (ignoring case) that MusicBrainz scores 95 or more; a near miss is worse than nothing.</summary>
    internal static Guid? PickArtist(JsonElement root, string name)
    {
        if (!root.TryGetProperty("artists", out var artists)) return null;
        foreach (var a in artists.EnumerateArray())
        {
            var score = a.TryGetProperty("score", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt32() : 0;
            if (score >= 95 && string.Equals(Str(a, "name"), name, StringComparison.OrdinalIgnoreCase) && Guid.TryParse(Str(a, "id"), out var g)) return g;
        }
        return null;
    }

    internal static List<ArtistAlbum> ToAlbums(JsonElement groups) =>
        groups.EnumerateArray()
            .Where(g => Str(g, "primary-type") == "Album"
                && (!g.TryGetProperty("secondary-types", out var st) || st.ValueKind != JsonValueKind.Array || st.GetArrayLength() == 0))
            .Select(g => new ArtistAlbum($"mb-group:{Str(g, "id")}", Str(g, "title") ?? "(untitled)", Year(Str(g, "first-release-date"))))
            .OrderBy(a => a.Year ?? int.MaxValue).ThenBy(a => a.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private async Task<JsonDocument?> GetJsonAsync(string url, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, ct);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest) return null;
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    internal static ReleaseCandidate ToCandidate(JsonElement r)
    {
        var id = r.GetProperty("id").GetString()!;
        var label = FirstLabel(r);
        var media = r.TryGetProperty("media", out var m) ? m.EnumerateArray().ToList() : [];
        var formats = media.Select(x => Str(x, "format")).Where(f => f is not null).Select(f => f!).ToList();
        var group = r.TryGetProperty("release-group", out var rg) ? Str(rg, "id") : null;
        return new ReleaseCandidate
        {
            Source = LookupSource.MusicBrainz,
            SourceId = id,
            Title = Str(r, "title") ?? "(untitled)",
            ArtistDisplay = ArtistCredit(r),
            LabelName = label.Name,
            CatalogNumber = label.CatalogNumber,
            FormatDisplay = FormatLine(formats),
            Format = FormatOf(formats),
            Country = Str(r, "country"),
            Year = Year(Str(r, "date")),
            Barcode = NullIfEmpty(Str(r, "barcode")),
            GroupId = group is null ? null : $"mb-group:{group}",
            MediumCount = media.Count == 0 ? null : media.Count,
        };
    }

    internal static ReleaseDetails ToDetails(JsonElement r)
    {
        var summary = ToCandidate(r);
        var artists = r.TryGetProperty("artist-credit", out var ac)
            ? ac.EnumerateArray().Select(c =>
              {
                  var a = c.GetProperty("artist");
                  return new ArtistCredit(Str(c, "name") ?? Str(a, "name") ?? "", Str(a, "sort-name"), Guid.TryParse(Str(a, "id"), out var g) ? g : null, null);
              }).ToList()
            : [];

        var media = r.TryGetProperty("media", out var m)
            ? m.EnumerateArray().Select(x => new MediumInfo(
                x.TryGetProperty("position", out var p) ? p.GetInt32() : 1,
                Str(x, "format") ?? "",
                x.TryGetProperty("tracks", out var tracks)
                    ? tracks.EnumerateArray().Select(t => new TrackInfo(
                        Str(t, "number") ?? Str(t, "position") ?? "",
                        Str(t, "title") ?? "",
                        t.TryGetProperty("length", out var len) && len.ValueKind == JsonValueKind.Number ? (int)Math.Round(len.GetInt64() / 1000.0) : null)).ToList()
                    : [])).ToList()
            : [];

        int? discogsId = null;
        if (r.TryGetProperty("relations", out var rels))
        {
            foreach (var rel in rels.EnumerateArray())
            {
                if (Str(rel, "type") != "discogs" || !rel.TryGetProperty("url", out var u)) continue;
                var match = DiscogsReleaseUrl().Match(Str(u, "resource") ?? "");
                if (match.Success) discogsId = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            }
        }

        Uri? large = null, thumb = null;
        if (r.TryGetProperty("cover-art-archive", out var caa) && caa.TryGetProperty("front", out var front) && front.ValueKind == JsonValueKind.True)
        {
            // 1200 px for the detail page; 500 px for tiles, sharp at two times their usual size.
            large = new Uri($"https://coverartarchive.org/release/{summary.SourceId}/front-1200");
            thumb = new Uri($"https://coverartarchive.org/release/{summary.SourceId}/front-500");
        }

        var identifiers = summary.Barcode is { } b ? new List<IdentifierInfo> { new(IdentifierType.Barcode, b, null) } : [];

        return new ReleaseDetails
        {
            Summary = summary,
            Artists = artists,
            Genres = Genres(r),
            Identifiers = identifiers,
            Media = media,
            Notes = NullIfEmpty(Str(r, "disambiguation")),
            CoverLargeUrl = large,
            CoverThumbnailUrl = thumb,
            DiscogsReleaseId = discogsId,
            MusicBrainzReleaseId = Guid.Parse(summary.SourceId),
        };
    }

    /// <summary>The release's own genres, else its release group's; the three most-voted, title-cased.</summary>
    private static List<string> Genres(JsonElement r)
    {
        static IEnumerable<(string Name, int Count)> Read(JsonElement e) =>
            e.TryGetProperty("genres", out var g) ? g.EnumerateArray().Select(x => (Str(x, "name") ?? "", x.TryGetProperty("count", out var c) ? c.GetInt32() : 0)) : [];
        var list = Read(r).ToList();
        if (list.Count == 0 && r.TryGetProperty("release-group", out var rg)) list = Read(rg).ToList();
        return list.Where(x => x.Name.Length > 0).OrderByDescending(x => x.Count).ThenBy(x => x.Name, StringComparer.Ordinal)
            .Take(3).Select(x => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(x.Name)).ToList();
    }

    private static string ArtistCredit(JsonElement r)
    {
        if (!r.TryGetProperty("artist-credit", out var ac)) return "Unknown artist";
        var sb = new StringBuilder();
        foreach (var c in ac.EnumerateArray()) sb.Append(Str(c, "name")).Append(Str(c, "joinphrase"));
        return sb.Length == 0 ? "Unknown artist" : sb.ToString();
    }

    private static (string? Name, string? CatalogNumber) FirstLabel(JsonElement r)
    {
        if (!r.TryGetProperty("label-info", out var li)) return (null, null);
        foreach (var l in li.EnumerateArray())
        {
            var name = l.TryGetProperty("label", out var lab) && lab.ValueKind == JsonValueKind.Object ? Str(lab, "name") : null;
            var cat = Str(l, "catalog-number");
            if (cat == "[none]") cat = null;
            if (name is not null || cat is not null) return (name, cat);
        }
        return (null, null);
    }

    internal static ReleaseFormat FormatOf(IReadOnlyList<string> formats)
    {
        if (formats.Count == 0) return ReleaseFormat.Other;
        var f = formats[0];
        if (f.Contains("Vinyl", StringComparison.OrdinalIgnoreCase) || f.Contains("LP", StringComparison.Ordinal)) return ReleaseFormat.Vinyl;
        if (f.Contains("Cassette", StringComparison.OrdinalIgnoreCase)) return ReleaseFormat.Cassette;
        if (f.Contains("CD", StringComparison.Ordinal)) return ReleaseFormat.CD;
        return ReleaseFormat.Other;
    }

    /// <summary>"2 × 12" Vinyl" or "12" Vinyl + CD".</summary>
    internal static string? FormatLine(IReadOnlyList<string> formats) =>
        formats.Count == 0
            ? null
            : string.Join(" + ", formats.GroupBy(f => f).Select(g => g.Count() > 1 ? $"{g.Count()} × {g.Key}" : g.Key));

    private static int? Year(string? date) =>
        date is { Length: >= 4 } && int.TryParse(date.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var y) ? y : null;

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    /// <summary>Escapes Lucene's special characters so a title like "AC/DC: Back in Black" is searched as text.</summary>
    internal static string Escape(string value) => LuceneSpecial().Replace(value.Trim(), @"\$0");

    [GeneratedRegex(@"[+\-&|!(){}\[\]^""~*?:\\/]")]
    private static partial Regex LuceneSpecial();

    [GeneratedRegex(@"discogs\.com/(?:[a-z-]+/)?release/(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex DiscogsReleaseUrl();
}
