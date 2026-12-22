using LifeHub.Core.Calendar;
using LifeHub.Core.Common;
using LifeHub.Infrastructure.Insights.Delivery;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Calendar;

/// <summary>"GoogleCalendar" configuration. Uses the same service-account key as Finance.</summary>
public sealed class GoogleCalendarOptions
{
    public const string SectionName = "GoogleCalendar";

    /// <summary>
    /// The calendar to write to, from its Settings › Integrate calendar › Calendar ID
    /// (…@group.calendar.google.com). A calendar of its own is best: LifeHub only ever changes
    /// events it wrote, but they're easier to hide or remove together.
    /// </summary>
    public string? CalendarId { get; set; }

    /// <summary>How often to write when nothing asks sooner.</summary>
    public TimeSpan Every { get; set; } = TimeSpan.FromMinutes(15);
}

public sealed record CalendarSyncResult(DateTime At, int Inserted, int Updated, int Deleted, int Unchanged, string? Problem)
{
    public bool Ok => Problem is null;
}

/// <summary>
/// Writes LifeHub's calendar into a Google calendar: lists the events LifeHub wrote before, then
/// inserts, updates and deletes only what changed. Off unless a calendar id and the Google key are
/// set, and never in the demo.
/// </summary>
public sealed partial class GoogleCalendarWriter(
    CalendarFeedService entries,
    IOptions<GoogleCalendarOptions> options,
    IOptions<ReminderDeliveryOptions> delivery,
    TimeProvider clock,
    ILogger<GoogleCalendarWriter> logger,
    GoogleCalendarClient? client = null)
{
    /// <summary>Writes per run at most; the rest follow on the next run, so a first sync can't hammer Google.</summary>
    public const int MaxWritesPerRun = 300;

    private readonly SemaphoreSlim _running = new(1, 1);
    private readonly SemaphoreSlim _wake = new(0, 1);

    public bool Available => client is not null && !string.IsNullOrWhiteSpace(options.Value.CalendarId);

    public string? ServiceAccountEmail => client?.ServiceAccountEmail;

    public string? CalendarName { get; private set; }

    public CalendarSyncResult? Last { get; private set; }

    /// <summary>Raised after every run, for a Settings card that's open.</summary>
    public event Action? Changed;

    /// <summary>Asks the background loop to write soon (after a block is added, say), without waiting for it.</summary>
    public void RequestSync()
    {
        if (!Available) return;
        try { _wake.Release(); }
        catch (SemaphoreFullException) { }
    }

    /// <summary>True when something asked for a sync; false after the timeout.</summary>
    internal Task<bool> WaitForRequestAsync(TimeSpan timeout, CancellationToken ct) => _wake.WaitAsync(timeout, ct);

    public async Task<CalendarSyncResult> SyncAsync(CancellationToken ct = default)
    {
        if (!Available) return Record(new CalendarSyncResult(Now, 0, 0, 0, 0, "Google Calendar isn't set up."));
        await _running.WaitAsync(ct);
        try
        {
            var calendarId = options.Value.CalendarId!.Trim();
            CalendarName ??= await client!.NameAsync(calendarId, ct);

            var zone = entries.Zone;
            var today = entries.Today;
            var from = today.AddDays(-GoogleCalendarSync.DaysBack);
            var to = today.AddDays(GoogleCalendarSync.DaysAhead);
            var desired = GoogleCalendarSync.Desired(await entries.EntriesAsync(from, to, ct), zone, delivery.Value.PublicUrl);
            var existing = await client!.ListOwnAsync(calendarId,
                LocalTime.ToUtc(from.ToDateTime(TimeOnly.MinValue), zone), LocalTime.ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), zone), ct);
            var plan = GoogleCalendarSync.Plan(desired, existing);

            var zoneId = ZoneId(zone);
            var budget = MaxWritesPerRun;
            int inserted = 0, updated = 0, deleted = 0;
            foreach (var e in plan.Delete.TakeWhile(_ => budget-- > 0)) { await client.DeleteAsync(calendarId, e, ct); deleted++; }
            foreach (var e in plan.Update.TakeWhile(_ => budget-- > 0)) { await client.UpdateAsync(calendarId, e, zoneId, ct); updated++; }
            foreach (var e in plan.Insert.TakeWhile(_ => budget-- > 0)) { await client.InsertAsync(calendarId, e, zoneId, ct); inserted++; }

            var result = new CalendarSyncResult(Now, inserted, updated, deleted, desired.Count - plan.Insert.Count - plan.Update.Count, null);
            if (plan.Changes > inserted + updated + deleted) RequestSync();
            LogSynced(logger, inserted, updated, deleted);
            return Record(result);
        }
        catch (GoogleCalendarException ex)
        {
            LogFailed(logger, ex.Status);
            return Record(new CalendarSyncResult(Now, 0, 0, 0, 0, ex.Message));
        }
        catch (HttpRequestException ex)
        {
            LogFailed(logger, (int?)ex.StatusCode ?? 0);
            return Record(new CalendarSyncResult(Now, 0, 0, 0, 0, "Couldn't reach Google Calendar. LifeHub will try again."));
        }
        catch (Polly.ExecutionRejectedException)
        {
            // Google too slow (timed out) or failing repeatedly (circuit open).
            LogFailed(logger, 0);
            return Record(new CalendarSyncResult(Now, 0, 0, 0, 0, "Couldn't reach Google Calendar. LifeHub will try again."));
        }
        finally
        {
            _running.Release();
        }
    }

    /// <summary>Google wants an IANA zone name; Windows hosts name zones their own way.</summary>
    internal static string ZoneId(TimeZoneInfo zone) =>
        zone.HasIanaId ? zone.Id : TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana) ? iana : "UTC";

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private CalendarSyncResult Record(CalendarSyncResult result)
    {
        Last = result;
        Changed?.Invoke();
        return result;
    }

    // Counts and status codes only: never titles or anything else from the calendar.
    [LoggerMessage(Level = LogLevel.Information, Message = "Google Calendar sync: {Inserted} added, {Updated} changed, {Deleted} removed")]
    private static partial void LogSynced(ILogger logger, int inserted, int updated, int deleted);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Google Calendar sync failed ({Status})")]
    private static partial void LogFailed(ILogger logger, int status);
}

/// <summary>Writes every 15 minutes, or soon after something asks (a block added on the Calendar page).</summary>
public sealed partial class GoogleCalendarSyncService(GoogleCalendarWriter writer, IOptions<GoogleCalendarOptions> options, TimeProvider clock, ILogger<GoogleCalendarSyncService> logger) : BackgroundService
{
    /// <summary>A short pause after a request, so a burst of edits is written once.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(20);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!writer.Available) return;
        await Task.Delay(TimeSpan.FromSeconds(45), clock, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await writer.SyncAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, ex);
            }
            if (await writer.WaitForRequestAsync(options.Value.Every, stoppingToken))
                await Task.Delay(Settle, clock, stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Google Calendar sync loop failed")]
    private static partial void LogFailed(ILogger logger, Exception ex);
}
