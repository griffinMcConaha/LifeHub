namespace LifeHub.Core.MediaVault.Entities;

/// <summary>One specific pressing or edition. Pressings of one album share a <see cref="GroupId"/>.</summary>
public class Release
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public MediaType MediaType { get; set; } = MediaType.Music;
    public ReleaseFormat Format { get; set; } = ReleaseFormat.Vinyl;
    /// <summary>Games only: the platform ("Switch", "PS5"). See docs/decisions.md.</summary>
    public string? Platform { get; set; }
    public int? Year { get; set; }
    public string? Country { get; set; }
    public string? LabelName { get; set; }
    public string? CatalogNumber { get; set; }
    public string? Barcode { get; set; }
    /// <summary>Relative path under covers storage, without size suffix. Null until downloaded.</summary>
    public string? CoverPath { get; set; }
    public Guid? MusicBrainzReleaseId { get; set; }
    public int? DiscogsReleaseId { get; set; }
    /// <summary>
    /// Album-level grouping key: "discogs-master:123" or "mb-group:&lt;guid&gt;". MusicBrainz
    /// releases use the Discogs master when their release group links to one, so pressings
    /// found through either source roll up together.
    /// </summary>
    public string? GroupId { get; set; }
    /// <summary>Format descriptions and edition notes, e.g. "180g, Reissue".</summary>
    public string? Notes { get; set; }
    public bool IsSample { get; set; }
    public DateTime CreatedAt { get; set; }

    public List<ReleaseArtist> Artists { get; set; } = [];
    public List<ReleaseGenre> Genres { get; set; } = [];
    public List<ReleaseIdentifier> Identifiers { get; set; } = [];
    public List<Medium> Media { get; set; } = [];
    public List<Copy> Copies { get; set; } = [];
    public List<Play> Plays { get; set; } = [];
    public List<PriceSnapshot> PriceSnapshots { get; set; } = [];
    public List<WishlistEntry> WishlistEntries { get; set; } = [];

    /// <summary>Tile/grouping key: the album group, or this release on its own.</summary>
    public string GroupKey => GroupId ?? $"release:{Id}";

    public string ArtistDisplay => string.Join(", ", Artists
        .Where(a => a.Role is ArtistRole.Primary or ArtistRole.Author or ArtistRole.Developer)
        .OrderBy(a => a.Order)
        .Select(a => a.Artist?.Name)
        .Where(n => n is not null));
}
