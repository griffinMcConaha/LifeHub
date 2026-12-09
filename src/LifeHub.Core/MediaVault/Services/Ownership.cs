using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

/// <summary>Identity of something about to be added, from any add method.</summary>
public sealed record IncomingRelease(int? DiscogsReleaseId, Guid? MusicBrainzReleaseId, string? GroupId);

public enum OwnershipKind
{
    /// <summary>Nothing like it is owned: create a release and a copy.</summary>
    New,
    /// <summary>This exact release (pressing) is already in the library: add another copy to it.</summary>
    SameRelease,
    /// <summary>A different pressing of an owned album: new release, same library tile.</summary>
    SameGroup,
}

public sealed record OwnershipResult(OwnershipKind Kind, Release? ExistingRelease)
{
    /// <summary>
    /// True when the album is already on the shelf, so the UI says "this adds another copy".
    /// A release known only from the wishlist matches exactly but isn't owned yet.
    /// </summary>
    public bool AddsAnotherCopy => Kind == OwnershipKind.SameGroup
        || (Kind == OwnershipKind.SameRelease && ExistingRelease!.Copies.Count > 0);
}

/// <summary>
/// Decides whether an incoming release duplicates one already in the library. Every add method
/// (scan, Discogs import, pasted list) goes through this, so the library never gets a second
/// tile for an album it already has.
/// </summary>
public static class Ownership
{
    public static OwnershipResult Resolve(IncomingRelease incoming, IEnumerable<Release> library)
    {
        ArgumentNullException.ThrowIfNull(incoming);
        ArgumentNullException.ThrowIfNull(library);
        var releases = library as IReadOnlyCollection<Release> ?? library.ToList();

        var exact = releases.FirstOrDefault(r =>
            (incoming.DiscogsReleaseId is not null && r.DiscogsReleaseId == incoming.DiscogsReleaseId)
            || (incoming.MusicBrainzReleaseId is not null && r.MusicBrainzReleaseId == incoming.MusicBrainzReleaseId));
        if (exact is not null) return new OwnershipResult(OwnershipKind.SameRelease, exact);

        if (!string.IsNullOrWhiteSpace(incoming.GroupId))
        {
            var group = releases.FirstOrDefault(r => r.Copies.Count > 0 && string.Equals(r.GroupId, incoming.GroupId, StringComparison.OrdinalIgnoreCase));
            if (group is not null) return new OwnershipResult(OwnershipKind.SameGroup, group);
        }
        return new OwnershipResult(OwnershipKind.New, null);
    }

    /// <summary>
    /// Adds a copy to a release and closes any open wishlist entry for it, so buying something
    /// from the wishlist needs no retyping.
    /// </summary>
    public static Copy AddCopy(Release release, Copy copy, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(release);
        ArgumentNullException.ThrowIfNull(copy);
        copy.Release = release;
        if (release.Id != 0) copy.ReleaseId = release.Id;
        if (copy.AddedAt == default) copy.AddedAt = now;
        release.Copies.Add(copy);
        foreach (var entry in release.WishlistEntries.Where(w => w.IsOpen))
        {
            entry.BoughtAt = now;
        }
        return copy;
    }
}
