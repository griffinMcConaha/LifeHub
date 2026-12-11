using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using Microsoft.Extensions.Caching.Memory;

namespace LifeHub.Infrastructure.MediaVault.External;

/// <summary>
/// Books from Open Library (openlibrary.org), which needs no key. An ISBN (a book's barcode, or
/// typed) finds that edition; text searches titles and authors. Covers come from
/// covers.openlibrary.org, which serves them from archive.org.
/// </summary>
public sealed partial class OpenLibraryClient(HttpClient http, IMemoryCache cache) : IMetadataSource
{
    public const string BaseUrl = "https://openlibrary.org/";
    private static readonly TimeSpan Cache = TimeSpan.FromHours(24);

    public LookupSource Source => LookupSource.OpenLibrary;
    public bool IsAvailable => true;

    public async Task<IReadOnlyList<ReleaseCandidate>> SearchAsync(LookupQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (Isbn.Normalize(query.Value) is { } isbn)
        {
            var details = await GetDetailsAsync("ISBN:" + isbn, cancellationToken);
            return details is null ? [] : [details.Summary];
        }
        // A barcode or catalog number that isn't an ISBN belongs to a record, not a book.
        if (query.Kind != LookupKind.Text) return [];

        var url = $"search.json?q={Uri.EscapeDataString(query.Value.Trim())}&limit=15&fields=key,title,author_name,first_publish_year,cover_edition_key,edition_key,publisher";
        return await cache.GetOrCreateAsync("ol:search:" + url, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
            using var doc = await GetJsonAsync(url, cancellationToken);
            if (doc is null || !doc.RootElement.TryGetProperty("docs", out var docs)) return (IReadOnlyList<ReleaseCandidate>)[];
            return docs.EnumerateArray().Select(ToCandidate).OfType<ReleaseCandidate>().ToList();
        }) ?? [];
    }

    /// <summary><paramref name="sourceId"/> is "ISBN:…" or "OLID:OL…M" (an edition).</summary>
    public async Task<ReleaseDetails?> GetDetailsAsync(string sourceId, CancellationToken cancellationToken)
    {
        if (!BibKey().IsMatch(sourceId ?? "")) return null;
        return await cache.GetOrCreateAsync("ol:details:" + sourceId, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = Cache;
            using var doc = await GetJsonAsync($"api/books?bibkeys={Uri.EscapeDataString(sourceId!)}&format=json&jscmd=data", cancellationToken);
            if (doc is null || !doc.RootElement.TryGetProperty(sourceId!, out var book)) return null;
            var editionKey = Str(book, "key"); // "/books/OL…M"
            string? workKey = null;
            if (editionKey is not null && EditionPath().IsMatch(editionKey))
            {
                using var edition = await GetJsonAsync(editionKey.TrimStart('/') + ".json", cancellationToken);
                if (edition is not null && edition.RootElement.TryGetProperty("works", out var works) && works.GetArrayLength() > 0)
                    workKey = Str(works[0], "key");
            }
            return ToDetails(book, editionKey, workKey);
        });
    }

    private async Task<JsonDocument?> GetJsonAsync(string url, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, ct);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest) return null;
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    /// <summary>A search hit (one work). Points at its cover edition so details show that book.</summary>
    internal static ReleaseCandidate? ToCandidate(JsonElement d)
    {
        var edition = Str(d, "cover_edition_key")
            ?? (d.TryGetProperty("edition_key", out var eds) && eds.ValueKind == JsonValueKind.Array && eds.GetArrayLength() > 0 ? eds[0].GetString() : null);
        if (edition is null) return null;
        return new ReleaseCandidate
        {
            Source = LookupSource.OpenLibrary,
            SourceId = "OLID:" + edition,
            Title = Str(d, "title") ?? "(untitled)",
            ArtistDisplay = Names(d, "author_name") ?? "Unknown author",
            LabelName = d.TryGetProperty("publisher", out var p) && p.ValueKind == JsonValueKind.Array && p.GetArrayLength() > 0 ? p[0].GetString() : null,
            Year = d.TryGetProperty("first_publish_year", out var y) && y.ValueKind == JsonValueKind.Number ? y.GetInt32() : null,
            MediaType = MediaType.Book,
            Format = ReleaseFormat.Other,
            FormatDisplay = "Book",
            GroupId = Str(d, "key") is { } work ? "ol-work:" + work.Replace("/works/", "", StringComparison.Ordinal) : null,
        };
    }

    /// <summary>One edition, from the Books API's "data" view.</summary>
    internal static ReleaseDetails ToDetails(JsonElement b, string? editionKey, string? workKey)
    {
        var authors = b.TryGetProperty("authors", out var a) && a.ValueKind == JsonValueKind.Array
            ? a.EnumerateArray().Select(x => Str(x, "name")).OfType<string>().Where(n => n.Length > 0).ToList()
            : [];
        var isbn13 = Ids(b, "isbn_13").FirstOrDefault();
        var isbn = isbn13 ?? Ids(b, "isbn_10").FirstOrDefault();
        var olid = editionKey?.Replace("/books/", "", StringComparison.Ordinal);
        var title = Str(b, "title") ?? "(untitled)";
        if (Str(b, "subtitle") is { Length: > 0 } sub) title += ": " + sub;
        var pages = b.TryGetProperty("number_of_pages", out var np) && np.ValueKind == JsonValueKind.Number ? np.GetInt32() : (int?)null;

        Uri? large = null, thumb = null;
        if (b.TryGetProperty("cover", out var cover))
        {
            if (Uri.TryCreate(Str(cover, "large"), UriKind.Absolute, out var l)) large = l;
            if (Uri.TryCreate(Str(cover, "medium"), UriKind.Absolute, out var m)) thumb = m;
        }

        var summary = new ReleaseCandidate
        {
            Source = LookupSource.OpenLibrary,
            SourceId = olid is not null ? "OLID:" + olid : "ISBN:" + isbn,
            Title = title,
            ArtistDisplay = authors.Count == 0 ? "Unknown author" : string.Join(", ", authors),
            LabelName = b.TryGetProperty("publishers", out var pubs) && pubs.ValueKind == JsonValueKind.Array && pubs.GetArrayLength() > 0 ? Str(pubs[0], "name") : null,
            Year = Year(Str(b, "publish_date")),
            Barcode = isbn13,
            MediaType = MediaType.Book,
            Format = ReleaseFormat.Other,
            FormatDisplay = pages is { } n ? $"Book, {n.ToString(CultureInfo.InvariantCulture)} pages" : "Book",
            GroupId = workKey is not null ? "ol-work:" + workKey.Replace("/works/", "", StringComparison.Ordinal) : null,
        };

        var identifiers = new List<IdentifierInfo>();
        foreach (var i in Ids(b, "isbn_13")) identifiers.Add(new IdentifierInfo(IdentifierType.Barcode, i, "ISBN-13"));
        foreach (var i in Ids(b, "isbn_10")) identifiers.Add(new IdentifierInfo(IdentifierType.Other, i, "ISBN-10"));

        var genres = b.TryGetProperty("subjects", out var subj) && subj.ValueKind == JsonValueKind.Array
            ? subj.EnumerateArray().Select(s => Str(s, "name")).OfType<string>()
                .Where(s => s.Length is > 0 and <= 40 && !IsCatalogTag(s)).Take(3)
                .Select(s => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s)).ToList()
            : [];

        return new ReleaseDetails
        {
            Summary = summary,
            Artists = [.. authors.Select(n => new ArtistCredit(n, null, null, null))],
            Genres = genres,
            Identifiers = identifiers,
            Notes = pages is { } p2 ? $"{p2.ToString(CultureInfo.InvariantCulture)} pages" : null,
            CoverLargeUrl = large,
            CoverThumbnailUrl = thumb,
        };
    }

    private static IEnumerable<string> Ids(JsonElement b, string name) =>
        b.TryGetProperty("identifiers", out var ids) && ids.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(x => x.GetString()).OfType<string>()
            : [];

    private static string? Names(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0
            ? string.Join(", ", v.EnumerateArray().Select(x => x.GetString()).OfType<string>().Take(3))
            : null;

    private static int? Year(string? date) =>
        date is null ? null : YearPattern().Match(date) is { Success: true } m ? int.Parse(m.Value, CultureInfo.InvariantCulture) : null;

    /// <summary>Open Library's own housekeeping subjects (staff lists, lending formats, review tags), not genres.</summary>
    internal static bool IsCatalogTag(string subject) =>
        subject.Contains("open library", StringComparison.OrdinalIgnoreCase)
        || subject.Contains("accessible book", StringComparison.OrdinalIgnoreCase)
        || subject.Contains("protected daisy", StringComparison.OrdinalIgnoreCase)
        || subject.Contains("lending library", StringComparison.OrdinalIgnoreCase)
        || subject.Contains("in library", StringComparison.OrdinalIgnoreCase)
        || subject.StartsWith("nyt:", StringComparison.OrdinalIgnoreCase)
        || subject.Contains("large type", StringComparison.OrdinalIgnoreCase)
        || subject.Contains("reviewed", StringComparison.OrdinalIgnoreCase);

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    [GeneratedRegex(@"^(ISBN:(\d{9}[\dX]|\d{13})|OLID:OL\d+M)$")]
    private static partial Regex BibKey();

    [GeneratedRegex(@"^/books/OL\d+M$")]
    private static partial Regex EditionPath();

    [GeneratedRegex(@"\b(1[5-9]|20)\d\d\b")]
    private static partial Regex YearPattern();
}

/// <summary>ISBN checks: a book's barcode is its ISBN-13 (978/979…).</summary>
public static class Isbn
{
    /// <summary>The ISBN with hyphens and spaces removed, if <paramref name="value"/> is a valid ISBN-10 or ISBN-13; else null.</summary>
    public static string? Normalize(string? value)
    {
        if (value is null) return null;
        var s = new string(value.Where(c => char.IsDigit(c) || c is 'X' or 'x').ToArray()).ToUpperInvariant();
        if (value.Any(c => char.IsLetter(c) && c is not ('X' or 'x'))) return null;
        return s.Length switch
        {
            13 when (s.StartsWith("978", StringComparison.Ordinal) || s.StartsWith("979", StringComparison.Ordinal)) && s.All(char.IsDigit) && Valid13(s) => s,
            10 when s[..9].All(char.IsDigit) && Valid10(s) => s,
            _ => null,
        };
    }

    private static bool Valid13(string s)
    {
        var sum = 0;
        for (var i = 0; i < 12; i++) sum += (s[i] - '0') * (i % 2 == 0 ? 1 : 3);
        return (10 - sum % 10) % 10 == s[12] - '0';
    }

    private static bool Valid10(string s)
    {
        var sum = 0;
        for (var i = 0; i < 9; i++) sum += (s[i] - '0') * (10 - i);
        sum += s[9] == 'X' ? 10 : s[9] - '0';
        return sum % 11 == 0;
    }
}
