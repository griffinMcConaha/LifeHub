using System.Globalization;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.Platform;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;
using LifeHub.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.MediaVault.Discogs;

public enum PushOutcome
{
    /// <summary>The owner hasn't turned "Add new records to my Discogs collection" on.</summary>
    Off,
    /// <summary>No token or username on the server.</summary>
    NotConfigured,
    /// <summary>The release has no Discogs id (found on MusicBrainz only), or it's a sample.</summary>
    NotOnDiscogs,
    /// <summary>The copy came from Discogs or was pushed before.</summary>
    AlreadyThere,
    Pushed,
    Failed,
}

public sealed record PriceRefreshResult(int Checked, int WithPrices, int Failed);

/// <summary>Keeps LifeHub and the owner's Discogs account in step: pushing new copies (opt-in) and checking prices.</summary>
public sealed partial class DiscogsSync(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    IDiscogsClient discogs,
    PlatformSettings settings,
    IOptions<LifeHubOptions> options,
    TimeProvider clock,
    ILogger<DiscogsSync> logger)
{
    public const string PriceSource = "Discogs";
    /// <summary>
    /// Discogs' API terms don't allow showing its data more than 6 hours older than the site,
    /// so prices are checked this often. See docs/decisions.md (decision 050, Discogs data age).
    /// </summary>
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromHours(6);

    /// <summary>
    /// After the owner adds a copy: if they opted in, add the release to their Discogs collection
    /// and remember the instance id, so the same copy is never sent twice.
    /// </summary>
    public async Task<PushOutcome> PushAsync(int copyId, CancellationToken cancellationToken = default)
    {
        if (!await settings.GetPushToDiscogsAsync(cancellationToken)) return PushOutcome.Off;
        // The offline sample catalog sends nothing anywhere, so never claim a push happened.
        if (options.Value.UseFakeClients || !discogs.HasToken || discogs.ConfiguredUsername is null) return PushOutcome.NotConfigured;

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var copy = await db.Copies.Include(c => c.Release).FirstOrDefaultAsync(c => c.Id == copyId, cancellationToken);
        if (copy?.Release is not { DiscogsReleaseId: { } releaseId, IsSample: false }) return PushOutcome.NotOnDiscogs;
        if (copy.DiscogsInstanceId is not null || copy.Source == CopySource.DiscogsImport) return PushOutcome.AlreadyThere;

        try
        {
            var instance = await discogs.AddToCollectionAsync(releaseId, cancellationToken);
            if (instance is null) return PushOutcome.Failed;
            copy.DiscogsInstanceId = instance;
            await db.SaveChangesAsync(cancellationToken);
            return PushOutcome.Pushed;
        }
        catch (HttpRequestException ex)
        {
            LogPushFailed(logger, releaseId, ex.Message);
            return PushOutcome.Failed;
        }
    }

    /// <summary>
    /// Records the lowest listing and suggested prices for every release the owner has or wants.
    /// Prices are observations with a date, never computed here: the value shown is worked out
    /// from them when it's displayed. Only the newest check is kept: each one replaces the
    /// release's earlier Discogs prices, and prices for releases no longer owned or wanted are
    /// dropped, because Discogs' terms ask apps not to keep its data longer than needed.
    /// </summary>
    public async Task<PriceRefreshResult> RefreshPricesAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (!discogs.HasToken)
        {
            await settings.SetAsync(SettingKeys.PriceRefreshStatus, "Skipped: no Discogs token", cancellationToken);
            return new PriceRefreshResult(0, 0, 0);
        }

        List<(int Id, int DiscogsId)> releases;
        await using (var db = await dbFactory.CreateDbContextAsync(cancellationToken))
        {
            releases = (await db.Releases
                .Where(r => r.DiscogsReleaseId != null && !r.IsSample && (r.Copies.Any() || r.WishlistEntries.Any(w => w.BoughtAt == null)))
                .OrderBy(r => r.Id)
                .Select(r => new { r.Id, r.DiscogsReleaseId })
                .ToListAsync(cancellationToken))
                .Select(r => (r.Id, r.DiscogsReleaseId!.Value)).ToList();

            // Prices for records that are no longer owned or wanted aren't needed any more.
            var checking = releases.Select(r => r.Id).ToList();
            await db.PriceSnapshots
                .Where(p => p.Source == PriceSource && !checking.Contains(p.ReleaseId) && !p.Release!.IsSample)
                .ExecuteDeleteAsync(cancellationToken);
        }

        int withPrices = 0, failed = 0;
        foreach (var (id, discogsId) in releases)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var stats = await discogs.GetMarketStatsAsync(discogsId, cancellationToken);
                var suggestions = await discogs.GetPriceSuggestionsAsync(discogsId, cancellationToken);
                var snapshots = new List<PriceSnapshot>();
                if (stats?.LowestPrice is { } low)
                    snapshots.Add(new PriceSnapshot { ReleaseId = id, Source = PriceSource, Low = low, Currency = stats.Currency ?? "USD", CheckedAt = now });
                snapshots.AddRange(suggestions.Select(s => new PriceSnapshot { ReleaseId = id, Source = PriceSource, Condition = s.Condition, Suggested = s.Value, Currency = s.Currency, CheckedAt = now }));

                // The newest check replaces the earlier ones, even when it found nothing:
                // an old lowest listing would otherwise be shown after it sold.
                await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
                db.PriceSnapshots.RemoveRange(await db.PriceSnapshots.Where(p => p.ReleaseId == id && p.Source == PriceSource).ToListAsync(cancellationToken));
                db.PriceSnapshots.AddRange(snapshots);
                foreach (var wish in await db.WishlistEntries.Where(w => w.ReleaseId == id && w.BoughtAt == null).ToListAsync(cancellationToken))
                    wish.CheckedAt = now;
                await db.SaveChangesAsync(cancellationToken);
                if (snapshots.Count > 0) withPrices++;
            }
            catch (HttpRequestException ex)
            {
                failed++;
                LogPriceFailed(logger, discogsId, ex.Message);
            }
        }

        await settings.SetAsync(SettingKeys.PriceRefreshLastRun, now.ToString("O", CultureInfo.InvariantCulture), cancellationToken);
        await settings.SetAsync(SettingKeys.PriceRefreshStatus,
            failed == 0 ? $"Checked {releases.Count} records" : $"Checked {releases.Count} records, {failed} failed", cancellationToken);
        LogRefreshed(logger, releases.Count, withPrices, failed);
        return new PriceRefreshResult(releases.Count, withPrices, failed);
    }

    /// <summary>When the next check is due: now if it never ran or is overdue.</summary>
    public static TimeSpan DelayUntilNext(DateTime? lastRunUtc, DateTime nowUtc) =>
        lastRunUtc is { } last && last + RefreshEvery > nowUtc ? last + RefreshEvery - nowUtc : TimeSpan.Zero;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Adding Discogs release {ReleaseId} to the collection failed: {Error}")]
    private static partial void LogPushFailed(ILogger logger, int releaseId, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Price check for Discogs release {ReleaseId} failed: {Error}")]
    private static partial void LogPriceFailed(ILogger logger, int releaseId, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Prices checked for {Count} records ({WithPrices} with prices, {Failed} failed)")]
    private static partial void LogRefreshed(ILogger logger, int count, int withPrices, int failed);
}
