using System.Globalization;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.MediaVault.Discogs;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.MediaVault.PriceWatch;

/// <summary>
/// Records and CDs: the lowest Discogs listing that the 6-hourly price check already stores for
/// wishlist releases (decision 050). Nothing extra is asked of Discogs.
/// </summary>
public sealed class DiscogsWatchSource(IDbContextFactory<LifeHubDbContext> dbFactory, IDiscogsClient discogs) : IPriceWatchSource
{
    public string Name => DiscogsSync.PriceSource;
    public IReadOnlyCollection<PriceWatchKind> Kinds { get; } = [PriceWatchKind.Record];
    public bool IsConfigured => discogs.HasToken;
    public string NotSetUp => "Record prices need the Discogs token on the server";

    public async Task<SourceResult> CheckAsync(Core.MediaVault.Entities.PriceWatch watch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(watch);
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var release = await db.Releases.AsNoTracking()
            .Where(r => r.Id == watch.ReleaseId)
            .Select(r => new
            {
                r.DiscogsReleaseId,
                Wanted = r.WishlistEntries.Any(w => w.BoughtAt == null),
                Owned = r.Copies.Any(),
                Low = r.PriceSnapshots.Where(p => p.Source == DiscogsSync.PriceSource && p.Low != null).OrderByDescending(p => p.CheckedAt)
                    .Select(p => new { p.Low, p.Currency, p.CheckedAt }).FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (release is null) return SourceResult.Missing("The record isn't in MediaVault any more");
        if (release.Owned) return SourceResult.Missing("You own a copy now");
        if (release.DiscogsReleaseId is not { } discogsId) return SourceResult.Missing("This pressing isn't on Discogs");
        if (!release.Wanted) return SourceResult.Missing("Put it back on the wishlist to check its price");
        if (release.Low is not { Low: { } low } snapshot) return SourceResult.Missing("Nobody is selling it on Discogs right now");
        return SourceResult.Found(new PriceQuote(low, snapshot.Currency, Name,
            "https://www.discogs.com/sell/release/" + discogsId.ToString(CultureInfo.InvariantCulture), "Lowest listing, any condition"));
    }
}
