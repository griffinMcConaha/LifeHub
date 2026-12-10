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
/// Films and TV series from The Movie Database (TMDB) API v3, searched by title. TMDB has no
/// barcode lookup, so only text queries are sent. Needs a free API read access token.
/// This product uses the TMDB API but is not endorsed or certified by TMDB.
/// </summary>
public sealed partial class TmdbClient(HttpClient http, IMemoryCache cache, IOptions<TmdbOptions> options) : IMetadataSource
{
    public const string BaseUrl = "https://api.themoviedb.org/3/";
    private const string Images = "https://image.tmdb.org/t/p/";

    public LookupSource Source => LookupSource.Tmdb;
    public bool IsAvailable => !string.IsNullOrWhiteSpace(options.Value.Token);

    public async Task<IReadOnlyList<ReleaseCandidate>> SearchAsync(LookupQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Kind != LookupKind.Text || !IsAvailable) return [];
        var url = $"search/multi?query={Uri.EscapeDataString(query.Value.Trim())}&include_adult=false&language=en-US&page=1";
        return await cache.GetOrCreateAsync("tmdb:search:" + url, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
            using var doc = await GetJsonAsync(url, cancellationToken);
            if (doc is null || !doc.RootElement.TryGetProperty("results", out var results)) return (IReadOnlyList<ReleaseCandidate>)[];
            return results.EnumerateArray().Select(ToCandidate).OfType<ReleaseCandidate>().Take(15).ToList();
        }) ?? [];
    }

    /// <summary><paramref name="sourceId"/> is "movie:123" or "tv:456".</summary>
    public async Task<ReleaseDetails?> GetDetailsAsync(string sourceId, CancellationToken cancellationToken)
    {
        if (!IsAvailable || SourceIdPattern().Match(sourceId ?? "") is not { Success: true } m) return null;
        var kind = m.Groups[1].Value;
        var id = m.Groups[2].Value;
        return await cache.GetOrCreateAsync("tmdb:details:" + sourceId, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(24);
            using var doc = await GetJsonAsync($"{kind}/{id}?language=en-US&append_to_response=credits", cancellationToken);
            return doc is null ? null : ToDetails(kind, doc.RootElement);
        });
    }

    private async Task<JsonDocument?> GetJsonAsync(string url, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", options.Value.Token!.Trim());
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest) return null;
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    /// <summary>A film or series from a multi search; people are skipped.</summary>
    internal static ReleaseCandidate? ToCandidate(JsonElement r)
    {
        var kind = Str(r, "media_type");
        if (kind is not ("movie" or "tv") || !r.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.Number) return null;
        var id = idEl.GetInt64().ToString(CultureInfo.InvariantCulture);
        return new ReleaseCandidate
        {
            Source = LookupSource.Tmdb,
            SourceId = $"{kind}:{id}",
            Title = (kind == "movie" ? Str(r, "title") : Str(r, "name")) ?? "(untitled)",
            ArtistDisplay = kind == "movie" ? "Film" : "TV series",
            Year = Year(kind == "movie" ? Str(r, "release_date") : Str(r, "first_air_date")),
            MediaType = MediaType.Movie,
            Format = ReleaseFormat.Disc,
            FormatDisplay = kind == "movie" ? "Film" : "TV series",
            GroupId = $"tmdb:{kind}:{id}",
        };
    }

    internal static ReleaseDetails ToDetails(string kind, JsonElement r)
    {
        var movie = kind == "movie";
        var id = r.GetProperty("id").GetInt64().ToString(CultureInfo.InvariantCulture);
        // Films are credited to their directors; series to their creators.
        var people = movie
            ? (r.TryGetProperty("credits", out var credits) && credits.TryGetProperty("crew", out var crew)
                ? crew.EnumerateArray().Where(c => Str(c, "job") == "Director").Select(c => Str(c, "name")).OfType<string>().Distinct().Take(3).ToList()
                : [])
            : (r.TryGetProperty("created_by", out var cb) && cb.ValueKind == JsonValueKind.Array
                ? cb.EnumerateArray().Select(c => Str(c, "name")).OfType<string>().Take(3).ToList()
                : []);
        var company = FirstName(r, movie ? "production_companies" : "networks");
        var runtime = movie && r.TryGetProperty("runtime", out var rt) && rt.ValueKind == JsonValueKind.Number && rt.GetInt32() > 0 ? rt.GetInt32() : (int?)null;
        var seasons = !movie && r.TryGetProperty("number_of_seasons", out var ns) && ns.ValueKind == JsonValueKind.Number ? ns.GetInt32() : (int?)null;
        var poster = Str(r, "poster_path");

        var summary = new ReleaseCandidate
        {
            Source = LookupSource.Tmdb,
            SourceId = $"{kind}:{id}",
            Title = (movie ? Str(r, "title") : Str(r, "name")) ?? "(untitled)",
            ArtistDisplay = people.Count > 0 ? string.Join(", ", people) : movie ? "Film" : "TV series",
            LabelName = company,
            Year = Year(movie ? Str(r, "release_date") : Str(r, "first_air_date")),
            Country = r.TryGetProperty("origin_country", out var oc) && oc.ValueKind == JsonValueKind.Array && oc.GetArrayLength() > 0 ? oc[0].GetString() : null,
            MediaType = MediaType.Movie,
            Format = ReleaseFormat.Disc,
            FormatDisplay = movie
                ? (runtime is { } m ? $"Film, {m.ToString(CultureInfo.InvariantCulture)} min" : "Film")
                : (seasons is { } s ? $"TV series, {s.ToString(CultureInfo.InvariantCulture)} season{(s == 1 ? "" : "s")}" : "TV series"),
            GroupId = $"tmdb:{kind}:{id}",
        };

        return new ReleaseDetails
        {
            Summary = summary,
            Artists = [.. people.Select(n => new ArtistCredit(n, null, null, null))],
            Genres = r.TryGetProperty("genres", out var g) && g.ValueKind == JsonValueKind.Array
                ? [.. g.EnumerateArray().Select(x => Str(x, "name")).OfType<string>().Take(3)]
                : [],
            Notes = NullIfEmpty(Str(r, "overview")) is { } o && o.Length > 600 ? o[..600].TrimEnd() + "…" : NullIfEmpty(Str(r, "overview")),
            // w780 for the detail page, w342 for tiles. Posters are portrait, like the movie cover shape.
            CoverLargeUrl = poster is null ? null : new Uri(Images + "w780" + poster),
            CoverThumbnailUrl = poster is null ? null : new Uri(Images + "w342" + poster),
        };
    }

    private static string? FirstName(JsonElement r, string list) =>
        r.TryGetProperty(list, out var l) && l.ValueKind == JsonValueKind.Array && l.GetArrayLength() > 0 ? Str(l[0], "name") : null;

    private static int? Year(string? date) =>
        date is { Length: >= 4 } && int.TryParse(date.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var y) ? y : null;

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    [GeneratedRegex(@"^(movie|tv):(\d+)$")]
    private static partial Regex SourceIdPattern();
}
