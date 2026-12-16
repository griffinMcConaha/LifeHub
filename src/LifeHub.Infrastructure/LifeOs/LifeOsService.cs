using LifeHub.Core.LifeOs;
using LifeHub.Core.Platform;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.LifeOs;

/// <summary>Everything the LifeOS pages read and change. Each call is its own short unit of work.</summary>
public sealed class LifeOsService(IDbContextFactory<LifeHubDbContext> dbFactory, PlatformSettings settings, TimeProvider clock)
{
    public const string CapacityKey = "lifeos.capacityMinutes";
    public const int DefaultCapacity = 360;

    public TimeZoneInfo Zone => clock.LocalTimeZone;
    public DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
    public DateTime NowUtc => clock.GetUtcNow().UtcDateTime;

    // ---------- Tasks ----------

    /// <summary>Open tasks, plus those finished in the last five weeks (enough for reviews and the board).</summary>
    public Task<List<LifeTask>> TasksAsync(CancellationToken ct = default) => TasksAsync(35, ct);

    /// <summary>Open tasks, plus those finished in the last <paramref name="doneDays"/> days.</summary>
    public async Task<List<LifeTask>> TasksAsync(int doneDays, CancellationToken ct = default)
    {
        var since = NowUtc.AddDays(-doneDays);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.LifeTasks.AsNoTracking().Include(t => t.Project)
            .Where(t => (t.State != TaskState.Done && t.State != TaskState.Dropped) || t.CompletedAt >= since)
            .OrderBy(t => t.Id).ToListAsync(ct);
    }

    /// <summary>Every LifeOS row and every reminder, for an export. Read-only, untracked.</summary>
    public async Task<LifeOsExportData> ExportAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return new LifeOsExportData(
            await db.LifeTasks.AsNoTracking().Include(t => t.Project).ToListAsync(ct),
            await db.Projects.AsNoTracking().Include(p => p.Steps).ToListAsync(ct),
            await db.Goals.AsNoTracking().Include(g => g.Entries).ToListAsync(ct),
            await db.Habits.AsNoTracking().Include(h => h.Logs).ToListAsync(ct),
            await db.ScheduleBlocks.AsNoTracking().ToListAsync(ct),
            await db.CheckIns.AsNoTracking().ToListAsync(ct),
            await db.WeeklyReviews.AsNoTracking().ToListAsync(ct),
            await db.Reminders.AsNoTracking().ToListAsync(ct))
        {
            Connections = await db.Connections.AsNoTracking().ToListAsync(ct),
            Decisions = await db.Decisions.AsNoTracking().ToListAsync(ct),
            Wins = await db.WorkWins.AsNoTracking().ToListAsync(ct),
            StudyCards = await db.StudyCards.AsNoTracking().ToListAsync(ct),
            LearningTopics = await db.LearningTopics.AsNoTracking().ToListAsync(ct),
            DailySkills = await db.DailySkills.AsNoTracking().ToListAsync(ct),
            LearningSessions = await db.LearningSessions.AsNoTracking().ToListAsync(ct),
        };
    }

    public async Task<LifeTask> AddTaskAsync(string title, int? minutes, DateOnly? plannedFor, string? area = null, TaskPriority priority = TaskPriority.Normal, CancellationToken ct = default)
    {
        var task = new LifeTask
        {
            Title = title.Trim(),
            EstimateMinutes = minutes,
            PlannedFor = plannedFor,
            Area = string.IsNullOrWhiteSpace(area) ? null : area.Trim(),
            Priority = priority,
            State = plannedFor is null ? TaskState.Inbox : TaskState.Next,
            CreatedAt = NowUtc,
        };
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.LifeTasks.Add(task);
        await db.SaveChangesAsync(ct);
        return task;
    }

    public async Task SetTaskStateAsync(int id, TaskState state, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var task = await db.LifeTasks.FindAsync([id], ct) ?? throw new KeyNotFoundException();
        task.State = state;
        task.CompletedAt = state == TaskState.Done ? task.CompletedAt ?? NowUtc : null;
        await db.SaveChangesAsync(ct);
    }

    public async Task PlanTaskAsync(int id, DateOnly? day, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var task = await db.LifeTasks.FindAsync([id], ct) ?? throw new KeyNotFoundException();
        task.PlannedFor = day;
        if (day is not null && task.State is TaskState.Inbox or TaskState.Someday) task.State = TaskState.Next;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The weekly review's "what slipped" choice: next week (Monday), someday, or drop.</summary>
    public async Task DecideSlippedAsync(int id, SlipDecision decision, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var task = await db.LifeTasks.FindAsync([id], ct) ?? throw new KeyNotFoundException();
        switch (decision)
        {
            case SlipDecision.NextWeek:
                task.PlannedFor = LifeOsViews.WeekStart(Today).AddDays(7);
                if (task.State is TaskState.Inbox or TaskState.Someday) task.State = TaskState.Next;
                break;
            case SlipDecision.Someday:
                task.State = TaskState.Someday;
                task.PlannedFor = null;
                break;
            case SlipDecision.Drop:
                task.State = TaskState.Dropped;
                task.PlannedFor = null;
                break;
        }
        await db.SaveChangesAsync(ct);
    }

    // ---------- Capacity and check-ins ----------

    public async Task<int> CapacityMinutesAsync(CancellationToken ct = default) =>
        int.TryParse(await settings.GetAsync(CapacityKey, ct), System.Globalization.CultureInfo.InvariantCulture, out var m) && m is >= 30 and <= 16 * 60 ? m : DefaultCapacity;

    public Task SetCapacityMinutesAsync(int minutes, CancellationToken ct = default) =>
        settings.SetAsync(CapacityKey, Math.Clamp(minutes, 30, 16 * 60).ToString(System.Globalization.CultureInfo.InvariantCulture), ct);

    public async Task<CheckIn?> CheckInAsync(DateOnly day, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.CheckIns.AsNoTracking().FirstOrDefaultAsync(c => c.Date == day, ct);
    }

    public async Task<List<CheckIn>> RecentCheckInsAsync(int days, CancellationToken ct = default)
    {
        var from = Today.AddDays(-days + 1);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.CheckIns.AsNoTracking().Where(c => c.Date >= from).OrderBy(c => c.Date).ToListAsync(ct);
    }

    /// <summary>One check-in a day: saving again replaces that day's answers.</summary>
    public async Task SaveCheckInAsync(CheckIn input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var row = await db.CheckIns.FirstOrDefaultAsync(c => c.Date == input.Date, ct);
        if (row is null) { row = new CheckIn { Date = input.Date }; db.CheckIns.Add(row); }
        row.SleepHours = input.SleepHours;
        row.SleepQuality = Clamp(input.SleepQuality);
        row.Energy = Clamp(input.Energy);
        row.Mood = Clamp(input.Mood);
        row.MovementMinutes = input.MovementMinutes;
        row.Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim();
        await db.SaveChangesAsync(ct);
    }

    private static int? Clamp(int? rating) => rating is null ? null : Math.Clamp(rating.Value, 1, 5);

    // ---------- Habits ----------

    public async Task<List<Habit>> HabitsAsync(CancellationToken ct = default)
    {
        var from = Today.AddDays(-90);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Habits.AsNoTracking().Where(h => !h.Archived)
            .Include(h => h.Logs.Where(l => l.Date >= from))
            .OrderBy(h => h.SortOrder).ThenBy(h => h.Id).ToListAsync(ct);
    }

    public async Task<Habit> AddHabitAsync(string name, int targetPerWeek, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var order = await db.Habits.Select(h => (int?)h.SortOrder).MaxAsync(ct) ?? 0;
        var habit = new Habit { Name = name.Trim(), TargetPerWeek = Math.Clamp(targetPerWeek, 1, 7), SortOrder = order + 1, CreatedAt = NowUtc };
        db.Habits.Add(habit);
        await db.SaveChangesAsync(ct);
        return habit;
    }

    public async Task ArchiveHabitAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.Habits.Where(h => h.Id == id).ExecuteUpdateAsync(s => s.SetProperty(h => h.Archived, true), ct);
    }

    /// <summary>Marks or unmarks a habit for a day. Returns whether it is now done.</summary>
    public async Task<bool> ToggleHabitAsync(int habitId, DateOnly day, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var removed = await db.HabitLogs.Where(l => l.HabitId == habitId && l.Date == day).ExecuteDeleteAsync(ct);
        if (removed > 0) return false;
        db.HabitLogs.Add(new HabitLog { HabitId = habitId, Date = day });
        await db.SaveChangesAsync(ct);
        return true;
    }

    // ---------- Projects and goals ----------

    public async Task<List<Project>> ProjectsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Projects.AsNoTracking().Include(p => p.Steps)
            .OrderBy(p => p.State).ThenBy(p => p.Priority).ThenBy(p => p.Name).ToListAsync(ct);
    }

    public async Task SetStepStateAsync(int stepId, StepState state, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var step = await db.ProjectSteps.FindAsync([stepId], ct) ?? throw new KeyNotFoundException();
        step.State = state;
        step.CompletedAt = state == StepState.Done ? step.CompletedAt ?? NowUtc : null;
        await db.SaveChangesAsync(ct);
    }

    public async Task<List<Goal>> GoalsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Goals.AsNoTracking().Where(g => !g.Archived)
            .Include(g => g.Project).ThenInclude(p => p!.Steps)
            .Include(g => g.Entries)
            .OrderBy(g => g.Cadence).ThenBy(g => g.Name).ToListAsync(ct);
    }

    public async Task LogGoalAsync(int goalId, DateOnly day, decimal amount, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.GoalEntries.Add(new GoalEntry { GoalId = goalId, Date = day, Amount = amount });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Takes back the latest entry for that day (the undo for a mistaken +1).</summary>
    public async Task UndoGoalAsync(int goalId, DateOnly day, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var last = await db.GoalEntries.Where(e => e.GoalId == goalId && e.Date == day).OrderByDescending(e => e.Id).FirstOrDefaultAsync(ct);
        if (last is null) return;
        db.GoalEntries.Remove(last);
        await db.SaveChangesAsync(ct);
    }

    // ---------- Schedule ----------

    /// <summary>Blocks that start between two local days (inclusive), for the timeline and the calendar.</summary>
    public async Task<List<ScheduleBlock>> BlocksAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        var start = TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), Zone);
        var end = TimeZoneInfo.ConvertTimeToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), Zone);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ScheduleBlocks.AsNoTracking().Where(b => b.StartUtc >= start && b.StartUtc < end).OrderBy(b => b.StartUtc).ToListAsync(ct);
    }

    public async Task<ScheduleBlock> AddBlockAsync(string title, DateOnly day, TimeOnly start, TimeOnly end, BlockKind kind, CancellationToken ct = default)
    {
        if (end <= start) throw new ArgumentException("A block has to end after it starts.", nameof(end));
        var block = new ScheduleBlock
        {
            Title = title.Trim(),
            StartUtc = TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(start), Zone),
            EndUtc = TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(end), Zone),
            Kind = kind,
        };
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.ScheduleBlocks.Add(block);
        await db.SaveChangesAsync(ct);
        return block;
    }

    public async Task RemoveBlockAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.ScheduleBlocks.Where(b => b.Id == id).ExecuteDeleteAsync(ct);
    }

    // ---------- Weekly review ----------

    public async Task<WeeklyReview?> ReviewAsync(DateOnly weekOf, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.WeeklyReviews.AsNoTracking().FirstOrDefaultAsync(r => r.WeekOf == weekOf, ct);
    }

    public async Task SaveReviewAsync(DateOnly weekOf, bool skipped, IReadOnlyList<string> priorities, string? notes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(priorities);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var row = await db.WeeklyReviews.FirstOrDefaultAsync(r => r.WeekOf == weekOf, ct);
        if (row is null) { row = new WeeklyReview { WeekOf = weekOf }; db.WeeklyReviews.Add(row); }
        row.Skipped = skipped;
        row.FinishedAt = NowUtc;
        row.Priority1 = priorities.ElementAtOrDefault(0);
        row.Priority2 = priorities.ElementAtOrDefault(1);
        row.Priority3 = priorities.ElementAtOrDefault(2);
        row.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        await db.SaveChangesAsync(ct);
    }
}

public enum SlipDecision { NextWeek, Someday, Drop }
