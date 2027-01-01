using System.Data;
using LifeHub.Core.Calendar;
using LifeHub.Core.Common;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.LifeOs;

public sealed record HomePackAddResult(int Added, int AlreadyAdded, HomePackContext? ReviewContext = null)
{
    public bool NeedsReview => ReviewContext is not null;
}

public sealed partial class HomeCareService
{
    private readonly SemaphoreSlim _packWrites = new(1, 1);

    public async Task<HomePackContext> PackContextAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await PackContextAsync(db, ct);
    }

    internal async Task<HomePackContext> PackContextAsync(LifeHubDbContext db, CancellationToken ct)
    {
        var from = life.Today.AddDays(-LinkedCalendarRules.DaysBack);
        var through = life.Today.AddDays(LinkedCalendarRules.DaysAhead);
        var staleBefore = life.NowUtc.AddDays(-1);
        // Read only the matching fields. Calendar URLs, notes, guests and places never enter the preview.
        var tasks = await db.LifeTasks.AsNoTracking()
            .Where(t => (t.State != TaskState.Done && t.State != TaskState.Dropped) || t.RepeatStoppedAt != null
                || (t.ImportKey != null && (t.ImportKey.StartsWith(HomeTaskPacks.ImportPrefix) || t.ImportKey.StartsWith(TaskRoutines.ImportPrefix))))
            .Select(t => new LifeTask { Id = t.Id, Title = t.Title, Area = t.Area, HomeRoom = t.HomeRoom, State = t.State,
                ImportKey = t.ImportKey, RepeatUnit = t.RepeatUnit, RepeatEvery = t.RepeatEvery, RepeatFrom = t.RepeatFrom,
                RepeatStoppedAt = t.RepeatStoppedAt, DueDate = t.DueDate, RepeatAnchor = t.RepeatAnchor }).ToListAsync(ct);
        var events = await db.LinkedEvents.AsNoTracking().Where(e => e.StartDate <= through && e.EndDate > from)
            .Select(e => new HomeCalendarEntry(e.CalendarId, e.Calendar!.Name, e.Title, e.StartDate)).ToListAsync(ct);
        var startUtc = life.ToUtc(from.ToDateTime(TimeOnly.MinValue));
        var endUtc = life.ToUtc(through.AddDays(1).ToDateTime(TimeOnly.MinValue));
        var blocks = await db.ScheduleBlocks.AsNoTracking().Where(b => !b.Skipped && b.StartUtc < endUtc && b.EndUtc > startUtc)
            .Select(b => new { b.Title, b.StartUtc }).ToListAsync(ct);
        events.AddRange(blocks.Select(b => new HomeCalendarEntry(-1, "LifeOS schedule", b.Title, LocalTime.DateOf(b.StartUtc, life.Zone))));
        var routines = await db.RoutineBlocks.AsNoTracking().Where(r => !r.Archived).Select(r => new { r.Title, r.Days }).ToListAsync(ct);
        for (var day = from; day <= through; day = day.AddDays(1))
            foreach (var routine in routines.Where(r => r.Days.HasFlag(RoutineDaysExtensions.For(day.DayOfWeek))))
                events.Add(new(-2, "LifeOS routine", routine.Title, day));
        var calendars = await db.LinkedCalendars.AsNoTracking().OrderBy(c => c.Id)
            .Select(c => new HomeCalendarStatus(c.Name, c.ReadAt, c.Problem != null || c.ReadAt == null || c.ReadAt < staleBefore)).ToListAsync(ct);
        return new(tasks, events, calendars, from, through);
    }

    /// <summary>Rechecks the saved tasks/calendars, then adds one atomic batch. A changed overlap asks
    /// for another review; an already-added pack item is never revived, even after it was renamed or stopped.</summary>
    public async Task<HomePackAddResult> AddPackAsync(IReadOnlyList<HomePackSelection> selections, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(selections);
        if (selections.Count is < 1 or > 32) throw new ArgumentException("Choose 1 to 32 home tasks.", nameof(selections));
        if (selections.Select(s => s.TemplateKey).Distinct(StringComparer.Ordinal).Count() != selections.Count)
            throw new ArgumentException("Choose each pack task only once.", nameof(selections));
        foreach (var selection in selections)
        {
            _ = HomeTaskPacks.Find(selection.TemplateKey);
            var edit = selection.Edit;
            if (edit.Id is not null || edit.ProjectId is not null || edit.GoalId is not null || edit.State is not null)
                throw new ArgumentException("Packs add new home tasks. Use the task editor to change existing work.", nameof(selections));
            var errors = edit.Validate();
            if (errors.Count > 0) throw new ArgumentException(errors[0], nameof(selections));
            if (string.IsNullOrWhiteSpace(edit.HomeRoom)) throw new ArgumentException("Give each selected task a room.", nameof(selections));
            if (!Enum.IsDefined(edit.RepeatUnit) || !Enum.IsDefined(edit.RepeatFrom) || !Enum.IsDefined(edit.Priority))
                throw new ArgumentException("Choose a valid cadence and priority.", nameof(selections));
        }
        if (HomeTaskPacks.SelectionProblem(selections) is { } problem) throw new ArgumentException(problem, nameof(selections));
        await _packWrites.WaitAsync(ct);
        try
        {
            await using var db = await factory.CreateDbContextAsync(ct);
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var context = await PackContextAsync(db, ct);
            var pending = new List<HomePackSelection>();
            var existing = 0;
            foreach (var selection in selections)
            {
                var matches = HomeTaskPacks.Matches(HomeTaskPacks.Find(selection.TemplateKey), selection.Edit, context);
                if (matches.Any(m => m.BlocksAddition)) { existing++; continue; }
                if (matches.Any(m => !selection.AcknowledgedMatches.Contains(m.Key, StringComparer.Ordinal)))
                    return new(0, existing, context);
                pending.Add(selection);
            }
            foreach (var selection in pending)
            {
                var task = new LifeTask { CreatedAt = life.NowUtc, State = TaskState.Inbox,
                    ImportKey = HomeTaskPacks.ImportKey(selection.TemplateKey) };
                life.ApplyTaskEdit(task, selection.Edit with { Area = HomeCare.Area });
                db.LifeTasks.Add(task);
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new(pending.Count, existing);
        }
        finally { _packWrites.Release(); }
    }
}
