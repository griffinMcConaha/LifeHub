using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.MediaVault.Lookup;

namespace LifeHub.Web.MediaVault;

public enum AddStep { Find, Pick, Runout, Copy, Done }

/// <summary>Helpers for the add screen that don't need the component.</summary>
public static class AddFlow
{
    /// <summary>The kinds in a set of results, in a fixed order, with how many of each.</summary>
    public static IReadOnlyList<(Core.MediaVault.MediaType Kind, int Count)> Kinds(IEnumerable<LookupMatch> results) =>
        [.. results.GroupBy(m => m.Candidate.MediaType).OrderBy(g => g.Key).Select(g => (g.Key, g.Count()))];

    /// <summary>The results of one kind; all of them when <paramref name="kind"/> is null.</summary>
    public static IReadOnlyList<LookupMatch> OfKind(IReadOnlyList<LookupMatch> results, Core.MediaVault.MediaType? kind) =>
        kind is { } k ? [.. results.Where(m => m.Candidate.MediaType == k)] : results;

    public static string KindLabel(Core.MediaVault.MediaType kind) => kind switch
    {
        Core.MediaVault.MediaType.Music => "Music",
        Core.MediaVault.MediaType.Book => "Books",
        Core.MediaVault.MediaType.Movie => "Films & TV",
        Core.MediaVault.MediaType.Game => "Games",
        _ => kind.ToString(),
    };

    /// <summary>
    /// Runout checking applies when the picked pressing is vinyl and it, or another pressing of the
    /// same album in the results, has matrix/runout identifiers on file.
    /// </summary>
    public static bool OffersRunoutCheck(ReleaseDetails picked) =>
        picked.Summary.Format == Core.MediaVault.ReleaseFormat.Vinyl
        && picked.Identifiers.Any(i => i.Type == Core.MediaVault.IdentifierType.MatrixRunout);

    /// <summary>The pressings to compare runouts against: same album, vinyl, from a source that lists runouts.</summary>
    public static IReadOnlyList<ReleaseCandidate> RunoutSiblings(ReleaseCandidate picked, IEnumerable<LookupMatch> results) =>
        results.Select(m => m.Candidate)
            .Where(c => c.Format == Core.MediaVault.ReleaseFormat.Vinyl && c.Source == LookupSource.Discogs)
            .Where(c => c.Key == picked.Key || (picked.GroupId is not null && c.GroupId == picked.GroupId))
            .DistinctBy(c => c.Key)
            .ToList();

    public static RunoutCandidate ToRunoutCandidate(ReleaseDetails details) => new(
        details.Summary.Key,
        details.Identifiers.Where(i => i.Type == Core.MediaVault.IdentifierType.MatrixRunout)
            .Select(i => new RunoutIdentifier(null, i.Value, i.Description)).ToList());

    public static string Describe(ReleaseCandidate c) =>
        string.Join(", ", new[] { c.LabelName, c.CatalogNumber, c.Country, c.Year?.ToString(System.Globalization.CultureInfo.InvariantCulture), c.FormatDisplay }
            .Where(s => !string.IsNullOrWhiteSpace(s)));

    public static string OwnershipNote(OwnershipResult o) => o.Kind switch
    {
        OwnershipKind.SameRelease => "You own this pressing. Adding it again adds another copy.",
        OwnershipKind.SameGroup => "You own another edition of this. It will join the same tile as another copy.",
        _ => "",
    };

    public static string SourceLabel(LookupSource s) => s switch
    {
        LookupSource.MusicBrainz => "MusicBrainz",
        LookupSource.OpenLibrary => "Open Library",
        LookupSource.Tmdb => "TMDB",
        LookupSource.UpcItemDb => "UPCitemdb (games)",
        _ => "Discogs",
    };

    public static string StatusText(SourceStatus s) => s.State switch
    {
        SourceState.Searching => "Searching…",
        SourceState.Found => s.Count == 1 ? "1 result" : $"{s.Count} results",
        SourceState.NothingFound => "Nothing found",
        SourceState.Unavailable => s.Message ?? "Not configured",
        _ => s.Message ?? "Failed",
    };
}
