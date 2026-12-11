using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Core.Platform;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.MediaVault.Library;

/// <summary>A read-only snapshot of the collection for the library screen.</summary>
public sealed record LibrarySnapshot(
    IReadOnlyList<Release> Releases,
    IReadOnlyList<LibraryTile> Tiles,
    IReadOnlyList<Release> Wishlist,
    int MatchLaterCount,
    int CollectionTarget)
{
    public IEnumerable<Copy> Copies => Releases.SelectMany(r => r.Copies);
    public int RecordCount => Tiles.Count(t => t.Primary.MediaType == MediaType.Music && t.Primary.Format == ReleaseFormat.Vinyl);
    public int NeedsGradingCount => Copies.Count(c => c.NeedsGrading);
}

/// <summary>
/// Read side of MediaVault. A personal collection is hundreds of releases, not millions, so the
/// library is loaded whole (no tracking) and filtered, grouped and sorted in memory.
/// </summary>
public sealed class LibraryQueries(IDbContextFactory<LifeHubDbContext> dbFactory)
{
    public const int DefaultCollectionTarget = 85;

    public async Task<LibrarySnapshot> LoadAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var releases = await db.Releases.AsNoTracking().AsSplitQuery()
            .Include(r => r.Copies).ThenInclude(c => c.Loans)
            .Include(r => r.Artists).ThenInclude(a => a.Artist)
            .Include(r => r.Genres).ThenInclude(g => g.Genre)
            .Include(r => r.Media)
            .Include(r => r.Plays)
            .Include(r => r.PriceSnapshots)
            .Include(r => r.WishlistEntries)
            .ToListAsync(cancellationToken);
        // Back-references so Core services (valuation, CSV) can walk copy → release.
        foreach (var r in releases) foreach (var c in r.Copies) c.Release = r;

        var queue = await db.MatchQueue.CountAsync(m => m.Status == MatchStatus.Waiting, cancellationToken);
        var target = await GetCollectionTargetAsync(db, cancellationToken);
        var wishlist = releases.Where(r => r.WishlistEntries.Any(w => w.IsOpen)).ToList();
        return new LibrarySnapshot(releases, LibraryTiles.Build(releases), wishlist, queue, target);
    }

    /// <summary>Everything the detail view shows for one album group.</summary>
    public async Task<IReadOnlyList<Release>> LoadGroupAsync(string groupKey, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var query = db.Releases.AsNoTracking().AsSplitQuery()
            .Include(r => r.Copies).ThenInclude(c => c.RunoutReadings).ThenInclude(rr => rr.MatchedIdentifier)
            .Include(r => r.Copies).ThenInclude(c => c.Loans)
            .Include(r => r.Artists).ThenInclude(a => a.Artist)
            .Include(r => r.Genres).ThenInclude(g => g.Genre)
            .Include(r => r.Media).ThenInclude(m => m.Tracks)
            .Include(r => r.Identifiers)
            .Include(r => r.Plays)
            .Include(r => r.PriceSnapshots)
            .Include(r => r.WishlistEntries);
        var releases = groupKey.StartsWith("release:", StringComparison.Ordinal) && int.TryParse(groupKey[8..], out var id)
            ? await query.Where(r => r.Id == id).ToListAsync(cancellationToken)
            : await query.Where(r => r.GroupId == groupKey).ToListAsync(cancellationToken);
        foreach (var r in releases) foreach (var c in r.Copies) c.Release = r;
        return releases;
    }

    /// <summary>Every release with everything stored about it, for the JSON export.</summary>
    public async Task<IReadOnlyList<Release>> LoadForExportAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var releases = await db.Releases.AsNoTracking().AsSplitQuery()
            .Include(r => r.Copies).ThenInclude(c => c.Loans)
            .Include(r => r.Artists).ThenInclude(a => a.Artist)
            .Include(r => r.Genres).ThenInclude(g => g.Genre)
            .Include(r => r.Media).ThenInclude(m => m.Tracks)
            .Include(r => r.Identifiers)
            .Include(r => r.Plays)
            .Include(r => r.WishlistEntries)
            .ToListAsync(cancellationToken);
        foreach (var r in releases) foreach (var c in r.Copies) c.Release = r;
        return releases;
    }

    public async Task<HashSet<int>> FavoriteTrackIdsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return (await db.FavoriteTracks.Select(f => f.TrackId).ToListAsync(cancellationToken)).ToHashSet();
    }

    public async Task<IReadOnlyList<string>> ShelvesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.Copies.Where(c => c.Shelf != null).Select(c => c.Shelf!).Distinct().OrderBy(s => s).ToListAsync(cancellationToken);
    }

    public async Task<int> GetCollectionTargetAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await GetCollectionTargetAsync(db, cancellationToken);
    }

    private static async Task<int> GetCollectionTargetAsync(LifeHubDbContext db, CancellationToken ct)
    {
        var value = await db.AppSettings.Where(s => s.Key == SettingKeys.CollectionTarget).Select(s => s.Value).FirstOrDefaultAsync(ct);
        return int.TryParse(value, out var n) && n > 0 ? n : DefaultCollectionTarget;
    }
}
