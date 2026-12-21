using System.Globalization;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Insights.Delivery;
using LifeHub.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Watch = LifeHub.Core.MediaVault.Entities.PriceWatch;

namespace LifeHub.Infrastructure.MediaVault.PriceWatch;

/// <summary>What the owner fills in to watch something.</summary>
public sealed record PriceWatchDraft(string Name, PriceWatchKind Kind, decimal TargetPrice, int? ReleaseId = null, string? SteamLink = null, string? SearchWords = null);

public sealed record PriceWatchRun(int Checked, int WithPrice, int Alerts, int Failed);

/// <summary>A wishlist record that can be watched.</summary>
public sealed record WatchableRecord(int ReleaseId, string Title, string Artist, decimal? Lowest, string Currency);

/// <summary>
/// The wishlist price watch (decision 084): what's watched, the 6-hourly check, and the alert when a
/// price drops to the target. Alerts go through the reminder channels (ntfy, email) and the
/// notifications panel. Nothing is ever bought.
/// </summary>
public sealed partial class PriceWatchService(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    IEnumerable<IPriceWatchSource> sources,
    IEnumerable<IReminderChannel> channels,
    IOptions<ReminderDeliveryOptions> delivery,
    PlatformSettings settings,
    TimeProvider clock,
    ILogger<PriceWatchService> logger)
{
    public const string LastRunKey = "mediavault.priceWatchLastRun";
    public const string PagePath = "/media/price-watch";
    public static readonly TimeSpan CheckEvery = TimeSpan.FromHours(6);

    private readonly IReadOnlyList<IPriceWatchSource> _sources = [.. sources];
    private readonly IReadOnlyList<IReminderChannel> _channels = [.. channels];

    public IPriceWatchSource? SourceFor(PriceWatchKind kind) => _sources.FirstOrDefault(s => s.Kinds.Contains(kind));

    /// <summary>Whether alerts can leave the app (ntfy or email is set up).</summary>
    public bool CanPush => _channels.Any(c => c.IsConfigured);

    public Task<DateTime?> LastRunAsync(CancellationToken cancellationToken = default) => settings.GetDateAsync(LastRunKey, cancellationToken);

    /// <summary>Under target first, then the nearest to it.</summary>
    public async Task<IReadOnlyList<Watch>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var all = await db.PriceWatches.AsNoTracking().ToListAsync(cancellationToken);
        return [.. all.OrderByDescending(w => w.IsUnderTarget)
            .ThenBy(w => w.Price is { } p && w.TargetPrice > 0 ? p / w.TargetPrice : decimal.MaxValue)
            .ThenBy(w => w.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>Open wishlist records with a Discogs pressing that aren't watched yet.</summary>
    public async Task<IReadOnlyList<WatchableRecord>> WatchableRecordsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var watched = db.PriceWatches.Where(w => w.ReleaseId != null).Select(w => w.ReleaseId!.Value);
        var rows = await db.Releases.AsNoTracking()
            .Include(r => r.Artists).ThenInclude(a => a.Artist)
            .Include(r => r.PriceSnapshots)
            .Where(r => r.DiscogsReleaseId != null && r.WishlistEntries.Any(w => w.BoughtAt == null) && !watched.Contains(r.Id))
            .ToListAsync(cancellationToken);
        return [.. rows.OrderBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(r =>
            {
                var low = r.PriceSnapshots.Where(p => p.Low != null).OrderByDescending(p => p.CheckedAt).FirstOrDefault();
                return new WatchableRecord(r.Id, r.Title, r.ArtistDisplay, low?.Low, low?.Currency ?? "USD");
            })];
    }

    /// <summary>Adds a watch and checks its price straight away. Returns null and a reason when something's missing.</summary>
    public async Task<(Watch? Watch, string? Problem)> AddAsync(PriceWatchDraft draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.TargetPrice <= 0) return (null, "Enter the most you'd pay");
        var watch = new Watch
        {
            Name = draft.Name.Trim(),
            Kind = draft.Kind,
            TargetPrice = decimal.Round(draft.TargetPrice, 2),
            AddedAt = clock.GetUtcNow().UtcDateTime,
        };
        await using (var db = await dbFactory.CreateDbContextAsync(cancellationToken))
        {
            switch (draft.Kind)
            {
                case PriceWatchKind.Record:
                    var release = draft.ReleaseId is { } rid ? await db.Releases.AsNoTracking().FirstOrDefaultAsync(r => r.Id == rid, cancellationToken) : null;
                    if (release is null) return (null, "Pick a record from the wishlist");
                    if (await db.PriceWatches.AnyAsync(w => w.ReleaseId == release.Id, cancellationToken)) return (null, "That record is already watched");
                    watch.ReleaseId = release.Id;
                    if (watch.Name.Length == 0) watch.Name = release.Title;
                    break;
                case PriceWatchKind.SteamGame:
                    if (PriceWatchRules.SteamAppId(draft.SteamLink) is not { } app) return (null, "Paste the game's Steam store link");
                    watch.SteamAppId = app;
                    break;
                default:
                    var words = draft.SearchWords?.Trim();
                    if (string.IsNullOrEmpty(words)) return (null, draft.Kind == PriceWatchKind.Lego ? "Enter the set number" : "Enter the game's name and platform");
                    watch.SearchWords = words.Length > 120 ? words[..120] : words;
                    break;
            }
            if (watch.Name.Length == 0) watch.Name = draft.Kind == PriceWatchKind.Lego ? "LEGO " + watch.SearchWords : watch.SearchWords ?? "Steam game " + watch.SteamAppId;
            if (watch.Name.Length > 120) watch.Name = watch.Name[..120];
            db.PriceWatches.Add(watch);
            await db.SaveChangesAsync(cancellationToken);
        }
        try
        {
            await CheckOneAsync(watch.Id, alert: false, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            LogFailed(logger, watch.Kind.ToString(), ex.Message);
        }
        return (watch, null);
    }

    /// <summary>
    /// A new target. A price already under it isn't pushed (the owner is looking at it), but counts
    /// as alerted so only a further drop sends one.
    /// </summary>
    public async Task<bool> SetTargetAsync(int id, decimal target, CancellationToken cancellationToken = default)
    {
        if (target <= 0) return false;
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var watch = await db.PriceWatches.FindAsync([id], cancellationToken);
        if (watch is null) return false;
        watch.TargetPrice = decimal.Round(target, 2);
        watch.AlertedPrice = watch.Price is { } p && p <= watch.TargetPrice ? p : null;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task RemoveAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        await db.PriceWatches.Where(w => w.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>Checks every watch and alerts on drops. Called every 6 hours and by "Check now".</summary>
    public async Task<PriceWatchRun> CheckAllAsync(CancellationToken cancellationToken = default)
    {
        List<int> ids;
        await using (var db = await dbFactory.CreateDbContextAsync(cancellationToken))
        {
            ids = await db.PriceWatches.OrderBy(w => w.Id).Select(w => w.Id).ToListAsync(cancellationToken);
        }
        int withPrice = 0, alerts = 0, failed = 0;
        foreach (var id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var (found, alerted) = await CheckOneAsync(id, alert: true, cancellationToken);
                if (found) withPrice++;
                if (alerted) alerts++;
            }
            catch (HttpRequestException ex)
            {
                failed++;
                LogFailed(logger, "watch " + id.ToString(CultureInfo.InvariantCulture), ex.Message);
            }
        }
        await settings.SetAsync(LastRunKey, clock.GetUtcNow().UtcDateTime.ToString("O", CultureInfo.InvariantCulture), cancellationToken);
        LogChecked(logger, ids.Count, withPrice, alerts, failed);
        return new PriceWatchRun(ids.Count, withPrice, alerts, failed);
    }

    private async Task<(bool Found, bool Alerted)> CheckOneAsync(int id, bool alert, CancellationToken cancellationToken)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var watch = await db.PriceWatches.FindAsync([id], cancellationToken);
        if (watch is null) return (false, false);
        var now = clock.GetUtcNow().UtcDateTime;
        var source = SourceFor(watch.Kind);

        SourceResult result;
        if (source is null || !source.IsConfigured)
        {
            result = SourceResult.Missing(source?.NotSetUp ?? "Nothing can check this kind of item yet");
        }
        else
        {
            try
            {
                result = await source.CheckAsync(watch, cancellationToken);
            }
            catch (HttpRequestException)
            {
                // An old price can't be shown as current, so it goes; the alert state stays, so the
                // same price isn't pushed twice when the source answers again.
                watch.Price = null;
                watch.PriceSource = watch.PriceUrl = watch.PriceDetail = null;
                watch.CheckedAt = now;
                watch.CheckProblem = $"Couldn't reach {source.Name}. It's tried again within 6 hours";
                await db.SaveChangesAsync(cancellationToken);
                throw;
            }
        }

        var quote = result.Quote is { } q && string.Equals(q.Currency, watch.Currency, StringComparison.OrdinalIgnoreCase) ? q : null;
        watch.Price = quote?.Price;
        watch.PriceSource = quote?.Source;
        watch.PriceUrl = quote?.Url is { Length: <= 500 } u ? u : null;
        watch.PriceDetail = quote?.Detail is { } d ? (d.Length > 200 ? d[..200] : d) : null;
        watch.CheckedAt = now;
        watch.CheckProblem = quote is null ? Trim(result.Problem ?? (result.Quote is not null ? $"Priced in {result.Quote.Currency}, not {watch.Currency}" : null)) : null;

        var alerted = false;
        if (alert && PriceWatchRules.ShouldAlert(watch.TargetPrice, watch.Price, watch.AlertedPrice))
        {
            alerted = await SendAsync(watch, cancellationToken);
            if (alerted || !CanPush)
            {
                // With nowhere to push, the notifications panel is the alert.
                watch.AlertedPrice = watch.Price;
                watch.AlertedAt = now;
            }
        }
        else
        {
            watch.AlertedPrice = PriceWatchRules.KeepAlerted(watch.TargetPrice, watch.Price, watch.AlertedPrice);
            if (watch.AlertedPrice is null) watch.AlertedAt = null;
        }
        await db.SaveChangesAsync(cancellationToken);
        return (quote is not null, alerted);
    }

    /// <summary>Sends through every set-up channel; true when at least one took it.</summary>
    private async Task<bool> SendAsync(Watch watch, CancellationToken cancellationToken)
    {
        var message = MessageFor(watch, delivery.Value);
        var ok = false;
        foreach (var channel in _channels.Where(c => c.IsConfigured))
        {
            try
            {
                await channel.SendAsync(message, cancellationToken);
                ok = true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogSendFailed(logger, channel.Name, ex.GetType().Name);
            }
        }
        return ok;
    }

    /// <summary>The alert. Its link opens the price watch page in LifeHub, which links on to the listing.</summary>
    public static ReminderMessage MessageFor(Watch watch, ReminderDeliveryOptions options)
    {
        ArgumentNullException.ThrowIfNull(watch);
        ArgumentNullException.ThrowIfNull(options);
        var body = PriceWatchRules.Status(watch) + ".";
        if (watch.PriceDetail is { } detail) body += "\n" + detail;
        body += "\nYour target: " + PriceWatchRules.Format(watch.TargetPrice, watch.Currency) + ".";
        return new ReminderMessage("Price drop: " + watch.Name, body, options.LinkFor(PagePath), "Price drop: " + watch.Name);
    }

    private static string? Trim(string? text) => text is { Length: > 200 } ? text[..200] : text;

    /// <summary>When the next check is due: now if it never ran or is overdue.</summary>
    public static TimeSpan DelayUntilNext(DateTime? lastRunUtc, DateTime nowUtc) =>
        lastRunUtc is { } last && last + CheckEvery > nowUtc ? last + CheckEvery - nowUtc : TimeSpan.Zero;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Price watch check for {What} failed: {Error}")]
    private static partial void LogFailed(ILogger logger, string what, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Price alert through {Channel} failed ({Error})")]
    private static partial void LogSendFailed(ILogger logger, string channel, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Price watch checked {Count} items ({WithPrice} with a price, {Alerts} alerts, {Failed} failed)")]
    private static partial void LogChecked(ILogger logger, int count, int withPrice, int alerts, int failed);
}

/// <summary>Runs the price watch every 6 hours, a little after the Discogs price check has had its turn at start-up.</summary>
public sealed partial class PriceWatchCheckService(PriceWatchService watch, TimeProvider clock, ILogger<PriceWatchCheckService> logger) : BackgroundService
{
    private static readonly TimeSpan StartupGrace = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(StartupGrace, clock, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            var wait = PriceWatchService.DelayUntilNext(await watch.LastRunAsync(stoppingToken), clock.GetUtcNow().UtcDateTime);
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, clock, stoppingToken);
                continue;
            }
            try
            {
                await watch.CheckAllAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, ex);
                await Task.Delay(PriceWatchService.CheckEvery, clock, stoppingToken);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Price watch pass failed")]
    private static partial void LogFailed(ILogger logger, Exception ex);
}
