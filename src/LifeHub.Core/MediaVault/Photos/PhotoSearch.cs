using LifeHub.Core.Common;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Core.MediaVault.Photos;

/// <summary>EAN/UPC/GTIN digits: cleaned and check-digit tested.</summary>
public static class Barcodes
{
    /// <summary>
    /// Digits only, if they make a barcode with a valid check digit (UPC-A, EAN-13, GTIN-14, EAN-8)
    /// or an 8-digit UPC-E (whose check digit belongs to the expanded code); otherwise null. A model
    /// that misreads one digit gets its barcode dropped instead of searched.
    /// </summary>
    public static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (text.Any(c => !char.IsDigit(c) && c != ' ' && c != '-')) return null;
        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        return digits.Length switch
        {
            12 or 13 or 14 => HasValidCheckDigit(digits) ? digits : null,
            8 => digits,
            _ => null,
        };
    }

    /// <summary>GS1 mod-10: from the right, weights 3, 1, 3, … over the digits before the check digit.</summary>
    public static bool HasValidCheckDigit(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        if (digits.Length < 2 || !digits.All(char.IsAsciiDigit)) return false;
        var sum = 0;
        for (int i = digits.Length - 2, w = 3; i >= 0; i--, w = w == 3 ? 1 : 3) sum += (digits[i] - '0') * w;
        return (10 - sum % 10) % 10 == digits[^1] - '0';
    }

    /// <summary>UPC-A and its EAN-13 form ("0" + UPC-A) are the same code.</summary>
    public static bool Same(string? a, string? b)
    {
        var x = Digits(a);
        var y = Digits(b);
        if (x.Length == 0 || y.Length == 0) return false;
        return x == y || (x.Length == 12 && y == "0" + x) || (y.Length == 12 && x == "0" + y);
    }

    private static string Digits(string? s) => s is null ? "" : new string(s.Where(char.IsAsciiDigit).ToArray());
}

/// <summary>One search worked out from a reading, with the field it came from.</summary>
public sealed record PhotoQuery(LookupQuery Query, string From);

/// <summary>A candidate and what it agrees with on the photo.</summary>
public sealed record PhotoMatch(ReleaseCandidate Candidate, double Score, IReadOnlyList<string> Agrees)
{
    /// <summary>Barcode or catalog number agree: these pin a pressing, not just the album.</summary>
    public bool PinsPressing => Agrees.Contains(PhotoSearch.BarcodeField) || Agrees.Contains(PhotoSearch.CatalogField);
}

/// <summary>
/// Turns what was read off a photo into searches, most precise first (barcode, then catalog
/// number, then artist and title), and ranks what comes back by how many printed details each
/// candidate agrees with. It only orders candidates; the owner still picks one.
/// </summary>
public static class PhotoSearch
{
    public const string BarcodeField = "barcode", CatalogField = "catalog number", LabelField = "label", ArtistField = "artist", TitleField = "title";

    /// <summary>Below this a value is too unsure to search on by itself (it still helps ranking).</summary>
    public const double SearchConfidence = 0.5;

    public static IReadOnlyList<PhotoQuery> Plan(PhotoReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        var queries = new List<PhotoQuery>();
        if (Barcodes.Clean(reading.Barcode?.Text) is { } barcode)
        {
            queries.Add(new(new LookupQuery(LookupKind.Barcode, barcode), BarcodeField));
        }
        if (reading.CatalogNumber is { Confidence: >= SearchConfidence } cat && CleanCatalog(cat.Text) is { } catno)
        {
            queries.Add(new(new LookupQuery(LookupKind.CatalogNumber, catno), CatalogField));
        }
        var words = new[] { reading.Artist, reading.Title }
            .Where(v => v is { Confidence: >= SearchConfidence } && !string.IsNullOrWhiteSpace(v.Text))
            .Select(v => Squash(v!.Text))
            .ToList();
        if (words.Count > 0)
        {
            // Plain words with a space: a hyphen would be read as "NOT" by MusicBrainz's search syntax.
            queries.Add(new(new LookupQuery(LookupKind.Text, string.Join(' ', words)), words.Count == 2 ? "artist and title" : reading.Artist is { Confidence: >= SearchConfidence } ? ArtistField : TitleField));
        }
        return queries;
    }

    /// <summary>A short summary of a reading for a Match later note ("Barcode 50123…, TWLP 201, The Lantern Choir").</summary>
    public static string Describe(PhotoReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        var parts = new[] { reading.Artist?.Text, reading.Title?.Text, reading.Label?.Text, reading.CatalogNumber?.Text, reading.Barcode is { } b ? "barcode " + b.Text : null }
            .Where(s => !string.IsNullOrWhiteSpace(s));
        return string.Join(", ", parts);
    }

    /// <summary>Ranks candidates by agreement with the reading; ties keep the search order.</summary>
    public static IReadOnlyList<PhotoMatch> Rank(IEnumerable<ReleaseCandidate> candidates, PhotoReading reading)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(reading);
        return candidates
            .Select((c, i) => (Match: Score(c, reading), Index: i))
            .OrderByDescending(x => x.Match.Score)
            .ThenBy(x => x.Index)
            .Select(x => x.Match)
            .ToList();
    }

    public static PhotoMatch Score(ReleaseCandidate candidate, PhotoReading reading)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(reading);
        var agrees = new List<string>();
        double score = 0;
        void Add(string field, double weight, ReadValue value)
        {
            agrees.Add(field);
            score += weight * value.Confidence;
        }

        if (reading.Barcode is { } barcode && Barcodes.Same(barcode.Text, candidate.Barcode)) Add(BarcodeField, 4, barcode);
        if (reading.CatalogNumber is { } cat && SameCatalog(cat.Text, candidate.CatalogNumber)) Add(CatalogField, 3, cat);
        if (reading.Label is { } label && Loosely(label.Text, candidate.LabelName)) Add(LabelField, 1, label);
        if (reading.Artist is { } artist && Loosely(artist.Text, candidate.ArtistDisplay)) Add(ArtistField, 1, artist);
        if (reading.Title is { } title && Loosely(title.Text, candidate.Title)) Add(TitleField, 1, title);
        return new PhotoMatch(candidate, Math.Round(score, 3), agrees);
    }

    /// <summary>"TWLP-201", "twlp 201" and "TWLP201" are the same catalog number.</summary>
    public static bool SameCatalog(string? read, string? listed)
    {
        var a = RunoutMatcher.Normalize(read);
        var b = RunoutMatcher.Normalize(listed);
        return a.Length >= 3 && b.Length >= 3 && a == b;
    }

    /// <summary>One name contains the other, ignoring case, accents, punctuation and a leading "The".</summary>
    public static bool Loosely(string? read, string? listed)
    {
        if (string.IsNullOrWhiteSpace(read) || string.IsNullOrWhiteSpace(listed)) return false;
        var a = TextNormalizer.LooseKey(read);
        var b = TextNormalizer.LooseKey(listed);
        if (a.Length < 2 || b.Length < 2) return false;
        return a == b || (Math.Min(a.Length, b.Length) >= 4 && (a.Contains(b, StringComparison.Ordinal) || b.Contains(a, StringComparison.Ordinal)));
    }

    private static string? CleanCatalog(string text)
    {
        var t = Squash(text);
        if (t.Length is < 2 or > 30 || !t.Any(char.IsLetterOrDigit)) return null;
        // "None" and similar are what a sleeve says when there isn't one.
        return string.Equals(t, "none", StringComparison.OrdinalIgnoreCase) ? null : t;
    }

    private static string Squash(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim();
}
