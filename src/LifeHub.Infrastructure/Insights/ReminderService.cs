using LifeHub.Core.Insights;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.Insights;

public sealed record ReminderInput(string Title, DateOnly Date, TimeOnly? Time, ReminderRepeat Repeat, string? Link, string? Notes);

public enum SnoozeFor { Hour, Evening, Tomorrow }

/// <summary>Reads and changes reminders. Times are the owner's local wall clock.</summary>
public sealed class ReminderService(IDbContextFactory<LifeHubDbContext> dbFactory, TimeProvider clock)
{
    public DateTime NowLocal => clock.GetLocalNow().DateTime;
    public DateOnly Today => DateOnly.FromDateTime(NowLocal);

    /// <summary>Open reminders, then those done in the last 30 days.</summary>
    public async Task<List<Reminder>> ListAsync(CancellationToken ct = default)
    {
        var since = clock.GetUtcNow().UtcDateTime.AddDays(-30);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Reminders.AsNoTracking()
            .Where(r => r.DoneAt == null || r.DoneAt >= since)
            .OrderBy(r => r.Date).ThenBy(r => r.Time).ThenBy(r => r.Id)
            .ToListAsync(ct);
    }

    public async Task<List<Reminder>> OpenAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Reminders.AsNoTracking().Where(r => r.DoneAt == null && r.StoppedAt == null)
            .OrderBy(r => r.Date).ThenBy(r => r.Time).ThenBy(r => r.Id).ToListAsync(ct);
    }

    public async Task<Reminder> AddAsync(ReminderInput input, CancellationToken ct = default)
    {
        var r = new Reminder { CreatedAt = clock.GetUtcNow().UtcDateTime };
        Apply(r, input);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.Reminders.Add(r);
        await db.SaveChangesAsync(ct);
        return r;
    }

    public async Task UpdateAsync(int id, ReminderInput input, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var r = await db.Reminders.FindAsync([id], ct) ?? throw new KeyNotFoundException();
        Apply(r, input);
        r.SnoozedUntil = null;
        r.SentFor = null;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>A one-off reminder is done; a repeating one moves to its next date after today.</summary>
    public async Task DoneAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var r = await db.Reminders.FindAsync([id], ct);
        if (r is null || !r.IsOpen) return;
        if (r.Repeat == ReminderRepeat.None)
        {
            r.DoneAt = clock.GetUtcNow().UtcDateTime;
        }
        else
        {
            var after = r.Date > Today ? r.Date : Today;
            r.RepeatAnchor ??= r.Date;
            r.Date = ReminderRules.Next(r.RepeatAnchor.Value, r.Repeat, after);
        }
        r.SnoozedUntil = null;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Brings back a one-off reminder marked done by mistake.</summary>
    public async Task ReopenAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var r = await db.Reminders.FindAsync([id], ct);
        if (r is null) return;
        r.DoneAt = null;
        await db.SaveChangesAsync(ct);
    }

    public async Task<DateTime> SnoozeAsync(int id, SnoozeFor snooze, CancellationToken ct = default)
    {
        var until = SnoozeUntil(NowLocal, snooze);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var r = await db.Reminders.FindAsync([id], ct) ?? throw new KeyNotFoundException();
        r.SnoozedUntil = until;
        await db.SaveChangesAsync(ct);
        return until;
    }

    /// <summary>Records that this occurrence went out, so the dispatcher doesn't send it twice.</summary>
    public async Task MarkSentAsync(int id, DateTime whenLocal, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.Reminders.Where(r => r.Id == id).ExecuteUpdateAsync(u => u.SetProperty(r => r.SentFor, whenLocal), ct);
    }

    /// <summary>Stops future occurrences without deleting the reminder's history or its repeat settings.</summary>
    public async Task StopAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var row = await db.Reminders.FindAsync([id], ct);
        if (row is null || row.StoppedAt is not null) return;
        row.StoppedAt = clock.GetUtcNow().UtcDateTime;
        row.SnoozedUntil = null;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.Reminders.Where(r => r.Id == id).ExecuteDeleteAsync(ct);
    }

    /// <summary>An hour from now; this evening at 18:00 (or an hour if that's passed); tomorrow at 9:00.</summary>
    public static DateTime SnoozeUntil(DateTime nowLocal, SnoozeFor snooze)
    {
        var top = new DateTime(nowLocal.Year, nowLocal.Month, nowLocal.Day, nowLocal.Hour, nowLocal.Minute, 0, DateTimeKind.Unspecified);
        return snooze switch
        {
            SnoozeFor.Hour => top.AddHours(1),
            SnoozeFor.Evening => nowLocal.Hour < 17 ? top.Date.AddHours(18) : top.AddHours(1),
            SnoozeFor.Tomorrow => top.Date.AddDays(1).AddHours(9),
            _ => throw new ArgumentOutOfRangeException(nameof(snooze)),
        };
    }

    private static void Apply(Reminder r, ReminderInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var title = input.Title?.Trim();
        if (string.IsNullOrEmpty(title)) throw new ArgumentException("A reminder needs a title.", nameof(input));
        var link = string.IsNullOrWhiteSpace(input.Link) ? null : input.Link.Trim();
        if (!ReminderRules.IsSafeLink(link)) throw new ArgumentException("Links must be a LifeHub page or an https address.", nameof(input));
        r.Title = title.Length > 300 ? title[..300] : title;
        if (r.Date != input.Date || r.Repeat != input.Repeat || r.RepeatAnchor is null) r.RepeatAnchor = input.Date;
        r.StoppedAt = null;
        r.Date = input.Date;
        r.Time = input.Time;
        r.Repeat = input.Repeat;
        r.Link = link;
        r.Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim();
    }
}
