using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.MediaVault.Seed;
using LifeHub.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Platform;

/// <summary>
/// The public demo starts every day from the same sample library: whatever visitors added,
/// logged or deleted is wiped at <see cref="ResetTimeUtc"/> and the samples are seeded again.
/// Only ever registered when demo mode is on.
/// </summary>
public sealed partial class DemoReset(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    SampleData sampleData,
    LifeOs.LifeOsSampleData lifeOsSample,
    Cavs.CavsSampleData cavsSample,
    Closet.ClosetSampleData closetSample,
    IOptions<LifeHubOptions> options,
    ILogger<DemoReset> logger)
{
    public static readonly TimeSpan ResetTimeUtc = TimeSpan.FromHours(3);

    public static DateTime NextRunUtc(DateTime nowUtc)
    {
        var today = nowUtc.Date + ResetTimeUtc;
        return nowUtc < today ? today : today.AddDays(1);
    }

    public async Task ResetAsync(CancellationToken cancellationToken = default)
    {
        if (!options.Value.Demo) throw new InvalidOperationException("The demo reset only runs in demo mode.");

        await using (var db = await dbFactory.CreateDbContextAsync(cancellationToken))
        {
            await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
            // Children before parents, so this works whatever the cascade rules are.
            await db.FavoriteTracks.ExecuteDeleteAsync(cancellationToken);
            await db.StreamedTracks.ExecuteDeleteAsync(cancellationToken);
            await db.GamePlaytimes.ExecuteDeleteAsync(cancellationToken);
            await db.SpotifyTopItems.ExecuteDeleteAsync(cancellationToken);
            await db.SpotifySavedAlbums.ExecuteDeleteAsync(cancellationToken);
            await db.Plays.ExecuteDeleteAsync(cancellationToken);
            await db.CopyRunoutReadings.ExecuteDeleteAsync(cancellationToken);
            await db.PriceSnapshots.ExecuteDeleteAsync(cancellationToken);
            await db.ShelfSessions.ExecuteDeleteAsync(cancellationToken);
            await db.Copies.ExecuteDeleteAsync(cancellationToken);
            await db.WishlistEntries.ExecuteDeleteAsync(cancellationToken);
            await db.MatchQueue.ExecuteDeleteAsync(cancellationToken);
            await db.Tracks.ExecuteDeleteAsync(cancellationToken);
            await db.Media.ExecuteDeleteAsync(cancellationToken);
            await db.ReleaseIdentifiers.ExecuteDeleteAsync(cancellationToken);
            await db.ReleaseGenres.ExecuteDeleteAsync(cancellationToken);
            await db.ReleaseArtists.ExecuteDeleteAsync(cancellationToken);
            await db.Releases.ExecuteDeleteAsync(cancellationToken);
            await db.Genres.ExecuteDeleteAsync(cancellationToken);
            await db.Artists.ExecuteDeleteAsync(cancellationToken);
            await db.CollectionTags.ExecuteDeleteAsync(cancellationToken);
            await db.ApiTokens.ExecuteDeleteAsync(cancellationToken);
            await db.AppSettings.ExecuteDeleteAsync(cancellationToken);
            await lifeOsSample.ClearAsync(db, cancellationToken);
            await db.CavsEvents.ExecuteDeleteAsync(cancellationToken);
            await db.CavsGames.ExecuteDeleteAsync(cancellationToken);
            await db.ClothingWears.ExecuteDeleteAsync(cancellationToken);
            await db.ClothingItems.ExecuteDeleteAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }

        // Covers and photos only: the data-protection keys stay, so visitors stay signed in.
        foreach (var folder in new[] { "covers", "photos" })
        {
            var path = Path.Combine(options.Value.StoragePath, folder);
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }

        await sampleData.SeedAsync(demo: true, cancellationToken);
        await lifeOsSample.SeedAsync(cancellationToken);
        await cavsSample.SeedAsync(cancellationToken);
        await closetSample.SeedAsync(cancellationToken);
        LogReset(logger);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Demo reset: sample library restored")]
    private static partial void LogReset(ILogger logger);
}

/// <summary>Runs <see cref="DemoReset"/> once a day.</summary>
public sealed partial class DemoResetService(DemoReset reset, MediaVault.Streaming.StreamingSync streaming, TimeProvider clock, ILogger<DemoResetService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = clock.GetUtcNow().UtcDateTime;
            await Task.Delay(DemoReset.NextRunUtc(now) - now, clock, stoppingToken);
            try
            {
                await reset.ResetAsync(stoppingToken);
                // The reset wipes the sample Spotify connection and listening history. Put them back now,
                // not at the next half-hourly sync, so the streaming page isn't empty in between.
                await streaming.RestoreDemoListenerAsync(stoppingToken);
                await streaming.SyncSpotifyAsync(stoppingToken);
                await streaming.SyncSteamAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Demo reset failed; trying again tomorrow")]
    private static partial void LogFailed(ILogger logger, Exception ex);
}
