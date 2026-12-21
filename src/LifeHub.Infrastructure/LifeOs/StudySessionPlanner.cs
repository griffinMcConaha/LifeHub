using System.Text.Json;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Calendar;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.LifeOs;

/// <summary>A study session on the calendar, as the Study page lists it.</summary>
public sealed record UpcomingStudySession(int BlockId, DateOnly Date, TimeOnly Start, TimeOnly End, string Title);

/// <summary>
/// Puts study sessions on the calendar a week ahead (decision 077). They're ordinary schedule blocks,
/// so they show on the Timeline and the Calendar and go wherever LifeHub's calendar link sends blocks.
/// Each one carries a <c>study:</c> key, so LifeHub only ever changes or removes sessions it placed.
/// </summary>
public sealed class StudySessionPlanner(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    LifeOsService life,
    LearningService learning,
    PlatformSettings settings,
    GoogleCalendarWriter calendar,
    TimeProvider clock)
{
    public const string PrefsKey = "lifeos.study.sessions";
    public const string PlacedKey = "lifeos.study.placed";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _running = new(1, 1);

    private DateOnly Today => life.Today;

    private TimeOnly Now => TimeOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, life.Zone));

    /// <summary>True when a Google calendar is connected, so the page can say where sessions show.</summary>
    public bool GoogleConnected => calendar.Available;

    public async Task<StudySessionPrefs> PrefsAsync(CancellationToken ct = default)
    {
        var raw = await settings.GetAsync(PrefsKey, ct);
        if (string.IsNullOrWhiteSpace(raw)) return new StudySessionPrefs();
        try { return (JsonSerializer.Deserialize<StudySessionPrefs>(raw, Json) ?? new StudySessionPrefs()).Normalised(); }
        catch (JsonException) { return new StudySessionPrefs(); }
    }

    /// <summary>
    /// Saves the days and time and places the coming week's sessions. Sessions already placed and not
    /// started move to the new time, or go when their day is no longer picked.
    /// </summary>
    public async Task<StudySessionPrefs> SaveAsync(StudySessionPrefs prefs, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(prefs);
        var tidy = prefs.Normalised();
        await settings.SetAsync(PrefsKey, JsonSerializer.Serialize(tidy, Json), ct);
        await RemoveUpcomingAsync(ct);
        await RunAsync(ct);
        return tidy;
    }

    /// <summary>Stops adding sessions and removes the ones that haven't started yet. Returns how many went.</summary>
    public async Task<int> TurnOffAsync(CancellationToken ct = default)
    {
        var prefs = await PrefsAsync(ct);
        await settings.SetAsync(PrefsKey, JsonSerializer.Serialize(prefs with { Enabled = false }, Json), ct);
        var removed = await RemoveUpcomingAsync(ct);
        if (removed > 0) calendar.RequestSync();
        return removed;
    }

    /// <summary>Sessions LifeHub placed from now to a week out, soonest first.</summary>
    public async Task<IReadOnlyList<UpcomingStudySession>> UpcomingAsync(CancellationToken ct = default)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var blocks = await life.BlocksAsync(Today, Today.AddDays(StudySessions.DaysAhead), ct);
        return [.. blocks.Where(b => StudySessions.IsStudyKey(b.ImportKey) && !b.Skipped && b.EndUtc > nowUtc)
            .Select(b =>
            {
                var start = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(b.StartUtc, DateTimeKind.Utc), life.Zone);
                var end = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(b.EndUtc, DateTimeKind.Utc), life.Zone);
                return new UpcomingStudySession(b.Id, DateOnly.FromDateTime(start), TimeOnly.FromDateTime(start), TimeOnly.FromDateTime(end), b.Title);
            })];
    }

    /// <summary>
    /// Places the coming week's sessions, and names today's after the lesson it's for. Does nothing
    /// while turned off. Returns how many blocks were added or renamed.
    /// </summary>
    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        var prefs = await PrefsAsync(ct);
        if (!prefs.Enabled) return 0;
        await _running.WaitAsync(ct);
        try
        {
            var today = Today;
            var blocks = await life.BlocksAsync(today, today.AddDays(StudySessions.DaysAhead - 1), ct);
            var placed = await PlacedAsync(today, ct);
            foreach (var b in blocks) if (StudySessions.DateOf(b.ImportKey) is { } d) placed.Add(d);

            var busy = blocks.Where(b => !b.Skipped).Select(Local)
                .Concat(StudySessions.RoutineBusy(await life.RoutineAsync(ct), today, StudySessions.DaysAhead));
            var plan = StudySessions.Plan(prefs, today, Now, busy, placed);
            var lesson = await learning.UpcomingTitleAsync(ct);
            var changes = 0;

            await using var db = await dbFactory.CreateDbContextAsync(ct);
            foreach (var s in plan)
            {
                db.ScheduleBlocks.Add(new ScheduleBlock
                {
                    Title = StudySessions.TitleFor(s.Date == today ? lesson : null),
                    StartUtc = life.ToUtc(s.Date.ToDateTime(s.Start)),
                    EndUtc = life.ToUtc(s.Date.ToDateTime(s.End)),
                    Kind = BlockKind.DeepWork,
                    Area = "Learning",
                    ImportKey = s.Key,
                });
                placed.Add(s.Date);
                changes++;
            }

            // Today's session is named for today's lesson, unless it has started or you renamed it.
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var todayKey = StudySessions.Key(today);
            var title = StudySessions.TitleFor(lesson);
            var mine = await db.ScheduleBlocks.Where(b => b.ImportKey == todayKey && b.StartUtc > nowUtc).ToListAsync(ct);
            foreach (var b in mine.Where(b => StudySessions.IsOurTitle(b.Title) && b.Title != title))
            {
                b.Title = title;
                changes++;
            }

            if (changes > 0)
            {
                await db.SaveChangesAsync(ct);
                await SavePlacedAsync(placed, today, ct);
                calendar.RequestSync();
            }
            return changes;
        }
        finally { _running.Release(); }
    }

    private BusyTime Local(ScheduleBlock b)
    {
        var start = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(b.StartUtc, DateTimeKind.Utc), life.Zone);
        var end = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(b.EndUtc, DateTimeKind.Utc), life.Zone);
        var day = DateOnly.FromDateTime(start);
        // A block that runs past midnight is busy until the end of its first day.
        var endTime = DateOnly.FromDateTime(end) == day ? TimeOnly.FromDateTime(end) : TimeOnly.MaxValue;
        return new BusyTime(day, TimeOnly.FromDateTime(start), endTime);
    }

    /// <summary>Removes placed sessions that haven't started, and forgets their days so they can be placed again.</summary>
    private async Task<int> RemoveUpcomingAsync(CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var rows = await db.ScheduleBlocks.Where(b => b.ImportKey != null && b.ImportKey.StartsWith(StudySessions.KeyPrefix) && b.StartUtc > nowUtc).ToListAsync(ct);
        if (rows.Count == 0) return 0;
        var days = rows.Select(r => StudySessions.DateOf(r.ImportKey)).OfType<DateOnly>().ToHashSet();
        db.ScheduleBlocks.RemoveRange(rows);
        await db.SaveChangesAsync(ct);
        var placed = await PlacedAsync(Today, ct);
        placed.ExceptWith(days);
        await SavePlacedAsync(placed, Today, ct);
        return rows.Count;
    }

    private async Task<HashSet<DateOnly>> PlacedAsync(DateOnly today, CancellationToken ct)
    {
        var raw = await settings.GetAsync(PlacedKey, ct);
        if (string.IsNullOrWhiteSpace(raw)) return [];
        try { return [.. (JsonSerializer.Deserialize<List<DateOnly>>(raw, Json) ?? []).Where(d => d >= today.AddDays(-14))]; }
        catch (JsonException) { return []; }
    }

    private Task SavePlacedAsync(HashSet<DateOnly> placed, DateOnly today, CancellationToken ct) =>
        settings.SetAsync(PlacedKey, JsonSerializer.Serialize(placed.Where(d => d >= today.AddDays(-14)).Order().ToList(), Json), ct);
}

/// <summary>Keeps the coming week's study sessions placed: a minute after start, then every hour.</summary>
public sealed partial class StudySessionService(StudySessionPlanner planner, TimeProvider clock, ILogger<StudySessionService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await planner.RunAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { LogFailed(logger, ex); }
            await Task.Delay(TimeSpan.FromHours(1), clock, stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Placing study sessions failed")]
    private static partial void LogFailed(ILogger logger, Exception ex);
}
