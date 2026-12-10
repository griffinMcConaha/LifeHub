using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Core.MediaVault.Streaming;
using LifeHub.Core.Platform;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.MediaVault.Streaming;

public sealed record StreamingStatus(
    bool SpotifyConfigured, bool SpotifyConnected, string? SpotifyAccount, DateTime? SpotifyLastSync, string? SpotifyNote,
    bool SteamConfigured, DateTime? SteamLastSync, string? SteamNote,
    int TracksStored, int GamesTracked);

public sealed record AlbumListenSummary(string Album, string Artist, int Listens, string? OwnedGroupKey);

public sealed record SpotifyStats(
    int TracksLast30Days,
    int MinutesLast30Days,
    IReadOnlyList<AlbumListenSummary> TopAlbums,
    IReadOnlyDictionary<SpotifyTimeRange, IReadOnlyList<SpotifyTopItem>> TopArtists,
    IReadOnlyDictionary<SpotifyTimeRange, IReadOnlyList<SpotifyTopItem>> TopTracks,
    int SavedAlbums,
    int SavedOnShelf,
    IReadOnlyList<BuyNextHint> BuyNext)
{
    public bool IsEmpty => TracksLast30Days == 0 && TopArtists.Values.All(l => l.Count == 0) && SavedAlbums == 0;
}

public sealed record GameTime(string Name, int Minutes, DateOnly LastPlayed, string? OwnedGroupKey);

/// <summary>Sessions logged by hand (or by Shortcut) on games, for platforms with no sync.</summary>
public sealed record GameSessions(string Name, string? Platform, int Minutes, int Sessions, DateOnly LastPlayed, string GroupKey);

public sealed record SteamStats(int MinutesThisMonth, int MinutesLast30Days, IReadOnlyList<GameTime> Games, IReadOnlyList<GameSessions> HandLogged)
{
    public bool IsEmpty => Games.Count == 0;
}

/// <summary>What the Settings card and MediaVault Stats show about Spotify and Steam.</summary>
public sealed class StreamingQueries(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    ISpotifyClient spotify,
    ISteamClient steam,
    PlatformSettings settings,
    LibraryQueries library,
    TimeProvider clock)
{
    public async Task<StreamingStatus> StatusAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return new StreamingStatus(
            spotify.IsConfigured,
            await settings.GetAsync(SettingKeys.SpotifyRefreshToken, cancellationToken) is not null,
            await settings.GetAsync(SettingKeys.SpotifyAccountName, cancellationToken),
            await settings.GetDateAsync(SettingKeys.SpotifyLastSync, cancellationToken),
            await settings.GetAsync(SettingKeys.SpotifyStatus, cancellationToken),
            steam.IsConfigured,
            await settings.GetDateAsync(SettingKeys.SteamLastSync, cancellationToken),
            await settings.GetAsync(SettingKeys.SteamStatus, cancellationToken),
            await db.StreamedTracks.CountAsync(cancellationToken),
            await db.GamePlaytimes.Select(g => g.SteamAppId).Distinct().CountAsync(cancellationToken));
    }

    public async Task<SpotifyStats> SpotifyAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var month = await db.StreamedTracks.AsNoTracking().Where(t => t.PlayedAt >= now.AddDays(-30)).ToListAsync(cancellationToken);
        var quarter = await db.StreamedTracks.AsNoTracking().Where(t => t.PlayedAt >= now.AddDays(-90)).ToListAsync(cancellationToken);
        var top = await db.SpotifyTopItems.AsNoTracking().OrderBy(t => t.Rank).ToListAsync(cancellationToken);
        var saved = await db.SpotifySavedAlbums.AsNoTracking().ToListAsync(cancellationToken);

        var snapshot = await library.LoadAsync(cancellationToken);
        var shelf = snapshot.Tiles;
        var listens = AlbumListens.Sittings(quarter).Where(s => s.IsListen).ToList();
        var topAlbums = listens
            .Where(l => l.StartedAt >= now.AddDays(-30))
            .GroupBy(l => l.AlbumKey)
            .Select(g => new AlbumListenSummary(StreamingMatch.CleanTitle(g.First().AlbumName), g.First().ArtistName, g.Count(),
                StreamingMatch.FindAlbum(shelf, g.First().AlbumName, g.First().ArtistName)?.GroupKey))
            .OrderByDescending(a => a.Listens).ThenBy(a => a.Album, StringComparer.CurrentCultureIgnoreCase)
            .Take(6)
            .ToList();

        IReadOnlyDictionary<SpotifyTimeRange, IReadOnlyList<SpotifyTopItem>> ByRange(SpotifyTopKind kind) =>
            Enum.GetValues<SpotifyTimeRange>().ToDictionary(r => r, r => (IReadOnlyList<SpotifyTopItem>)top.Where(t => t.Kind == kind && t.Range == r).ToList());

        var known = shelf.SelectMany(t => t.Releases).Concat(snapshot.Wishlist).ToList();
        return new SpotifyStats(
            month.Count,
            (int)Math.Round(month.Sum(t => (long)t.DurationMs) / 60_000.0),
            topAlbums,
            ByRange(SpotifyTopKind.Artist),
            ByRange(SpotifyTopKind.Track),
            saved.Count,
            saved.Count(s => StreamingMatch.FindAlbum(shelf, s.Name, s.ArtistName) is not null),
            StreamingHints.BuyNext(listens, saved, top.Where(t => t.Range != SpotifyTimeRange.LongTerm), known));
    }

    /// <summary>Spotify signs for wishlist albums, by release id (listening in the last 90 days).</summary>
    public async Task<IReadOnlyDictionary<int, BuyNextHint>> WishlistSignalsAsync(IEnumerable<Release> wishlist, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(wishlist);
        var now = clock.GetUtcNow().UtcDateTime;
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var quarter = await db.StreamedTracks.AsNoTracking().Where(t => t.PlayedAt >= now.AddDays(-90)).ToListAsync(cancellationToken);
        var top = await db.SpotifyTopItems.AsNoTracking().Where(t => t.Kind == SpotifyTopKind.Track && t.Range != SpotifyTimeRange.LongTerm).ToListAsync(cancellationToken);
        var saved = await db.SpotifySavedAlbums.AsNoTracking().ToListAsync(cancellationToken);
        return StreamingHints.ForWishlist(AlbumListens.Sittings(quarter), saved, top, wishlist);
    }

    public async Task<SteamStats> SteamAsync(CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.GamePlaytimes.AsNoTracking().ToListAsync(cancellationToken);
        var days = GamePlaytimeDays.Days(rows);
        var last30 = days.Where(d => d.Date > today.AddDays(-30)).ToList();
        var shelf = (await library.LoadAsync(cancellationToken)).Tiles;
        var games = last30
            .GroupBy(d => d.SteamAppId)
            .Select(g => new GameTime(g.Last().Name, g.Sum(d => d.Minutes), g.Max(d => d.Date), StreamingMatch.FindGame(shelf, g.Last().Name)?.GroupKey))
            .OrderByDescending(g => g.Minutes)
            .ToList();
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var since = today.AddDays(-29).ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
        var handLogged = shelf
            .Where(t => t.Primary.MediaType == MediaType.Game)
            .Select(t => (Tile: t, Plays: t.Releases.SelectMany(r => r.Plays).Where(p => p.Minutes is not null && p.Source != PlaySource.Steam && p.PlayedAt >= since).ToList()))
            .Where(x => x.Plays.Count > 0)
            .Select(x => new GameSessions(x.Tile.Primary.Title, x.Tile.Primary.Platform, PlayTime.Total(x.Plays), x.Plays.Count,
                DateOnly.FromDateTime(x.Plays.Max(p => p.PlayedAt).ToLocalTime()), x.Tile.GroupKey))
            .OrderByDescending(g => g.Minutes)
            .ToList();
        return new SteamStats(days.Where(d => d.Date >= monthStart).Sum(d => d.Minutes), last30.Sum(d => d.Minutes), games, handLogged);
    }
}
