using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.MediaVault.External;

/// <summary>
/// Discogs API v2. Every call needs the owner's free personal token (Discogs answers 401
/// without one), sent as "Authorization: Discogs token=…" from the server only.
/// </summary>
public sealed partial class DiscogsClient(HttpClient http, IMemoryCache cache, IOptions<DiscogsOptions> options) : IDiscogsClient
{
    public const string BaseUrl = "https://api.discogs.com/";
    private static readonly TimeSpan SearchCache = TimeSpan.FromHours(1);
    private static readonly TimeSpan DetailsCache = TimeSpan.FromHours(24);

    public LookupSource Source => LookupSource.Discogs;
    public bool HasToken => !string.IsNullOrWhiteSpace(options.Value.Token);
    public bool IsAvailable => HasToken;
    public string? ConfiguredUsername => string.IsNullOrWhiteSpace(options.Value.Username) ? null : options.Value.Username.Trim();

    public async Task<IReadOnlyList<ReleaseCandidate>> SearchAsync(LookupQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!HasToken) return [];
        var filter = query.Kind switch
        {
            LookupKind.Barcode => "barcode=" + Uri.EscapeDataString(query.Value),
            LookupKind.CatalogNumber => "catno=" + Uri.EscapeDataString(query.Value),
            _ => "q=" + Uri.EscapeDataString(query.Value),
        };
        var url = $"database/search?type=release&per_page=25&{filter}";
        return await cache.GetOrCreateAsync("discogs:search:" + url, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = SearchCache;
            using var doc = await GetJsonAsync(url, cancellationToken);
            if (doc is null || !doc.RootElement.TryGetProperty("results", out var results)) return (IReadOnlyList<ReleaseCandidate>)[];
            return results.EnumerateArray().Select(SearchResult).ToList();
        }) ?? [];
    }

    public async Task<ReleaseDetails?> GetDetailsAsync(string sourceId, CancellationToken cancellationToken)
    {
        if (!HasToken || !int.TryParse(sourceId, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return null;
        return await cache.GetOrCreateAsync("discogs:release:" + id, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = DetailsCache;
            using var doc = await GetJsonAsync($"releases/{id}", cancellationToken);
            return doc is null ? null : ToDetails(doc.RootElement);
        });
    }

    public async Task<DiscogsCollectionPage> GetCollectionAsync(string username, int page, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        using var doc = await GetJsonAsync($"users/{Uri.EscapeDataString(username)}/collection/folders/0/releases?page={page}&per_page=100&sort=added&sort_order=asc", cancellationToken);
        if (doc is null) return new DiscogsCollectionPage([], page, 0, 0);
        var root = doc.RootElement;
        var pagination = root.GetProperty("pagination");
        var items = root.GetProperty("releases").EnumerateArray().Select(CollectionItem).ToList();
        return new DiscogsCollectionPage(items, pagination.GetProperty("page").GetInt32(), pagination.GetProperty("pages").GetInt32(), pagination.GetProperty("items").GetInt32());
    }

    public async Task<IReadOnlyList<DiscogsPriceSuggestion>> GetPriceSuggestionsAsync(int releaseId, CancellationToken cancellationToken)
    {
        if (!HasToken) return [];
        using var doc = await GetJsonAsync($"marketplace/price_suggestions/{releaseId}", cancellationToken, allowForbidden: true);
        if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Object) return [];
        var list = new List<DiscogsPriceSuggestion>();
        foreach (var p in doc.RootElement.EnumerateObject())
        {
            if (ParseMediaCondition(p.Name) is not { } condition) continue;
            if (p.Value.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.Number)
                list.Add(new DiscogsPriceSuggestion(condition, decimal.Round(v.GetDecimal(), 2), p.Value.GetProperty("currency").GetString() ?? "USD"));
        }
        return list;
    }

    public async Task<DiscogsMarketStats?> GetMarketStatsAsync(int releaseId, CancellationToken cancellationToken)
    {
        if (!HasToken) return null;
        using var doc = await GetJsonAsync($"marketplace/stats/{releaseId}", cancellationToken);
        if (doc is null) return null;
        var r = doc.RootElement;
        decimal? lowest = null;
        string? currency = null;
        if (r.TryGetProperty("lowest_price", out var lp) && lp.ValueKind == JsonValueKind.Object)
        {
            lowest = decimal.Round(lp.GetProperty("value").GetDecimal(), 2);
            currency = Str(lp, "currency");
        }
        var forSale = r.TryGetProperty("num_for_sale", out var n) && n.ValueKind == JsonValueKind.Number ? n.GetInt32() : 0;
        return new DiscogsMarketStats(lowest, currency, forSale);
    }

    public async Task<int?> AddToCollectionAsync(int releaseId, CancellationToken cancellationToken)
    {
        if (!HasToken || ConfiguredUsername is not { } user) return null;
        using var response = await http.PostAsync($"users/{Uri.EscapeDataString(user)}/collection/folders/1/releases/{releaseId}", content: null, cancellationToken);
        if (!response.IsSuccessStatusCode) return null;
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return doc.RootElement.TryGetProperty("instance_id", out var id) && id.ValueKind == JsonValueKind.Number ? id.GetInt32() : null;
    }

    private async Task<JsonDocument?> GetJsonAsync(string url, CancellationToken ct, bool allowForbidden = false)
    {
        using var response = await http.GetAsync(url, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        // Price suggestions answer 403 until the owner fills in their seller settings.
        if (allowForbidden && response.StatusCode == HttpStatusCode.Forbidden) return null;
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    internal static ReleaseCandidate SearchResult(JsonElement r)
    {
        // Search results title is "Artist - Title".
        var full = Str(r, "title") ?? "";
        var dash = full.IndexOf(" - ", StringComparison.Ordinal);
        var formats = r.TryGetProperty("format", out var f) ? f.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : [];
        var master = r.TryGetProperty("master_id", out var m) && m.ValueKind == JsonValueKind.Number && m.GetInt32() > 0 ? m.GetInt32() : (int?)null;
        return new ReleaseCandidate
        {
            Source = LookupSource.Discogs,
            SourceId = r.GetProperty("id").GetInt32().ToString(CultureInfo.InvariantCulture),
            Title = dash > 0 ? full[(dash + 3)..] : full,
            ArtistDisplay = dash > 0 ? CleanName(full[..dash]) : "Unknown artist",
            LabelName = First(r, "label") is { } searchLabel ? CleanName(searchLabel) : null,
            CatalogNumber = NoneToNull(Str(r, "catno")),
            FormatDisplay = formats.Count == 0 ? null : string.Join(", ", formats),
            Format = FormatOf(formats.FirstOrDefault()),
            Country = Str(r, "country"),
            Year = int.TryParse(Str(r, "year"), NumberStyles.None, CultureInfo.InvariantCulture, out var y) ? y : null,
            Barcode = First(r, "barcode") is { } b ? new string(b.Where(char.IsDigit).ToArray()) is { Length: > 0 } digits ? digits : null : null,
            GroupId = master is null ? null : $"discogs-master:{master}",
        };
    }

    internal static ReleaseDetails ToDetails(JsonElement r)
    {
        var id = r.GetProperty("id").GetInt32();
        var artists = r.TryGetProperty("artists", out var a)
            ? a.EnumerateArray().Select(x => new ArtistCredit(CleanName(NoneToNull(Str(x, "anv")) ?? Str(x, "name") ?? ""), null, null, x.TryGetProperty("id", out var i) ? i.GetInt32() : null)).ToList()
            : [];
        var artistDisplay = r.TryGetProperty("artists", out var a2)
            ? string.Concat(a2.EnumerateArray().Select(x =>
              {
                  var join = Str(x, "join");
                  var sep = string.IsNullOrEmpty(join) ? "" : join == "," ? ", " : $" {join} ";
                  return CleanName(NoneToNull(Str(x, "anv")) ?? Str(x, "name") ?? "") + sep;
              })).TrimEnd(' ', ',')
            : "Unknown artist";

        var formats = r.TryGetProperty("formats", out var f) ? f.EnumerateArray().ToList() : [];
        var formatLine = string.Join(" + ", formats.Select(x =>
        {
            var qty = int.TryParse(Str(x, "qty"), NumberStyles.None, CultureInfo.InvariantCulture, out var q) ? q : 1;
            var parts = new List<string> { Str(x, "name") ?? "" };
            if (x.TryGetProperty("descriptions", out var d)) parts.AddRange(d.EnumerateArray().Select(e => e.GetString() ?? ""));
            if (Str(x, "text") is { Length: > 0 } text) parts.Add(text);
            return (qty > 1 ? $"{qty} × " : "") + string.Join(", ", parts.Where(p => p.Length > 0));
        }));
        var discs = formats.Sum(x => int.TryParse(Str(x, "qty"), NumberStyles.None, CultureInfo.InvariantCulture, out var q) ? q : 1);
        var firstFormat = formats.Count > 0 ? Str(formats[0], "name") : null;

        var label = r.TryGetProperty("labels", out var l) && l.GetArrayLength() > 0 ? l[0] : (JsonElement?)null;
        var identifiers = r.TryGetProperty("identifiers", out var ids)
            ? ids.EnumerateArray().Select(x => new IdentifierInfo(IdentifierTypeOf(Str(x, "type")), NoneToNull(Str(x, "value"))?.Trim() ?? "", NoneToNull(Str(x, "description")))).Where(x => x.Value.Length > 0).ToList()
            : [];
        var barcode = identifiers.FirstOrDefault(x => x.Type == IdentifierType.Barcode)?.Value is { } bc ? new string(bc.Where(char.IsDigit).ToArray()) : null;
        var master = r.TryGetProperty("master_id", out var m) && m.ValueKind == JsonValueKind.Number && m.GetInt32() > 0 ? m.GetInt32() : (int?)null;

        var genres = new List<string>();
        foreach (var key in new[] { "genres", "styles" })
            if (r.TryGetProperty(key, out var g)) genres.AddRange(g.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0));

        Uri? large = null, thumb = null;
        if (r.TryGetProperty("images", out var images) && images.GetArrayLength() > 0)
        {
            var img = images.EnumerateArray().FirstOrDefault(x => Str(x, "type") == "primary");
            if (img.ValueKind == JsonValueKind.Undefined) img = images[0];
            if (Uri.TryCreate(Str(img, "uri"), UriKind.Absolute, out var u)) large = u;
            // Discogs offers 600 px or 150 px only. 150 px is blurry on a tile, so tiles use the 600 px image too.
            if (large is null && Uri.TryCreate(Str(img, "uri150"), UriKind.Absolute, out var t)) thumb = t;
        }

        var summary = new ReleaseCandidate
        {
            Source = LookupSource.Discogs,
            SourceId = id.ToString(CultureInfo.InvariantCulture),
            Title = Str(r, "title") ?? "(untitled)",
            ArtistDisplay = artistDisplay.Length == 0 ? "Unknown artist" : artistDisplay,
            LabelName = label is { } lb ? CleanName(Str(lb, "name") ?? "") : null,
            CatalogNumber = label is { } lc ? NoneToNull(Str(lc, "catno")) : null,
            FormatDisplay = formatLine.Length == 0 ? null : formatLine,
            Format = FormatOf(firstFormat),
            Country = Str(r, "country"),
            Year = r.TryGetProperty("year", out var yr) && yr.ValueKind == JsonValueKind.Number && yr.GetInt32() > 0 ? yr.GetInt32() : null,
            Barcode = string.IsNullOrEmpty(barcode) ? null : barcode,
            GroupId = master is null ? null : $"discogs-master:{master}",
            MediumCount = discs == 0 ? null : discs,
        };

        return new ReleaseDetails
        {
            Summary = summary,
            Artists = artists,
            Genres = genres.Distinct().Take(4).ToList(),
            Identifiers = identifiers,
            Media = Media(r, firstFormat ?? ""),
            Notes = formats.Count > 0 && formats[0].TryGetProperty("descriptions", out var desc) ? string.Join(", ", desc.EnumerateArray().Select(e => e.GetString())) : null,
            CoverLargeUrl = large,
            CoverThumbnailUrl = thumb,
        };
    }

    /// <summary>
    /// Discogs has one flat tracklist. Sides A/B are disc 1, C/D disc 2, and so on; CD positions
    /// look like "2-5". Headings and index tracks are skipped.
    /// </summary>
    internal static IReadOnlyList<MediumInfo> Media(JsonElement r, string format)
    {
        if (!r.TryGetProperty("tracklist", out var list)) return [];
        var discs = new SortedDictionary<int, List<TrackInfo>>();
        foreach (var t in list.EnumerateArray())
        {
            if (Str(t, "type_") is { } type && type != "track") continue;
            var position = Str(t, "position") ?? "";
            var disc = 1;
            var side = SideLetter().Match(position);
            var dashed = DiscDash().Match(position);
            if (dashed.Success) disc = int.Parse(dashed.Groups[1].Value, CultureInfo.InvariantCulture);
            else if (side.Success) disc = (char.ToUpperInvariant(side.Groups[1].Value[0]) - 'A') / 2 + 1;
            if (!discs.TryGetValue(disc, out var tracks)) discs[disc] = tracks = [];
            tracks.Add(new TrackInfo(position, Str(t, "title") ?? "", Duration(Str(t, "duration"))));
        }
        return discs.Select(d => new MediumInfo(d.Key, format, d.Value)).ToList();
    }

    internal static DiscogsCollectionItem CollectionItem(JsonElement item)
    {
        var info = item.GetProperty("basic_information");
        var formats = info.TryGetProperty("formats", out var f) ? f.EnumerateArray().ToList() : [];
        var formatNames = formats.Select(x => Str(x, "name") ?? "").ToList();
        var master = info.TryGetProperty("master_id", out var m) && m.ValueKind == JsonValueKind.Number && m.GetInt32() > 0 ? m.GetInt32() : (int?)null;
        var label = info.TryGetProperty("labels", out var l) && l.GetArrayLength() > 0 ? l[0] : (JsonElement?)null;
        var candidate = new ReleaseCandidate
        {
            Source = LookupSource.Discogs,
            SourceId = info.GetProperty("id").GetInt32().ToString(CultureInfo.InvariantCulture),
            Title = Str(info, "title") ?? "(untitled)",
            ArtistDisplay = info.TryGetProperty("artists", out var a) ? string.Join(", ", a.EnumerateArray().Select(x => CleanName(NoneToNull(Str(x, "anv")) ?? Str(x, "name") ?? ""))) : "Unknown artist",
            LabelName = label is { } lb ? CleanName(Str(lb, "name") ?? "") : null,
            CatalogNumber = label is { } lc ? NoneToNull(Str(lc, "catno")) : null,
            FormatDisplay = string.Join(" + ", formats.Select(x => string.Join(", ", new[] { Str(x, "name") ?? "" }.Concat(x.TryGetProperty("descriptions", out var d) ? d.EnumerateArray().Select(e => e.GetString() ?? "") : [])))),
            Format = FormatOf(formatNames.FirstOrDefault()),
            Year = info.TryGetProperty("year", out var yr) && yr.ValueKind == JsonValueKind.Number && yr.GetInt32() > 0 ? yr.GetInt32() : null,
            GroupId = master is null ? null : $"discogs-master:{master}",
            MediumCount = formats.Sum(x => int.TryParse(Str(x, "qty"), NumberStyles.None, CultureInfo.InvariantCulture, out var q) ? q : 1),
        };

        // Default custom fields: 1 = Media Condition, 2 = Sleeve Condition, 3 = Notes.
        string? Field(int id) => item.TryGetProperty("notes", out var notes)
            ? notes.EnumerateArray().Where(n => n.TryGetProperty("field_id", out var fid) && fid.GetInt32() == id).Select(n => Str(n, "value")).FirstOrDefault()
            : null;

        return new DiscogsCollectionItem(
            item.GetProperty("instance_id").GetInt32(),
            candidate,
            ParseMediaCondition(Field(1)),
            ParseSleeveCondition(Field(2)),
            NoneToNull(Field(3)),
            DateTime.TryParse(Str(item, "date_added"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var added) ? added : null);
    }

    internal static MediaCondition? ParseMediaCondition(string? s) => Grade(s) switch
    {
        "M" => MediaCondition.Mint,
        "NM" or "M-" => MediaCondition.NearMint,
        "VG+" => MediaCondition.VeryGoodPlus,
        "VG" => MediaCondition.VeryGood,
        "G+" => MediaCondition.GoodPlus,
        "G" => MediaCondition.Good,
        "F" => MediaCondition.Fair,
        "P" => MediaCondition.Poor,
        _ => null,
    };

    internal static SleeveCondition? ParseSleeveCondition(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        if (s.StartsWith("Generic", StringComparison.OrdinalIgnoreCase)) return SleeveCondition.Generic;
        if (s.StartsWith("Not Graded", StringComparison.OrdinalIgnoreCase)) return SleeveCondition.NotGraded;
        if (s.StartsWith("No Cover", StringComparison.OrdinalIgnoreCase)) return SleeveCondition.NoCover;
        return ParseMediaCondition(s) is { } m ? (SleeveCondition)(int)m : null;
    }

    /// <summary>"Very Good Plus (VG+)" → "VG+"; "Near Mint (NM or M-)" → "NM".</summary>
    private static string? Grade(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var match = GradeInParens().Match(s);
        return match.Success ? match.Groups[1].Value : s.Trim();
    }

    private static IdentifierType IdentifierTypeOf(string? type) => type switch
    {
        "Barcode" => IdentifierType.Barcode,
        "Matrix / Runout" => IdentifierType.MatrixRunout,
        "Label Code" => IdentifierType.LabelCode,
        "Rights Society" => IdentifierType.RightsSociety,
        "Mastering SID Code" => IdentifierType.MasteringSid,
        "Mould SID Code" => IdentifierType.MouldSid,
        _ => IdentifierType.Other,
    };

    private static ReleaseFormat FormatOf(string? name) => name switch
    {
        "Vinyl" => ReleaseFormat.Vinyl,
        "CD" or "CDr" or "SACD" => ReleaseFormat.CD,
        "Cassette" => ReleaseFormat.Cassette,
        _ => ReleaseFormat.Other,
    };

    private static int? Duration(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var parts = s.Split(':');
        var total = 0;
        foreach (var p in parts)
        {
            if (!int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
            total = total * 60 + n;
        }
        return total;
    }

    /// <summary>Discogs disambiguates duplicate names with " (2)"; that's not part of the name.</summary>
    private static string CleanName(string name) => NumberSuffix().Replace(name.Trim(), "").TrimEnd('*');

    private static string? First(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0 ? v[0].GetString() : null;

    private static string? NoneToNull(string? s) => string.IsNullOrWhiteSpace(s) || s.Equals("none", StringComparison.OrdinalIgnoreCase) ? null : s;

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    [GeneratedRegex(@"\s\(\d+\)$")]
    private static partial Regex NumberSuffix();

    [GeneratedRegex(@"^([A-Za-z])\d*")]
    private static partial Regex SideLetter();

    [GeneratedRegex(@"^(\d+)-\d+")]
    private static partial Regex DiscDash();

    [GeneratedRegex(@"\(([A-Z+\-]+)(?:\s+or\s+[A-Z+\-]+)?\)")]
    private static partial Regex GradeInParens();
}
