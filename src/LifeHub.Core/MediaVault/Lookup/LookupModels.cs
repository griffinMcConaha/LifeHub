namespace LifeHub.Core.MediaVault.Lookup;

public enum LookupSource
{
    MusicBrainz,
    Discogs,
    /// <summary>Books, by ISBN or title. Open Library needs no key.</summary>
    OpenLibrary,
    /// <summary>Films and TV, by title. Needs a free TMDB API read token.</summary>
    Tmdb,
    /// <summary>Video games by barcode or title, from the free UPCitemdb lookup (no key, about 100 a day).</summary>
    UpcItemDb,
}

/// <summary>A release as an external source describes it, in search results.</summary>
public sealed record ReleaseCandidate
{
    public required LookupSource Source { get; init; }
    /// <summary>MusicBrainz release MBID or Discogs release id, as text.</summary>
    public required string SourceId { get; init; }
    public required string Title { get; init; }
    public required string ArtistDisplay { get; init; }
    public string? LabelName { get; init; }
    public string? CatalogNumber { get; init; }
    /// <summary>Human format line, e.g. "2 × Vinyl, LP, Album, Reissue, 180g".</summary>
    public string? FormatDisplay { get; init; }
    public ReleaseFormat Format { get; init; } = ReleaseFormat.Vinyl;
    public MediaType MediaType { get; init; } = MediaType.Music;
    /// <summary>Games: "PS5", "Switch" and so on.</summary>
    public string? Platform { get; init; }
    public string? Country { get; init; }
    public int? Year { get; init; }
    public string? Barcode { get; init; }
    public Uri? ThumbnailUrl { get; init; }
    public string? GroupId { get; init; }
    /// <summary>Number of physical discs, when the source says (for "2LP" badges).</summary>
    public int? MediumCount { get; init; }

    public Guid? MusicBrainzReleaseId => Source == LookupSource.MusicBrainz && Guid.TryParse(SourceId, out var g) ? g : null;
    public int? DiscogsReleaseId => Source == LookupSource.Discogs && int.TryParse(SourceId, out var i) ? i : null;

    public string Key => $"{Source}:{SourceId}";
}

public sealed record ArtistCredit(string Name, string? SortName, Guid? MusicBrainzId, int? DiscogsId, ArtistRole Role = ArtistRole.Primary);

public sealed record IdentifierInfo(IdentifierType Type, string Value, string? Description);

public sealed record TrackInfo(string Position, string Title, int? LengthSeconds);

public sealed record MediumInfo(int Number, string Format, IReadOnlyList<TrackInfo> Tracks);

/// <summary>Full release data, enough to create a <c>Release</c> with media, tracks and identifiers.</summary>
public sealed record ReleaseDetails
{
    public required ReleaseCandidate Summary { get; init; }
    public IReadOnlyList<ArtistCredit> Artists { get; init; } = [];
    public IReadOnlyList<string> Genres { get; init; } = [];
    public IReadOnlyList<IdentifierInfo> Identifiers { get; init; } = [];
    public IReadOnlyList<MediumInfo> Media { get; init; } = [];
    /// <summary>Format descriptions and notes ("180g", "Reissue").</summary>
    public string? Notes { get; init; }
    public Uri? CoverThumbnailUrl { get; init; }
    public Uri? CoverLargeUrl { get; init; }
    /// <summary>The other source's id when this one cross-references it (MusicBrainz → Discogs).</summary>
    public int? DiscogsReleaseId { get; init; }
    public Guid? MusicBrainzReleaseId { get; init; }
}
