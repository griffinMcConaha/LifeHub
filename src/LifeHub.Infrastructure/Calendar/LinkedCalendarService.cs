using System.Net;
using System.Text;
using LifeHub.Core.Calendar;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Options;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Calendar;

/// <summary>A linked calendar as Settings shows it: never the link itself.</summary>
public sealed record LinkedCalendarView(int Id, string Name, string Host, DateTime CreatedAt, DateTime? CheckedAt, DateTime? ReadAt, string? Problem, int EventCount);

/// <summary>
/// Reads Google Calendar and Apple Calendar into LifeHub through each calendar's private link (decision 085). The
/// events are a copy, replaced on every read, so LifeHub never writes to those calendars and nothing typed in
/// LifeHub is lost. Other parts of LifeHub (the Week page, suggestions, study sessions) ask
/// <see cref="EventsAsync"/> when the owner is busy.
/// </summary>
public sealed partial class LinkedCalendarService(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    IHttpClientFactory http,
    IDataProtectionProvider protection,
    IOptions<LifeHubOptions> options,
    TimeProvider clock,
    ILogger<LinkedCalendarService> logger)
{
    public const string ClientName = "linked-calendars";
    private const string Purpose = "LifeHub.LinkedCalendar.Url.v1";

    private readonly SemaphoreSlim _reading = new(1, 1);

    /// <summary>The demo never reaches out to anyone's calendar.</summary>
    public bool Available => !options.Value.Demo;

    public TimeZoneInfo Zone => clock.LocalTimeZone;

    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>Raised after a read, so an open page can show the new events.</summary>
    public event Action? Changed;

    public async Task<IReadOnlyList<LinkedCalendarView>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.LinkedCalendars.AsNoTracking().OrderBy(c => c.Id)
            .Select(c => new LinkedCalendarView(c.Id, c.Name, c.Host, c.CreatedAt, c.CheckedAt, c.ReadAt, c.Problem, c.EventCount))
            .ToListAsync(ct);
    }

    /// <summary>Saves a link and reads it once. A link that can't be read isn't kept, and the reason comes back.</summary>
    public async Task<(LinkedCalendarView? Calendar, string? Problem)> AddAsync(string? name, string? url, CancellationToken ct = default)
    {
        if (!Available) return (null, "The demo doesn't link calendars.");
        var uri = LinkedCalendarRules.Normalise(url, out var problem);
        if (uri is null) return (null, problem);

        await using (var db = await dbFactory.CreateDbContextAsync(ct))
        {
            if (await db.LinkedCalendars.CountAsync(ct) >= LinkedCalendarRules.MaxLinks)
                return (null, $"LifeHub reads up to {LinkedCalendarRules.MaxLinks} calendars. Remove one first.");
        }

        // Read before saving, so a wrong link never sits in Settings looking linked.
        var read = await FetchAsync(uri, ct);
        if (read.Problem is not null) return (null, read.Problem);

        await using var save = await dbFactory.CreateDbContextAsync(ct);
        var row = new LinkedCalendar
        {
            Name = LinkedCalendarRules.CleanName(name, uri),
            ProtectedUrl = protection.CreateProtector(Purpose).Protect(uri.AbsoluteUri),
            Host = uri.Host.ToLowerInvariant(),
            CreatedAt = Now,
        };
        save.LinkedCalendars.Add(row);
        await save.SaveChangesAsync(ct);
        await StoreAsync(row.Id, read.Text!, ct);
        Changed?.Invoke();
        var views = await ListAsync(ct);
        return (views.FirstOrDefault(v => v.Id == row.Id), null);
    }

    public async Task RemoveAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.LinkedEvents.Where(e => e.CalendarId == id).ExecuteDeleteAsync(ct);
        await db.LinkedCalendars.Where(c => c.Id == id).ExecuteDeleteAsync(ct);
        Changed?.Invoke();
    }

    /// <summary>Reads every linked calendar again. One that fails keeps its last events and says why.</summary>
    public async Task RefreshAllAsync(CancellationToken ct = default)
    {
        if (!Available) return;
        List<int> ids;
        await using (var db = await dbFactory.CreateDbContextAsync(ct))
            ids = await db.LinkedCalendars.Select(c => c.Id).ToListAsync(ct);
        foreach (var id in ids) await RefreshAsync(id, ct);
    }

    public async Task<string?> RefreshAsync(int id, CancellationToken ct = default)
    {
        if (!Available) return "The demo doesn't link calendars.";
        await _reading.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var row = await db.LinkedCalendars.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (row is null) return "That calendar isn't linked any more.";
            row.CheckedAt = Now;

            string? problem;
            string? text = null;
            try
            {
                var url = protection.CreateProtector(Purpose).Unprotect(row.ProtectedUrl);
                (text, problem) = await FetchAsync(new Uri(url), ct);
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                problem = "LifeHub's keys changed, so this link can't be read. Remove it and add it again.";
            }

            if (problem is not null)
            {
                row.Problem = problem;
                await db.SaveChangesAsync(ct);
                LogFailed(logger, id);
            }
            else
            {
                await db.SaveChangesAsync(ct);
                await StoreAsync(id, text!, ct);
            }
            Changed?.Invoke();
            return problem;
        }
        finally
        {
            _reading.Release();
        }
    }

    /// <summary>
    /// Events from every linked calendar on the days from <paramref name="from"/> to <paramref name="to"/>, with
    /// their calendar's name. Busy and free events both come back; <see cref="LinkedEvent.Busy"/> says which.
    /// </summary>
    public async Task<IReadOnlyList<LinkedEvent>> EventsAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.LinkedEvents.AsNoTracking().Include(e => e.Calendar)
            .Where(e => e.StartDate <= to && e.EndDate > from)
            .OrderBy(e => e.StartUtc)
            .ToListAsync(ct);
    }

    /// <summary>The busy stretches on those days, for anything that picks a time (study sessions, suggestions).</summary>
    public async Task<IReadOnlyList<(DateTime StartUtc, DateTime EndUtc)>> BusyAsync(DateOnly from, DateOnly to, CancellationToken ct = default) =>
        [.. (await EventsAsync(from, to, ct)).Where(e => e.Busy && !e.AllDay).Select(e => (e.StartUtc, e.EndUtc))];

    private async Task StoreAsync(int id, string text, CancellationToken ct)
    {
        var today = Today;
        var occurrences = IcsReader.Read(text, Zone, today.AddDays(-LinkedCalendarRules.DaysBack), today.AddDays(LinkedCalendarRules.DaysAhead))
            .Take(LinkedCalendarRules.MaxEvents)
            .ToList();
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.LinkedEvents.Where(e => e.CalendarId == id).ExecuteDeleteAsync(ct);
        db.LinkedEvents.AddRange(occurrences.Select(o => new LinkedEvent
        {
            CalendarId = id,
            Uid = o.Uid.Length > 600 ? o.Uid[..600] : o.Uid,
            Title = o.Title,
            StartUtc = o.StartUtc,
            EndUtc = o.EndUtc,
            AllDay = o.AllDay,
            StartDate = o.StartDate,
            EndDate = o.EndDate,
            Busy = o.Busy,
        }));
        var row = await db.LinkedCalendars.FirstAsync(c => c.Id == id, ct);
        row.ReadAt = Now;
        row.CheckedAt = Now;
        row.Problem = null;
        row.EventCount = occurrences.Count;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        LogRead(logger, id, occurrences.Count);
    }

    /// <summary>The calendar's text, or a reason in words. Only the status code is logged, never the link.</summary>
    private async Task<(string? Text, string? Problem)> FetchAsync(Uri uri, CancellationToken ct)
    {
        try
        {
            using var client = http.CreateClient(ClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.ParseAdd("text/calendar");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
            {
                return (null, response.StatusCode switch
                {
                    HttpStatusCode.NotFound or HttpStatusCode.Gone => "The calendar says that link doesn't exist (any more). Copy it again.",
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "The calendar turned LifeHub away. The link may have been reset or made private.",
                    _ => $"The calendar answered with an error ({(int)response.StatusCode}). LifeHub will try again.",
                });
            }
            if (response.Content.Headers.ContentLength > LinkedCalendarRules.MaxBytes)
                return (null, "That calendar is too big for LifeHub to read.");
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            var text = await ReadLimitedAsync(stream, ct);
            if (text is null) return (null, "That calendar is too big for LifeHub to read.");
            if (!text.TrimStart('\uFEFF', ' ', '\r', '\n', '\t').StartsWith("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase))
                return (null, "That link opened a web page, not a calendar. Use the iCal or webcal link.");
            return (text, null);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, "The calendar took too long to answer. LifeHub will try again.");
        }
        catch (HttpRequestException)
        {
            return (null, "LifeHub couldn't reach that calendar. Check the link, or LifeHub will try again.");
        }
    }

    private static async Task<string?> ReadLimitedAsync(Stream stream, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int n;
        while ((n = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + n > LinkedCalendarRules.MaxBytes) return null;
            buffer.Write(chunk, 0, n);
        }
        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    // Ids and counts only: never the link, titles or anything else from the calendar.
    [LoggerMessage(Level = LogLevel.Information, Message = "Linked calendar {Id} read: {Count} events")]
    private static partial void LogRead(ILogger logger, int id, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Linked calendar {Id} couldn't be read")]
    private static partial void LogFailed(ILogger logger, int id);
}

/// <summary>Reads the linked calendars every 30 minutes, the first time a minute after start.</summary>
public sealed partial class LinkedCalendarRefreshService(LinkedCalendarService calendars, TimeProvider clock, ILogger<LinkedCalendarRefreshService> logger) : BackgroundService
{
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!calendars.Available) return;
        await Task.Delay(TimeSpan.FromSeconds(60), clock, stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await calendars.RefreshAllAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(logger, ex);
            }
            await Task.Delay(Every, clock, stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Linked calendar loop failed")]
    private static partial void LogFailed(ILogger logger, Exception ex);
}
