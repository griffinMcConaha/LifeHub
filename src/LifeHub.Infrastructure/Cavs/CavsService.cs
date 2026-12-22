using LifeHub.Core.Cavs;
using LifeHub.Core.Common;
using LifeHub.Core.Insights;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.Cavs;

public sealed record CavsEventInput(string Title, DateTime StartsLocal, DateTime? EndsLocal, string? Place, string? Notes);

public sealed record CavsSyncResult(bool Ok, int Added, int Updated, int Gone, string Status);

/// <summary>
/// The Cavs hub's data: home games from the NBA schedule, which of them are in the owner's plan and what
/// the owner means to do with each, and member events. Times are stored in UTC.
/// </summary>
public sealed partial class CavsService(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    INbaSchedule schedule,
    PlatformSettings settings,
    ReminderService reminders,
    TimeProvider clock,
    ILogger<CavsService> logger)
{
    public const string LastSyncKey = "cavs.lastSync";
    public const string StatusKey = "cavs.syncStatus";

    /// <summary>How often the schedule is read. Games move rarely; a TBD time is usually set weeks ahead.</summary>
    public static readonly TimeSpan SyncEvery = TimeSpan.FromHours(12);

    public TimeZoneInfo Zone => clock.LocalTimeZone;
    public DateTime NowUtc => clock.GetUtcNow().UtcDateTime;
    public DateTime NowLocal => LocalTime.From(NowUtc, Zone);

    public async Task<CavsHub> HubAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var games = await db.CavsGames.AsNoTracking().ToListAsync(ct);
        var events = await db.CavsEvents.AsNoTracking().ToListAsync(ct);
        return CavsViews.Build(games, events, NowUtc, Zone);
    }

    /// <summary>Plan games still to decide, for the bell.</summary>
    public async Task<IReadOnlyList<GameView>> ToDecideAsync(CancellationToken ct = default) => (await HubAsync(ct)).ToDecide;

    public async Task<(DateTime? At, string? Status)> LastSyncAsync(CancellationToken ct = default) =>
        (await settings.GetDateAsync(LastSyncKey, ct), await settings.GetAsync(StatusKey, ct));

    public static TimeSpan DelayUntilNext(DateTime? lastUtc, DateTime nowUtc) =>
        lastUtc is { } last && last + SyncEvery > nowUtc ? last + SyncEvery - nowUtc : TimeSpan.Zero;

    /// <summary>
    /// Reads the schedule and brings the stored games up to date. Dates, times and opponents follow the
    /// schedule; the owner's plan, choices and notes stay. A future game that drops out of the schedule is
    /// marked gone rather than deleted, so a choice on it isn't lost if it comes back.
    /// </summary>
    public async Task<CavsSyncResult> SyncAsync(CancellationToken ct = default)
    {
        IReadOnlyList<ScheduledGame> feed;
        try
        {
            feed = await schedule.CavsHomeGamesAsync(ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or FormatException or System.Text.Json.JsonException)
        {
            if (ct.IsCancellationRequested) throw;
            LogFailed(logger, ex.GetType().Name);
            return await FinishAsync(new CavsSyncResult(false, 0, 0, 0, "The NBA schedule couldn't be read. LifeHub tries again in 12 hours."), ct);
        }
        if (feed.Count == 0)
        {
            return await FinishAsync(new CavsSyncResult(false, 0, 0, 0, "The NBA schedule had no Cavs home games, so nothing changed."), ct);
        }

        var now = NowUtc;
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var stored = await db.CavsGames.Where(g => g.NbaGameId != null).ToDictionaryAsync(g => g.NbaGameId!, ct);
        int added = 0, updated = 0, gone = 0;
        foreach (var s in feed)
        {
            if (stored.TryGetValue(s.NbaGameId, out var g))
            {
                if (g.TipOffUtc != s.TipOffUtc || g.TimeTbd != s.TimeTbd || g.Opponent != s.Opponent
                    || g.OpponentCode != s.OpponentCode || g.Label != s.Label || g.GoneFromScheduleAt is not null)
                {
                    g.TipOffUtc = s.TipOffUtc;
                    g.TimeTbd = s.TimeTbd;
                    g.Opponent = s.Opponent;
                    g.OpponentCode = s.OpponentCode;
                    g.Label = s.Label;
                    g.GoneFromScheduleAt = null;
                    g.UpdatedAt = now;
                    updated++;
                }
            }
            else
            {
                db.CavsGames.Add(new CavsGame
                {
                    NbaGameId = s.NbaGameId, TipOffUtc = s.TipOffUtc, TimeTbd = s.TimeTbd, Opponent = s.Opponent,
                    OpponentCode = s.OpponentCode, Label = s.Label, UpdatedAt = now,
                });
                added++;
            }
        }
        var ids = feed.Select(f => f.NbaGameId).ToHashSet(StringComparer.Ordinal);
        foreach (var g in stored.Values.Where(g => !ids.Contains(g.NbaGameId!) && g.TipOffUtc > now && g.GoneFromScheduleAt is null))
        {
            g.GoneFromScheduleAt = now;
            g.UpdatedAt = now;
            gone++;
        }
        await db.SaveChangesAsync(ct);
        LogSynced(logger, added, updated, gone);
        var status = $"Read {feed.Count} home games.";
        return await FinishAsync(new CavsSyncResult(true, added, updated, gone, status), ct);
    }

    private async Task<CavsSyncResult> FinishAsync(CavsSyncResult result, CancellationToken ct)
    {
        await settings.SetAsync(LastSyncKey, NowUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture), ct);
        await settings.SetAsync(StatusKey, result.Status, ct);
        return result;
    }

    public async Task SetInPlanAsync(int gameId, bool inPlan, CancellationToken ct = default) =>
        await ChangeAsync(gameId, g =>
        {
            g.InPlan = inPlan;
            if (!inPlan) g.Plan = GamePlan.NotSure;
        }, ct);

    public async Task SetPlanAsync(int gameId, GamePlan plan, CancellationToken ct = default) =>
        await ChangeAsync(gameId, g =>
        {
            g.Plan = plan;
            g.InPlan = true;
        }, ct);

    public async Task SetNoteAsync(int gameId, string? note, CancellationToken ct = default) =>
        await ChangeAsync(gameId, g => g.Note = Clean(note, 500), ct);

    /// <summary>A game the schedule doesn't have yet, such as one announced by mail. It joins the plan.</summary>
    public async Task<CavsGame> AddGameAsync(DateTime tipOffLocal, string opponent, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(opponent);
        var g = new CavsGame
        {
            TipOffUtc = LocalTime.ToUtc(tipOffLocal, Zone), Opponent = opponent.Trim()[..Math.Min(opponent.Trim().Length, 60)],
            InPlan = true, UpdatedAt = NowUtc,
        };
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.CavsGames.Add(g);
        await db.SaveChangesAsync(ct);
        return g;
    }

    /// <summary>Removes a game added by hand. Games from the schedule can only leave the plan.</summary>
    public async Task DeleteGameAsync(int gameId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.CavsGames.Where(g => g.Id == gameId && g.NbaGameId == null).ExecuteDeleteAsync(ct);
    }

    public async Task<CavsEvent> AddEventAsync(CavsEventInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(input.Title);
        var start = LocalTime.ToUtc(input.StartsLocal, Zone);
        DateTime? end = input.EndsLocal is { } e ? LocalTime.ToUtc(e, Zone) : null;
        if (end <= start) end = null;
        var ev = new CavsEvent
        {
            Title = Clean(input.Title, 200)!, StartsUtc = start, EndsUtc = end, Place = Clean(input.Place, 300),
            Notes = Clean(input.Notes, 2000), CreatedAt = NowUtc,
        };
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.CavsEvents.Add(ev);
        await db.SaveChangesAsync(ct);
        return ev;
    }

    public async Task SetEventGoingAsync(int eventId, bool going, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.CavsEvents.Where(e => e.Id == eventId).ExecuteUpdateAsync(s => s.SetProperty(e => e.Going, going), ct);
    }

    public async Task DeleteEventAsync(int eventId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.CavsEvents.Where(e => e.Id == eventId).ExecuteDeleteAsync(ct);
    }

    /// <summary>
    /// A reminder to use the exchange: the day before it closes at 9 AM, or now when that's already past.
    /// It goes out through whatever channels reminders use (the bell, ntfy, email or Shortcuts).
    /// </summary>
    public async Task<Reminder?> RemindAsync(int gameId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var g = await db.CavsGames.AsNoTracking().FirstOrDefaultAsync(x => x.Id == gameId, ct);
        if (g is null) return null;
        var v = CavsViews.View(g, NowLocal, Zone);
        if (v.Exchange is not (ExchangeState.Open or ExchangeState.ClosingSoon)) return null;
        var (date, time) = ReminderFor(v.ExchangeClosesLocal, NowLocal);
        return await reminders.AddAsync(new ReminderInput(
            $"Use the Cavs ticket exchange for {CavsViews.Matchup(g)}",
            date, time, ReminderRepeat.None, CavsViews.PageHref,
            $"The game is {CavsViews.When(v.TipOffLocal, g.TimeTbd)}. The exchange takes it until about {CavsViews.Closes(v.ExchangeClosesLocal)}."), ct);
    }

    /// <summary>The day before the exchange closes at 9 AM; today with no time (due now) when that's past.</summary>
    public static (DateOnly Date, TimeOnly? Time) ReminderFor(DateTime closesLocal, DateTime nowLocal)
    {
        var at = closesLocal.Date.AddDays(-1).AddHours(9);
        return at > nowLocal ? (DateOnly.FromDateTime(at), TimeOnly.FromDateTime(at)) : (DateOnly.FromDateTime(nowLocal), null);
    }

    private async Task ChangeAsync(int gameId, Action<CavsGame> change, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var g = await db.CavsGames.FirstOrDefaultAsync(x => x.Id == gameId, ct);
        if (g is null) return;
        change(g);
        g.UpdatedAt = NowUtc;
        await db.SaveChangesAsync(ct);
    }

    private static string? Clean(string? s, int max) =>
        string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cavs schedule read failed: {Error}")]
    private static partial void LogFailed(ILogger logger, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Cavs schedule: {Added} added, {Updated} updated, {Gone} gone")]
    private static partial void LogSynced(ILogger logger, int added, int updated, int gone);
}

/// <summary>Reads the schedule a minute after start-up when it's due, then every 12 hours.</summary>
public sealed partial class CavsSyncService(CavsService cavs, TimeProvider clock, ILogger<CavsSyncService> logger) : Microsoft.Extensions.Hosting.BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            var (last, _) = await cavs.LastSyncAsync(stoppingToken);
            var wait = CavsService.DelayUntilNext(last, clock.GetUtcNow().UtcDateTime);
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, clock, stoppingToken);
                continue;
            }
            try
            {
                await cavs.SyncAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, ex);
                await Task.Delay(CavsService.SyncEvery, clock, stoppingToken);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Cavs schedule sync failed")]
    private static partial void LogFailed(ILogger logger, Exception ex);
}
