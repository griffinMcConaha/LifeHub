using System.Globalization;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Core.MediaVault.Streaming;
using LifeHub.Core.Platform;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.MediaVault.External;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.MediaVault.Streaming;

public sealed record SpotifySyncResult(int NewTracks, int AlbumPlays, int TopItems, int SavedAlbums, IReadOnlyList<string> Problems);

public sealed record SteamSyncResult(int Games, int Changed, int GamePlays, string? Problem);

/// <summary>
/// Pulls Spotify and Steam into LifeHub (decision 041). Each part stands alone: one endpoint
/// refusing (Spotify limits what personal apps may call) doesn't stop the rest.
/// </summary>
public sealed partial class StreamingSync(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    ISpotifyClient spotify,
    ISteamClient steam,
    SpotifyAccount account,
    LibraryQueries queries,
    LibraryEditor editor,
    PlatformSettings settings,
    TimeProvider clock,
    ILogger<StreamingSync> logger)
{
    public const int SavedAlbumLimit = 500;

    private readonly SemaphoreSlim _spotifyGate = new(1, 1);
    private readonly SemaphoreSlim _steamGate = new(1, 1);

    public bool SteamConfigured => steam.IsConfigured;

    /// <summary>
    /// The demo's sample listener is always connected, with its Steam history. Called by the sync loop
    /// and straight after the nightly reset, which wipes both, so the streaming page never sits empty.
    /// </summary>
    public async Task RestoreDemoListenerAsync(CancellationToken cancellationToken = default)
    {
        if (!await account.IsConnectedAsync(cancellationToken))
        {
            await account.ConnectAsync(External.Fakes.FakeSpotifyClient.FakeCode, new Uri("https://demo.invalid/settings/spotify/callback"), cancellationToken);
        }
        await SeedSteamHistoryAsync(External.Fakes.FakeSteamClient.TotalsAt, 35, cancellationToken);
    }

    public async Task<SpotifySyncResult?> SyncSpotifyAsync(CancellationToken cancellationToken = default)
    {
        await _spotifyGate.WaitAsync(cancellationToken);
        try
        {
            var token = await account.AccessTokenAsync(cancellationToken);
            if (token is null) return null;
            var problems = new List<string>();
            int newTracks = 0, albumPlays = 0, top = 0, saved = 0;

            await Part("Recently played", problems, async () =>
            {
                newTracks = await StoreRecentAsync(token, cancellationToken);
                albumPlays = await CountListensAsync(cancellationToken);
            });
            await Part("Top artists and tracks", problems, async () => top = await StoreTopAsync(token, cancellationToken));
            await Part("Saved albums", problems, async () => saved = await StoreSavedAsync(token, cancellationToken));

            var now = clock.GetUtcNow().UtcDateTime;
            await settings.SetAsync(SettingKeys.SpotifyLastSync, now.ToString("O", CultureInfo.InvariantCulture), cancellationToken);
            if (problems.Count == 0) await settings.DeleteAsync(SettingKeys.SpotifyStatus, cancellationToken);
            else await settings.SetAsync(SettingKeys.SpotifyStatus, string.Join(" ", problems), cancellationToken);
            return new SpotifySyncResult(newTracks, albumPlays, top, saved, problems);
        }
        finally
        {
            _spotifyGate.Release();
        }
    }

    public async Task<SteamSyncResult?> SyncSteamAsync(CancellationToken cancellationToken = default)
    {
        if (!steam.IsConfigured) return null;
        await _steamGate.WaitAsync(cancellationToken);
        try
        {
            SteamSyncResult result;
            try
            {
                var games = await steam.OwnedGamesAsync(cancellationToken);
                result = games.Count == 0
                    ? new SteamSyncResult(0, 0, 0, "Steam returned no games. In Steam's privacy settings, set Game details to Public.")
                    : await StoreSteamAsync(games, cancellationToken);
            }
            catch (HttpRequestException ex)
            {
                LogPartFailed(logger, "Steam", ex);
                result = new SteamSyncResult(0, 0, 0, ex.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized
                    ? "Steam refused the Web API key. Check Steam:ApiKey."
                    : "Couldn't reach Steam just now. LifeHub tries again in a few hours.");
            }
            await settings.SetAsync(SettingKeys.SteamLastSync, clock.GetUtcNow().UtcDateTime.ToString("O", CultureInfo.InvariantCulture), cancellationToken);
            if (result.Problem is null) await settings.DeleteAsync(SettingKeys.SteamStatus, cancellationToken);
            else await settings.SetAsync(SettingKeys.SteamStatus, result.Problem, cancellationToken);
            return result;
        }
        finally
        {
            _steamGate.Release();
        }
    }

    // ---------- Spotify ----------

    private async Task<int> StoreRecentAsync(string token, CancellationToken cancellationToken)
    {
        // The last 50 are always asked for: the unique (track, time) pair drops the overlap.
        var played = await spotify.RecentlyPlayedAsync(token, null, cancellationToken);
        if (played.Count == 0) return 0;
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var since = played.Min(p => p.PlayedAtUtc);
        var known = (await db.StreamedTracks.Where(t => t.PlayedAt >= since).Select(t => new { t.SpotifyTrackId, t.PlayedAt }).ToListAsync(cancellationToken))
            .Select(t => (t.SpotifyTrackId, t.PlayedAt)).ToHashSet();
        var added = 0;
        foreach (var p in played.Where(p => !known.Contains((p.TrackId, p.PlayedAtUtc))).DistinctBy(p => (p.TrackId, p.PlayedAtUtc)))
        {
            db.StreamedTracks.Add(new StreamedTrack
            {
                PlayedAt = p.PlayedAtUtc, SpotifyTrackId = p.TrackId, TrackName = Cap(p.TrackName), AlbumName = Cap(p.AlbumName),
                SpotifyAlbumId = p.AlbumId, ArtistName = Cap(p.ArtistName), DurationMs = p.DurationMs, AlbumTrackCount = p.AlbumTrackCount,
            });
            added++;
        }
        await db.SaveChangesAsync(cancellationToken);
        return added;
    }

    /// <summary>Judges every settled sitting not judged yet; a listen of a record on the shelf logs a Spotify play.</summary>
    internal async Task<int> CountListensAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var open = await db.StreamedTracks.Where(t => !t.Counted).ToListAsync(cancellationToken);
        if (open.Count == 0) return 0;
        var tiles = (await queries.LoadAsync(cancellationToken)).Tiles;
        var plays = 0;
        foreach (var sitting in AlbumListens.Sittings(open).Where(s => AlbumListens.IsSettled(s, now)))
        {
            int? playId = null;
            if (sitting.IsListen && StreamingMatch.FindAlbum(tiles, sitting.AlbumName, sitting.ArtistName) is { } tile)
            {
                var release = tile.Releases.FirstOrDefault(r => StreamingMatch.IsAlbum(r, sitting.AlbumName, sitting.ArtistName)) ?? tile.Primary;
                // No copy: a stream isn't the record coming off the shelf.
                playId = await editor.LogPlayAsync(release.Id, null, PlaySource.Spotify, sitting.StartedAt, cancellationToken);
                plays++;
            }
            foreach (var t in sitting.Tracks)
            {
                t.Counted = true;
                t.PlayId = playId;
            }
        }
        await db.SaveChangesAsync(cancellationToken);
        return plays;
    }

    private async Task<int> StoreTopAsync(string token, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var total = 0;
        foreach (var kind in Enum.GetValues<SpotifyTopKind>())
        {
            foreach (var range in Enum.GetValues<SpotifyTimeRange>())
            {
                var entries = await spotify.TopAsync(token, kind, range, cancellationToken);
                await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
                await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
                await db.SpotifyTopItems.Where(x => x.Kind == kind && x.Range == range).ExecuteDeleteAsync(cancellationToken);
                db.SpotifyTopItems.AddRange(entries.Select(e => new SpotifyTopItem
                {
                    Kind = kind, Range = range, Rank = e.Rank, SpotifyId = e.Id, Name = Cap(e.Name),
                    ArtistName = e.ArtistName is null ? null : Cap(e.ArtistName), AlbumName = e.AlbumName is null ? null : Cap(e.AlbumName),
                    Genres = e.Genres.Count == 0 ? null : Cap(string.Join(", ", e.Genres), 1000), SyncedAt = now,
                }));
                await db.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
                total += entries.Count;
            }
        }
        return total;
    }

    private async Task<int> StoreSavedAsync(string token, CancellationToken cancellationToken)
    {
        var albums = await spotify.SavedAlbumsAsync(token, SavedAlbumLimit, cancellationToken);
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.SpotifySavedAlbums.ExecuteDeleteAsync(cancellationToken);
        db.SpotifySavedAlbums.AddRange(albums.DistinctBy(a => a.AlbumId).Select(a => new SpotifySavedAlbum
        {
            SpotifyAlbumId = a.AlbumId, Name = Cap(a.Name), ArtistName = Cap(a.ArtistName), Year = a.Year, TrackCount = a.TrackCount, SavedAt = a.SavedAtUtc,
        }));
        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return albums.Count;
    }

    private async Task Part(string name, List<string> problems, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (SpotifyApiException ex)
        {
            LogPartFailed(logger, name, ex);
            problems.Add(ex.Forbidden
                ? $"{name}: Spotify doesn't allow this app to read it (403)."
                : $"{name}: Spotify answered {(int)ex.Status}; trying again next sync.");
        }
        catch (HttpRequestException ex)
        {
            LogPartFailed(logger, name, ex);
            problems.Add($"{name}: couldn't reach Spotify; trying again next sync.");
        }
    }

    // ---------- Steam ----------

    /// <summary>
    /// Demo only: stores a month of past Steam totals day by day, as if syncing had been running,
    /// so the sample shows daily playtime at once. Does nothing once any playtime is stored.
    /// </summary>
    public async Task SeedSteamHistoryAsync(Func<DateTime, IReadOnlyList<SteamOwnedGame>> totalsAt, int days, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(totalsAt);
        await using (var db = await dbFactory.CreateDbContextAsync(cancellationToken))
        {
            if (await db.GamePlaytimes.AnyAsync(cancellationToken)) return;
        }
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        for (var day = today.AddDays(-days); day < today; day = day.AddDays(1))
        {
            await StoreSteamAsync(totalsAt(day.ToDateTime(new TimeOnly(23, 59), DateTimeKind.Utc)), cancellationToken, day);
        }
    }

    private async Task<SteamSyncResult> StoreSteamAsync(IReadOnlyList<SteamOwnedGame> games, CancellationToken cancellationToken, DateOnly? asOf = null)
    {
        var realToday = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var today = asOf ?? realToday;
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var latest = (await db.GamePlaytimes.ToListAsync(cancellationToken))
            .GroupBy(r => r.SteamAppId)
            .ToDictionary(g => g.Key, g => g.OrderBy(r => r.Date).Last());
        var writes = GamePlaytimeDays.Plan(latest, games.Select(g => (g.AppId, g.Name, g.TotalMinutes)), today);
        foreach (var w in writes)
        {
            if (w.UpdateRowId is { } id)
            {
                var row = latest[w.SteamAppId];
                row.TotalMinutes = w.TotalMinutes;
                row.Name = Cap(w.Name);
            }
            else
            {
                db.GamePlaytimes.Add(new GamePlaytime { SteamAppId = w.SteamAppId, Name = Cap(w.Name), Date = today, TotalMinutes = w.TotalMinutes });
            }
        }
        await db.SaveChangesAsync(cancellationToken);

        // A day of a PC game on the shelf, once it reaches 15 minutes, logs one play.
        var tiles = (await queries.LoadAsync(cancellationToken)).Tiles;
        var plays = 0;
        var recent = await db.GamePlaytimes.Where(r => r.Date >= today.AddDays(-14)).ToListAsync(cancellationToken);
        var earlier = (await db.GamePlaytimes.Where(r => r.Date < today.AddDays(-14)).ToListAsync(cancellationToken))
            .GroupBy(r => r.SteamAppId).Select(g => g.OrderBy(r => r.Date).Last());
        foreach (var day in GamePlaytimeDays.Days(recent.Concat(earlier)).Where(d => d.Minutes >= GamePlaytimeDays.MinutesForAPlay))
        {
            var row = recent.Single(r => r.SteamAppId == day.SteamAppId && r.Date == day.Date);
            if (row.PlayId is { } existing)
            {
                // The day went on after its play was logged: keep its length current.
                var play = await db.Plays.FindAsync([existing], cancellationToken);
                if (play is not null && play.Minutes != Math.Min(day.Minutes, PlayTime.MaxMinutes)) play.Minutes = Math.Min(day.Minutes, PlayTime.MaxMinutes);
                continue;
            }
            if (StreamingMatch.FindGame(tiles, day.Name) is not { } tile) continue;
            var release = tile.Releases.First(r => StreamingMatch.IsPcPlatform(r.Platform));
            var at = day.Date == realToday ? clock.GetUtcNow().UtcDateTime : day.Date.ToDateTime(new TimeOnly(20, 0), DateTimeKind.Utc);
            row.PlayId = await editor.LogPlayAsync(release.Id, null, PlaySource.Steam, at, cancellationToken, Math.Min(day.Minutes, PlayTime.MaxMinutes));
            plays++;
        }
        await db.SaveChangesAsync(cancellationToken);
        return new SteamSyncResult(games.Count, writes.Count, plays, null);
    }

    private static string Cap(string value, int max = 500) => value.Length <= max ? value : value[..max];

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Part} sync failed")]
    private static partial void LogPartFailed(ILogger logger, string part, Exception ex);
}

/// <summary>Spotify every 30 minutes (it remembers only the last 50 tracks), Steam every 3 hours.</summary>
public sealed partial class StreamingSyncService(
    StreamingSync sync,
    Microsoft.Extensions.Options.IOptions<Options.LifeHubOptions> options,
    TimeProvider clock,
    ILogger<StreamingSyncService> logger) : Microsoft.Extensions.Hosting.BackgroundService
{
    public static readonly TimeSpan SpotifyEvery = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan SteamEvery = TimeSpan.FromHours(3);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(30), clock, stoppingToken);
        var nextSteam = DateTime.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (options.Value.Demo)
                {
                    await sync.RestoreDemoListenerAsync(stoppingToken);
                }
                await sync.SyncSpotifyAsync(stoppingToken);
                if (clock.GetUtcNow().UtcDateTime >= nextSteam)
                {
                    await sync.SyncSteamAsync(stoppingToken);
                    nextSteam = clock.GetUtcNow().UtcDateTime + SteamEvery;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, ex);
            }
            await Task.Delay(SpotifyEvery, clock, stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Streaming sync failed")]
    private static partial void LogFailed(ILogger logger, Exception ex);
}
