using System.Text.Json;
using System.Text.Json.Serialization;
using LifeHub.Core.MediaVault.Lookup;

namespace LifeHub.Core.MediaVault.Photos;

/// <summary>
/// A pressing worked out from a Match later photo, kept with the entry so the queue reads as
/// "is it this one?". <see cref="Query"/> is the search that finds it again on the Add page.
/// </summary>
public sealed record MatchSuggestion(
    string Key,
    string Title,
    string Artist,
    string? Label,
    string? CatalogNumber,
    string? Country,
    int? Year,
    string? Format,
    IReadOnlyList<string> Agrees,
    string Query)
{
    public const int Keep = 5;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The best few, each with the most precise search that agrees with it.</summary>
    public static IReadOnlyList<MatchSuggestion> From(IReadOnlyList<PhotoMatch> ranking, IReadOnlyList<PhotoQuery> tried)
    {
        ArgumentNullException.ThrowIfNull(ranking);
        ArgumentNullException.ThrowIfNull(tried);
        if (tried.Count == 0) return [];
        return ranking
            .Where(r => r.Agrees.Count > 0)
            .DistinctBy(r => (r.Candidate.Title, r.Candidate.CatalogNumber, r.Candidate.Country, r.Candidate.Year))
            .Take(Keep)
            .Select(r =>
            {
                var c = r.Candidate;
                var query = tried.FirstOrDefault(q => r.Agrees.Contains(q.From))?.Query ?? tried[^1].Query;
                return new MatchSuggestion(c.Key, c.Title, c.ArtistDisplay, c.LabelName, c.CatalogNumber, c.Country, c.Year, c.FormatDisplay, r.Agrees, query.Value);
            })
            .ToList();
    }

    public static string Serialize(IReadOnlyList<MatchSuggestion> suggestions) => JsonSerializer.Serialize(suggestions, Json);

    public static IReadOnlyList<MatchSuggestion> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<MatchSuggestion>>(json, Json) ?? []; }
        catch (JsonException) { return []; }
    }
}
