using System.Collections.Concurrent;
using LifeHub.Core.Insights;
using LifeHub.Core.MediaVault;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.Insights;

/// <summary>How one feed went on its last read, for the Roundup page.</summary>
public sealed record FeedStatus(string Url, DateTime AtUtc, int Stories, string? Problem);

/// <summary>
/// The hobby roundup (decision 086): reads your hobby feeds on your server, keeps three weeks of stories
/// and picks the ones that name something in your collections first. Only the feed addresses you list
/// are fetched; no account, name or collection detail leaves the server.
/// </summary>
public sealed partial class RoundupService(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    PlatformSettings settings,
    IHttpClientFactory http,
    TimeProvider clock,
    ILogger<RoundupService> logger)
{
    public const string ClientName = "roundup";
    public const string FeedsKey = "insights.roundup.feeds";
    public const int MaxBytes = 2 * 1024 * 1024;
    private readonly ConcurrentDictionary<string, FeedStatus> _status = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _running = new(1, 1);

    public DateTime? LastRefreshUtc { get; private set; }

    public IReadOnlyCollection<FeedStatus> Status => [.. _status.Values];

    /// <summary>Your feeds, or the starting list when you haven't changed it.</summary>
    public async Task<IReadOnlyList<RoundupFeed>> FeedsAsync(CancellationToken ct = default)
    {
        var raw = await settings.GetAsync(FeedsKey, ct);
        return raw is null ? HobbyRoundup.DefaultFeeds : HobbyRoundup.ParseFeeds(raw);
    }

    /// <summary>Saves the list (an empty list turns the roundup off) and returns what was kept.</summary>
    public async Task<IReadOnlyList<RoundupFeed>> SaveFeedsAsync(string? text, CancellationToken ct = default)
    {
        var feeds = HobbyRoundup.ParseFeeds(text);
        await settings.SetAsync(FeedsKey, HobbyRoundup.FormatFeeds(feeds), ct);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var keep = feeds.Select(f => f.Url).ToList();
        await db.RoundupItems.Where(i => !keep.Contains(i.Feed)).ExecuteDeleteAsync(ct);
        return feeds;
    }

    /// <summary>Puts the starting list back.</summary>
    public Task ResetFeedsAsync(CancellationToken ct = default) => settings.DeleteAsync(FeedsKey, ct);

    /// <summary>Reads every feed and keeps new stories. Returns how many were new.</summary>
    public async Task<int> RefreshAsync(CancellationToken ct = default)
    {
        await _running.WaitAsync(ct);
        try
        {
            var feeds = await FeedsAsync(ct);
            var now = clock.GetUtcNow().UtcDateTime;
            var added = 0;
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var known = (await db.RoundupItems.Select(i => i.Url).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
            foreach (var feed in feeds)
            {
                var (entries, problem) = await ReadAsync(feed.Url, ct);
                _status[feed.Url] = new FeedStatus(feed.Url, now, entries.Count, problem);
                foreach (var e in entries.Where(e => known.Add(e.Url)))
                {
                    db.RoundupItems.Add(new RoundupItem
                    {
                        Hobby = feed.Hobby, Feed = feed.Url, Title = e.Title, Url = e.Url,
                        PublishedAt = e.PublishedUtc, Summary = e.Summary, FetchedAt = now,
                    });
                    added++;
                }
            }
            await db.SaveChangesAsync(ct);
            var cutoff = now.AddDays(-HobbyRoundup.KeepDays);
            await db.RoundupItems.Where(i => i.FetchedAt < cutoff).ExecuteDeleteAsync(ct);
            LastRefreshUtc = now;
            LogRefreshed(logger, feeds.Count, added);
            return added;
        }
        finally { _running.Release(); }
    }

    private async Task<(IReadOnlyList<FeedEntry> Entries, string? Problem)> ReadAsync(string url, CancellationToken ct)
    {
        if (!HobbyRoundup.IsWebAddress(url)) return ([], "Only https feeds are read.");
        try
        {
            using var client = http.CreateClient(ClientName);
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode) return ([], $"The site answered {(int)response.StatusCode}.");
            if (response.Content.Headers.ContentLength > MaxBytes) return ([], "The feed is too large.");
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, ct)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > MaxBytes) return ([], "The feed is too large.");
            }
            var charset = response.Content.Headers.ContentType?.CharSet;
            var encoding = System.Text.Encoding.UTF8;
            try { if (!string.IsNullOrWhiteSpace(charset)) encoding = System.Text.Encoding.GetEncoding(charset.Trim('"')); }
            catch (ArgumentException) { }
            var entries = HobbyRoundup.Parse(encoding.GetString(buffer.ToArray()));
            return (entries, entries.Count == 0 ? "No stories could be read from it." : null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            LogFeedFailed(logger, ex.GetType().Name);
            return ([], "The feed couldn't be reached.");
        }
    }

    /// <summary>Today's roundup, from stories already read.</summary>
    public async Task<IReadOnlyList<(int Id, RoundupPick Pick)>> PicksAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var items = await db.RoundupItems.AsNoTracking().Where(i => !i.Dismissed).ToListAsync(ct);
        var interests = await InterestsAsync(db, ct);
        var byUrl = items.ToDictionary(i => i.Url, StringComparer.Ordinal);
        var picks = HobbyRoundup.Pick(items.Select(i => (i.Hobby, new FeedEntry(i.Title, i.Url, i.PublishedAt, i.Summary))), interests, clock.GetUtcNow().UtcDateTime);
        return [.. picks.Select(p => (byUrl[p.Entry.Url].Id, p))];
    }

    public async Task DismissAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.RoundupItems.Where(i => i.Id == id).ExecuteUpdateAsync(s => s.SetProperty(i => i.Dismissed, true), ct);
    }

    /// <summary>What LifeHub knows you're into: artists and authors you own, games you own, and what's on your wishlist.</summary>
    public async Task<IReadOnlyList<Interest>> InterestsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await InterestsAsync(db, ct);
    }

    private static async Task<IReadOnlyList<Interest>> InterestsAsync(LifeHubDbContext db, CancellationToken ct)
    {
        var releases = await db.Releases.AsNoTracking()
            .Where(r => !r.IsSample && (r.Copies.Any() || r.WishlistEntries.Any()))
            .Select(r => new
            {
                r.Title, r.MediaType, Owned = r.Copies.Any(),
                Artists = r.Artists.Where(a => a.Artist != null).Select(a => a.Artist!.Name).ToList(),
            })
            .ToListAsync(ct);
        var list = new List<Interest>();
        foreach (var r in releases)
        {
            var why = !r.Owned ? "on your wishlist" : r.MediaType switch
            {
                MediaType.Music => "on your shelf",
                MediaType.Game => "in your games",
                MediaType.Book => "in your books",
                _ => "in your collection",
            };
            foreach (var a in r.Artists) list.Add(new Interest(a, why));
            // Games and books are named by title in the news; albums mostly by artist.
            if (r.MediaType is MediaType.Game or MediaType.Book || !r.Owned) list.Add(new Interest(r.Title, why));
        }
        // Owned beats wishlist when a name is both.
        return [.. list.GroupBy(i => i.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.OrderBy(i => i.Why == "on your wishlist").First())];
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Roundup read {Feeds} feeds, {Added} new stories")]
    private static partial void LogRefreshed(ILogger logger, int feeds, int added);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A roundup feed couldn't be read ({Error})")]
    private static partial void LogFeedFailed(ILogger logger, string error);
}

/// <summary>Reads the roundup's feeds two minutes after start, then every six hours. Not in the demo.</summary>
public sealed partial class RoundupRefreshService(RoundupService roundup, TimeProvider clock, ILogger<RoundupRefreshService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(2), clock, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await roundup.RefreshAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { LogFailed(logger, ex); }
            await Task.Delay(TimeSpan.FromHours(6), clock, stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Refreshing the roundup failed")]
    private static partial void LogFailed(ILogger logger, Exception ex);
}
