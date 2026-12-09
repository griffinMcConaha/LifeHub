namespace LifeHub.Core.MediaVault.Lookup;

public enum LookupKind
{
    Barcode,
    CatalogNumber,
    Text,
}

public sealed record LookupQuery(LookupKind Kind, string Value)
{
    /// <summary>Digits only → barcode; letters+digits with a dash or space → catalog number; else text.</summary>
    public static LookupQuery Guess(string input)
    {
        var v = input.Trim();
        var digits = new string(v.Where(char.IsDigit).ToArray());
        if (digits.Length is >= 8 and <= 14 && v.All(c => char.IsDigit(c) || c == ' ' || c == '-')) return new(LookupKind.Barcode, digits);
        if (v.Length <= 20 && v.Any(char.IsDigit) && v.Any(char.IsLetter) && !v.Contains("  ", StringComparison.Ordinal) && v.Count(c => c == ' ') <= 1)
            return new(LookupKind.CatalogNumber, v);
        return new(LookupKind.Text, v);
    }
}

/// <summary>A metadata source (MusicBrainz or Discogs). Implementations: real HTTP clients and offline fakes.</summary>
public interface IMetadataSource
{
    LookupSource Source { get; }

    /// <summary>False when the source can't be used (e.g. Discogs without a token); the UI then hides it with a note.</summary>
    bool IsAvailable { get; }

    Task<IReadOnlyList<ReleaseCandidate>> SearchAsync(LookupQuery query, CancellationToken cancellationToken);

    Task<ReleaseDetails?> GetDetailsAsync(string sourceId, CancellationToken cancellationToken);
}

public interface IMusicBrainzClient : IMetadataSource;

public sealed record DiscogsCollectionItem(
    int InstanceId,
    ReleaseCandidate Release,
    MediaCondition? MediaCondition,
    SleeveCondition? SleeveCondition,
    string? Notes,
    DateTime? DateAdded);

public sealed record DiscogsCollectionPage(IReadOnlyList<DiscogsCollectionItem> Items, int Page, int Pages, int Total);

public sealed record DiscogsPriceSuggestion(MediaCondition Condition, decimal Value, string Currency);

public sealed record DiscogsMarketStats(decimal? LowestPrice, string? Currency, int ForSale);

public interface IDiscogsClient : IMetadataSource
{
    /// <summary>A personal token is configured (needed for private collections, prices and writing back).</summary>
    bool HasToken { get; }

    string? ConfiguredUsername { get; }

    /// <summary>Folder 0 ("All"). Needs the token: Discogs answers 401 to every unauthenticated call.</summary>
    Task<DiscogsCollectionPage> GetCollectionAsync(string username, int page, CancellationToken cancellationToken);

    /// <summary>Suggested prices per condition. Requires a token and filled-in seller settings; empty otherwise.</summary>
    Task<IReadOnlyList<DiscogsPriceSuggestion>> GetPriceSuggestionsAsync(int releaseId, CancellationToken cancellationToken);

    Task<DiscogsMarketStats?> GetMarketStatsAsync(int releaseId, CancellationToken cancellationToken);

    /// <summary>Adds a release to the user's collection (folder 1, "Uncategorized"). Returns the new instance id, or null if it failed.</summary>
    Task<int?> AddToCollectionAsync(int releaseId, CancellationToken cancellationToken);
}
