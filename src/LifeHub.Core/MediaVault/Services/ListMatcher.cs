using LifeHub.Core.Common;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Lookup;

namespace LifeHub.Core.MediaVault.Services;

public enum ListMatchKind
{
    /// <summary>Already in the library: offer "Add a copy".</summary>
    InLibrary,
    /// <summary>Exactly one release found: offer "Confirm".</summary>
    OneMatch,
    /// <summary>Several pressings: open the pick step.</summary>
    SeveralPressings,
    /// <summary>Nothing found: offer "Match later".</summary>
    NoMatch,
    /// <summary>The line couldn't be read as "Artist – Title".</summary>
    Unreadable,
}

public sealed record ListMatch(ListLine Line, ListMatchKind Kind, Release? Owned, IReadOnlyList<ReleaseCandidate> Candidates)
{
    public string Label => Kind switch
    {
        ListMatchKind.InLibrary => "In library",
        ListMatchKind.OneMatch => "1 match",
        ListMatchKind.SeveralPressings => $"{Candidates.Count} pressings",
        ListMatchKind.NoMatch => "No match",
        _ => "Can't read this line",
    };
}

/// <summary>Resolves a pasted line against the library first, then against lookup results.</summary>
public static class ListMatcher
{
    public static Release? FindOwned(ListLine line, IEnumerable<Release> library)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (!line.IsValid) return null;
        var artistKey = TextNormalizer.LooseKey(line.Artist!);
        var titleKey = TextNormalizer.LooseKey(line.Title!);
        return library.FirstOrDefault(r =>
            r.Copies.Count > 0
            && TextNormalizer.LooseKey(r.Title) == titleKey
            && r.Artists.Any(a => a.Artist is not null && TextNormalizer.LooseKey(a.Artist.Name) == artistKey));
    }

    /// <summary>
    /// Keeps only candidates whose artist and title loosely agree with the line (search engines
    /// return near misses), then classifies by how many remain.
    /// </summary>
    public static ListMatch Classify(ListLine line, Release? owned, IReadOnlyList<ReleaseCandidate> searchResults)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(searchResults);
        if (!line.IsValid) return new ListMatch(line, ListMatchKind.Unreadable, null, []);
        if (owned is not null) return new ListMatch(line, ListMatchKind.InLibrary, owned, Relevant(line, searchResults));

        var relevant = Relevant(line, searchResults);
        return relevant.Count switch
        {
            0 => new ListMatch(line, ListMatchKind.NoMatch, null, []),
            1 => new ListMatch(line, ListMatchKind.OneMatch, null, relevant),
            _ => new ListMatch(line, ListMatchKind.SeveralPressings, null, relevant),
        };
    }

    private static List<ReleaseCandidate> Relevant(ListLine line, IReadOnlyList<ReleaseCandidate> results)
    {
        var artistKey = TextNormalizer.LooseKey(line.Artist!);
        var titleKey = TextNormalizer.LooseKey(line.Title!);
        return results
            .Where(c => TextNormalizer.LooseKey(c.Title) == titleKey
                        && (TextNormalizer.LooseKey(c.ArtistDisplay) == artistKey
                            || TextNormalizer.LooseKey(c.ArtistDisplay).Contains(artistKey, StringComparison.Ordinal)))
            .GroupBy(c => c.Key)
            .Select(g => g.First())
            .ToList();
    }
}
