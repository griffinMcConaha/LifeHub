using System.Globalization;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.MediaVault.Library;

public enum CoverRepairOutcome
{
    AlreadyHasCover,
    Fetched,
    /// <summary>The release isn't linked to a source we can ask (or that source is unavailable).</summary>
    NoSource,
    /// <summary>The source has no cover for this release.</summary>
    NoCoverAtSource,
    Failed,
}

/// <summary>
/// Downloads covers that failed when a record was added (a site was down, a timeout). Asks the
/// release's own source for its cover URLs again, then stores the image once, like on add.
/// </summary>
public sealed partial class CoverRepair(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    IEnumerable<IMetadataSource> sources,
    IImageFetcher images,
    IMediaStorage storage,
    ILogger<CoverRepair> logger)
{
    /// <summary>At most this many per scheduled run, so a long outage never turns into a burst.</summary>
    public const int BatchSize = 40;

    public async Task<CoverRepairOutcome> RetryAsync(int releaseId, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var release = await db.Releases.FirstOrDefaultAsync(r => r.Id == releaseId, cancellationToken);
        if (release is null || release.CoverPath is not null) return CoverRepairOutcome.AlreadyHasCover;

        // Discogs first when it's usable (its images are what the owner sees on Discogs), else MusicBrainz.
        var candidates = new List<(IMetadataSource Source, string Id)>();
        foreach (var s in sources.Where(s => s.IsAvailable))
        {
            if (s.Source == LookupSource.Discogs && release.DiscogsReleaseId is { } d) candidates.Insert(0, (s, d.ToString(CultureInfo.InvariantCulture)));
            if (s.Source == LookupSource.MusicBrainz && release.MusicBrainzReleaseId is { } m) candidates.Add((s, m.ToString()));
        }
        if (candidates.Count == 0) return CoverRepairOutcome.NoSource;

        var sawCover = false;
        foreach (var (source, id) in candidates)
        {
            try
            {
                var details = await source.GetDetailsAsync(id, cancellationToken);
                if (details is null) continue;
                var choice = await CoverUpgrade.ChooseAsync(details, sources.OfType<IMusicBrainzClient>().FirstOrDefault(), cancellationToken);
                if (choice is null) continue;
                sawCover = true;
                var large = await images.FetchAsync(choice.Large, cancellationToken);
                if (large is null) continue;
                var thumb = choice.Thumbnail is { } t ? await images.FetchAsync(t, cancellationToken) : null;
                release.CoverPath = await storage.SaveCoverAsync(release.Id, large, thumb, cancellationToken);
                release.MusicBrainzReleaseId ??= choice.MusicBrainzReleaseId;
                await db.SaveChangesAsync(cancellationToken);
                return CoverRepairOutcome.Fetched;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                LogFailed(logger, release.Id, source.Source, ex.Message);
            }
        }
        return sawCover ? CoverRepairOutcome.Failed : CoverRepairOutcome.NoCoverAtSource;
    }

    /// <summary>Tries the oldest coverless records first; samples are skipped (they draw their own).</summary>
    public async Task<int> RetryMissingAsync(CancellationToken cancellationToken = default)
    {
        List<int> ids;
        await using (var db = await dbFactory.CreateDbContextAsync(cancellationToken))
        {
            ids = await db.Releases
                .Where(r => r.CoverPath == null && !r.IsSample && (r.DiscogsReleaseId != null || r.MusicBrainzReleaseId != null))
                .OrderBy(r => r.Id).Take(BatchSize).Select(r => r.Id).ToListAsync(cancellationToken);
        }
        var fetched = 0;
        foreach (var id in ids)
            if (await RetryAsync(id, cancellationToken) == CoverRepairOutcome.Fetched) fetched++;
        if (ids.Count > 0) LogRun(logger, ids.Count, fetched);
        return fetched;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cover retry for release {ReleaseId} via {Source} failed: {Error}")]
    private static partial void LogFailed(ILogger logger, int releaseId, LookupSource source, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Cover retry: {Tried} records without a cover, {Fetched} fetched")]
    private static partial void LogRun(ILogger logger, int tried, int fetched);
}

/// <summary>Retries missing covers ten minutes after start-up, then once a day.</summary>
public sealed partial class CoverRepairService(CoverRepair repair, TimeProvider clock, ILogger<CoverRepairService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(10), clock, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await repair.RetryMissingAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, ex);
            }
            await Task.Delay(TimeSpan.FromDays(1), clock, stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Daily cover retry failed")]
    private static partial void LogFailed(ILogger logger, Exception ex);
}
