using LifeHub.Core.Common;
using LifeHub.Core.LifeOs;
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
        return await db.LifeTasks.AsNoTracking().Include(t => t.Project).Include(t => t.Goal)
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
            HomeStorage = await db.HomeStorage.AsNoTracking().ToListAsync(ct),
            Connections = await db.Connections.AsNoTracking().ToListAsync(ct),
            Decisions = await db.Decisions.AsNoTracking().ToListAsync(ct),
            Wins = await db.WorkWins.AsNoTracking().ToListAsync(ct),
            StudyCards = await db.StudyCards.AsNoTracking().ToListAsync(ct),
            LearningTopics = await db.LearningTopics.AsNoTracking().ToListAsync(ct),
            DailySkills = await db.DailySkills.AsNoTracking().ToListAsync(ct),
            LearningSessions = await db.LearningSessions.AsNoTracking().ToListAsync(ct),
            Routine = await db.RoutineBlocks.AsNoTracking().ToListAsync(ct),
        };
    }

    public async Task<LifeTask> AddTaskAsync(string title, int? minutes, DateOnly? plannedFor, string? area = null, TaskPriority priority = TaskPriority.Normal, CancellationToken ct = default)
    {
        var task = new LifeTask
        {
            Title = title.Trim(),
            EstimateMinutes = minutes,
            PlannedFor = plannedFor,
            Area = TypedText.OrNull(area),
            Priority = priority,
            State = plannedFor is null ? TaskState.Inbox : TaskState.Next,
            CreatedAt = NowUtc,
        };
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.LifeTasks.Add(task);
        await db.SaveChangesAsync(ct);
        return task;
    }

    /// <summary>
    /// A task sent from an iPhone Shortcut (decision 075): into the Inbox, or on Today's list when
    /// <paramref name="today"/> is set. A due date, notes and a link are kept as sent.
    /// </summary>
    public async Task<LifeTask> CaptureTaskAsync(string title, bool today, DateOnly? due, int? minutes, string? notes, string? link, CancellationToken ct = default)
    {
        var task = new LifeTask
        {
            Title = title.Trim(),
            EstimateMinutes = minutes,
            PlannedFor = today ? Today : null,
            DueDate = due,
            Notes = TypedText.OrNull(notes),
            Link = TypedText.OrNull(link),
            State = today ? TaskState.Next : TaskState.Inbox,
            CreatedAt = NowUtc,
        };
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.LifeTasks.Add(task);
        await db.SaveChangesAsync(ct);
        return task;
    }

    /// <summary>
    /// Moves a task to a state. Finishing a repeating task makes its next copy (decision 061), once;
    /// reopening it takes that copy away again while the copy is still open.
    /// </summary>
    public async Task SetTaskStateAsync(int id, TaskState state, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var task = await db.LifeTasks.FindAsync([id], ct) ?? throw new KeyNotFoundException();
        var wasOpen = task.IsOpen;
        task.State = state;
        task.CompletedAt = state == TaskState.Done ? task.CompletedAt ?? NowUtc : null;
        if (task.Repeats && wasOpen && !task.IsOpen) await AddNextCopyAsync(db, task, ct);
        else if (task.Repeats && !wasOpen && task.IsOpen) await RemoveNextCopyAsync(db, task.Id, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>"Skip this time": the occurrence is dropped and the next one is made, as if it were done.</summary>
    public async Task SkipTaskAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var task = await db.LifeTasks.FindAsync([id], ct) ?? throw new KeyNotFoundException();
        if (!task.IsOpen) return;
        task.State = TaskState.Dropped;
        task.CompletedAt = null;
        if (task.Repeats) await AddNextCopyAsync(db, task, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>One task with its project and goal, for the editor.</summary>
    public async Task<LifeTask?> TaskAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.LifeTasks.AsNoTracking().Include(t => t.Project).Include(t => t.Goal).FirstOrDefaultAsync(t => t.Id == id, ct);
    }

    /// <summary>Adds a task (no id) or saves changes to one, from the editor. Returns the saved task.</summary>
    public async Task<LifeTask> SaveTaskAsync(TaskEdit edit, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        var errors = edit.Validate();
        if (errors.Count > 0) throw new ArgumentException(errors[0], nameof(edit));
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        LifeTask task;
        if (edit.Id is { } id)
        {
            task = await db.LifeTasks.FindAsync([id], ct) ?? throw new KeyNotFoundException();
        }
        else
        {
            task = new LifeTask { CreatedAt = NowUtc, State = TaskState.Inbox };
            db.LifeTasks.Add(task);
        }

        ApplyTaskEdit(task, edit);
        await db.SaveChangesAsync(ct);
        return task;
    }

    /// <summary>Shared by single-task editing and an atomic, validated home pack add.</summary>
    internal void ApplyTaskEdit(LifeTask task, TaskEdit edit)
    {
        var dueChanged = task.DueDate != edit.DueDate;
        task.Title = edit.Title.Trim();
        task.Notes = TypedText.OrNull(edit.Notes);
        task.Area = TypedText.OrNull(edit.Area);
        task.HomeRoom = TypedText.OrNull(edit.HomeRoom);
        task.Responsibility = TypedText.OrNull(edit.Responsibility);
        task.HomeEffort = edit.HomeEffort;
        if (edit.RepeatUnit != RepeatUnit.None) task.RepeatStoppedAt = null;
        task.Priority = edit.Priority;
        task.EstimateMinutes = edit.EstimateMinutes;
        task.DueDate = edit.DueDate;
        task.PlannedFor = edit.PlannedFor;
        task.ProjectId = edit.ProjectId;
        task.GoalId = edit.GoalId;
        if (edit.State is { } state && state != task.State)
        {
            task.State = state;
            task.CompletedAt = state == TaskState.Done ? task.CompletedAt ?? NowUtc : null;
        }
        else if (task.State is TaskState.Inbox && (task.PlannedFor is not null || task.DueDate is not null))
        {
            task.State = TaskState.Next;
        }

        task.RepeatUnit = edit.RepeatUnit;
        task.RepeatEvery = edit.RepeatUnit == RepeatUnit.None ? 1 : Math.Clamp(edit.RepeatEvery, 1, TaskRepeats.MaxEvery);
        task.RepeatFrom = edit.RepeatFrom;
        if (task.Repeats)
        {
            // A repeat needs a date to count from: the due date, else the planned day, else today.
            task.DueDate ??= task.PlannedFor ?? Today;
            if (dueChanged || task.RepeatAnchor is null) task.RepeatAnchor = task.DueDate;
        }
        else
        {
            task.RepeatAnchor = null;
        }
    }

    /// <summary>Stops a series and its already-created successor, retaining completed history.</summary>
    public async Task StopRepeatingTaskAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var row = await db.LifeTasks.FindAsync([id], ct) ?? throw new KeyNotFoundException();
        var pending = new List<LifeTask> { row };
        var seen = new HashSet<int>();
        while (pending.Count > 0)
        {
            var ids = new List<int>();
            foreach (var task in pending.Where(t => seen.Add(t.Id)))
            {
                ids.Add(task.Id);
                task.RepeatStoppedAt ??= NowUtc;
                if (task.IsOpen) { task.State = TaskState.Dropped; task.CompletedAt = null; }
            }
            if (ids.Count == 0) break;
            pending = await db.LifeTasks.Where(t => t.RepeatedFromId != null && ids.Contains(t.RepeatedFromId.Value)).ToListAsync(ct);
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Deletes a task for good (the editor asks first). A copy it made forgets where it came from.</summary>
    public async Task DeleteTaskAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.LifeTasks.Where(t => t.RepeatedFromId == id).ExecuteUpdateAsync(s => s.SetProperty(t => t.RepeatedFromId, (int?)null), ct);
        await db.LifeTasks.Where(t => t.Id == id).ExecuteDeleteAsync(ct);
    }

    private async Task AddNextCopyAsync(LifeHubDbContext db, LifeTask task, CancellationToken ct)
    {
        // Done, reopened and done again: the copy from the first time is still there, so don't make another.
        if (await db.LifeTasks.AnyAsync(t => t.RepeatedFromId == task.Id, ct)) return;
        db.LifeTasks.Add(TaskRepeats.NextCopy(task, Today, NowUtc));
    }

    private static async Task RemoveNextCopyAsync(LifeHubDbContext db, int id, CancellationToken ct) =>
        await db.LifeTasks.Where(t => t.RepeatedFromId == id && t.State != TaskState.Done && t.State != TaskState.Dropped).ExecuteDeleteAsync(ct);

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
                // Dropping one month's "pay rent" isn't dropping the rent: the next one still comes.
                if (task.Repeats) await AddNextCopyAsync(db, task, ct);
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
        // A number you change yourself is yours from then on, so Health stops filling it (decision 070).
        if (row.SleepHours != input.SleepHours) row.SleepFromHealth = false;
        if (row.MovementMinutes != input.MovementMinutes) row.MovementFromHealth = false;
        // The same for the ratings Health estimates (decision 082): rate one yourself and it's yours.
        if (row.SleepQuality != Clamp(input.SleepQuality)) row.SleepQualityFromHealth = false;
        if (row.Energy != Clamp(input.Energy)) row.EnergyFromHealth = false;
        row.SleepHours = input.SleepHours;
        row.SleepQuality = Clamp(input.SleepQuality);
        row.Energy = Clamp(input.Energy);
        row.Mood = Clamp(input.Mood);
        row.MovementMinutes = input.MovementMinutes;
        row.Notes = TypedText.OrNull(input.Notes);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Puts Apple Health's numbers on that day's check-in (decision 070), making the row if the day has none.
    /// Numbers you typed are kept. The values themselves are never logged.
    /// </summary>
    public Task<(CheckIn CheckIn, HealthApplied Applied)> SaveHealthAsync(DateOnly day, decimal? sleepHours, int? exerciseMinutes, CancellationToken ct = default) =>
        SaveHealthAsync(day, new HealthNumbers(sleepHours, exerciseMinutes), ct);

    /// <summary>
    /// The same with everything a send carries (decision 082). When the send has heart rate variability or
    /// resting heart rate and leaves energy empty, energy is estimated against the last 30 mornings' readings.
    /// </summary>
    public async Task<(CheckIn CheckIn, HealthApplied Applied)> SaveHealthAsync(DateOnly day, HealthNumbers health, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(health);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (health.Energy is null && (health.HeartRateVariability is not null || health.RestingHeartRate is not null))
        {
            var from = day.AddDays(-HealthImport.BaselineDays);
            var usual = await db.CheckIns.AsNoTracking()
                .Where(c => c.Date >= from && c.Date < day && (c.HeartRateVariability != null || c.RestingHeartRate != null))
                .Select(c => new { c.HeartRateVariability, c.RestingHeartRate }).ToListAsync(ct);
            health = health with
            {
                Energy = HealthImport.EstimateEnergy(health.HeartRateVariability, health.RestingHeartRate, health.SleepHours,
                    [.. usual.Where(u => u.HeartRateVariability != null).Select(u => u.HeartRateVariability!.Value)],
                    [.. usual.Where(u => u.RestingHeartRate != null).Select(u => u.RestingHeartRate!.Value)]),
            };
        }
        var row = await db.CheckIns.FirstOrDefaultAsync(c => c.Date == day, ct);
        var isNew = row is null;
        row ??= new CheckIn { Date = day };
        var applied = HealthImport.Apply(row, health, NowUtc);
        if (isNew && row.HealthUpdatedAt is not null) db.CheckIns.Add(row);
        await db.SaveChangesAsync(ct);
        return (row, applied);
    }

    /// <summary>How many check-ins have a number from Health, and when Health last sent one.</summary>
    public async Task<(int Days, DateTime? LastUtc)> HealthSummaryAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var rows = db.CheckIns.AsNoTracking().Where(c => c.SleepFromHealth || c.MovementFromHealth || c.SleepQualityFromHealth || c.EnergyFromHealth
            || c.RestingHeartRate != null || c.HeartRateVariability != null);
        return (await rows.CountAsync(ct), await rows.MaxAsync(c => c.HealthUpdatedAt, ct));
    }

    /// <summary>
    /// Removes every number Health put on a check-in, keeping what you typed. A check-in left with nothing
    /// on it is deleted. Returns how many check-ins changed.
    /// </summary>
    public async Task<int> ClearHealthDataAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var rows = await db.CheckIns.Where(c => c.SleepFromHealth || c.MovementFromHealth || c.SleepQualityFromHealth || c.EnergyFromHealth
            || c.RestingHeartRate != null || c.HeartRateVariability != null || c.HealthUpdatedAt != null).ToListAsync(ct);
        foreach (var row in rows)
        {
            if (HealthImport.Clear(row)) db.CheckIns.Remove(row);
        }
        await db.SaveChangesAsync(ct);
        return rows.Count;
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

    /// <summary>
    /// Marks a habit done for a day and leaves it done if it already was, so a Shortcut that runs twice
    /// never unmarks it (decision 075). Returns whether it was already done.
    /// </summary>
    public async Task<bool> MarkHabitDoneAsync(int habitId, DateOnly day, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.HabitLogs.AnyAsync(l => l.HabitId == habitId && l.Date == day, ct)) return true;
        db.HabitLogs.Add(new HabitLog { HabitId = habitId, Date = day });
        await db.SaveChangesAsync(ct);
        return false;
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
            StartUtc = ToUtc(day.ToDateTime(start)),
            EndUtc = ToUtc(day.ToDateTime(end)),
            Kind = kind,
        };
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.ScheduleBlocks.Add(block);
        await db.SaveChangesAsync(ct);
        return block;
    }

    /// <summary>A time on the owner's clock as UTC.</summary>
    internal DateTime ToUtc(DateTime local) => LocalTime.ToUtc(local, Zone);

    public async Task RemoveBlockAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.ScheduleBlocks.Where(b => b.Id == id).ExecuteDeleteAsync(ct);
    }

    // ---------- Weekly routine ----------

    /// <summary>The weekly routine, earliest first.</summary>
    public async Task<List<RoutineBlock>> RoutineAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var list = await db.RoutineBlocks.AsNoTracking().Where(r => !r.Archived).ToListAsync(ct);
        return [.. list.OrderBy(r => r.Start).ThenBy(r => r.Title, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Adds a routine block (no id) or saves changes to one.</summary>
    public async Task<RoutineBlock> SaveRoutineAsync(RoutineBlock input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (string.IsNullOrWhiteSpace(input.Title)) throw new ArgumentException("Give it a name.", nameof(input));
        if ((input.Days & RoutineDays.Every) == RoutineDays.None) throw new ArgumentException("Pick at least one day.", nameof(input));
        if (input.End == input.Start) throw new ArgumentException("A block has to end after it starts.", nameof(input));
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var row = input.Id == 0 ? null : await db.RoutineBlocks.FindAsync([input.Id], ct) ?? throw new KeyNotFoundException();
        if (row is null) { row = new RoutineBlock { CreatedAt = NowUtc }; db.RoutineBlocks.Add(row); }
        row.Title = input.Title.Trim();
        row.Days = input.Days & RoutineDays.Every;
        row.Start = input.Start;
        row.End = input.End;
        row.Kind = input.Kind;
        row.Area = TypedText.OrNull(input.Area);
        row.Notes = TypedText.OrNull(input.Notes);
        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task RemoveRoutineAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.RoutineBlocks.Where(r => r.Id == id).ExecuteDeleteAsync(ct);
    }

    // ---------- Week suggestions (decision 066) ----------

    public const string SuggestionPrefsKey = "lifeos.suggestions";
    public const string SuggestionsHandledKey = "lifeos.suggestions.handled";
    private const int MaxHandledKeys = 400;
    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web);

    public async Task<SuggestionPrefs> SuggestionPrefsAsync(CancellationToken ct = default)
    {
        var raw = await settings.GetAsync(SuggestionPrefsKey, ct);
        if (string.IsNullOrWhiteSpace(raw)) return new SuggestionPrefs();
        try { return (System.Text.Json.JsonSerializer.Deserialize<SuggestionPrefs>(raw, Json) ?? new SuggestionPrefs()).Normalised(); }
        catch (System.Text.Json.JsonException) { return new SuggestionPrefs(); }
    }

    public async Task<SuggestionPrefs> SaveSuggestionPrefsAsync(SuggestionPrefs prefs, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(prefs);
        var tidy = prefs.Normalised();
        await settings.SetAsync(SuggestionPrefsKey, System.Text.Json.JsonSerializer.Serialize(tidy, Json), ct);
        return tidy;
    }

    /// <summary>Keys of suggestions already added or dismissed.</summary>
    public async Task<HashSet<string>> HandledSuggestionsAsync(CancellationToken ct = default)
    {
        var raw = await settings.GetAsync(SuggestionsHandledKey, ct);
        if (string.IsNullOrWhiteSpace(raw)) return new(StringComparer.Ordinal);
        try { return new(System.Text.Json.JsonSerializer.Deserialize<List<string>>(raw, Json) ?? [], StringComparer.Ordinal); }
        catch (System.Text.Json.JsonException) { return new(StringComparer.Ordinal); }
    }

    /// <summary>The week's suggestions, from the plan the Week page already built.</summary>
    public async Task<IReadOnlyList<Suggestion>> SuggestionsAsync(WeekPlan plan, IReadOnlyList<RoutineBlock> routine, CancellationToken ct = default)
    {
        var prefs = await SuggestionPrefsAsync(ct);
        if (!prefs.Enabled) return [];
        var capacity = await CapacityMinutesAsync(ct);
        var handled = await HandledSuggestionsAsync(ct);
        var now = TimeOnly.FromDateTime(clock.GetLocalNow().DateTime);
        return WeekSuggestions.For(plan, routine, prefs, capacity, Today, now, handled);
    }

    /// <summary>Does what the suggestion says (a routine block, a block on one day, or a task planned for a day) and returns what changed.</summary>
    public async Task<string> AddSuggestionAsync(Suggestion suggestion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(suggestion);
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        string message;
        if (suggestion.TaskId is { } taskId && suggestion.Date is { } planDay)
        {
            await PlanTaskAsync(taskId, planDay, ct);
            message = $"{suggestion.Title} is planned for {planDay.ToString("dddd", culture)}.";
        }
        else if (suggestion.Weekly && suggestion.Start is { } rs && suggestion.End is { } re)
        {
            var block = await SaveRoutineAsync(new RoutineBlock
            {
                Title = suggestion.Title, Days = suggestion.Days, Start = rs, End = re,
                Kind = suggestion.Kind == SuggestionKind.WindDown ? BlockKind.Recovery : BlockKind.Routine,
            }, ct);
            message = $"Added {block.Title} to your routine: {block.Days.Label()}, {Clocks.Time(block.Start)} to {Clocks.Time(block.End)}.";
        }
        else if (suggestion.Date is { } day && suggestion.Start is { } s && suggestion.End is { } e)
        {
            await AddBlockAsync(suggestion.Title, day, s, e, suggestion.Kind == SuggestionKind.Hobby ? BlockKind.Recovery : BlockKind.Routine, ct);
            message = $"Added {suggestion.Title} on {day.ToString("dddd", culture)} at {Clocks.Time(s)}.";
        }
        else throw new ArgumentException("That suggestion has nothing to add.", nameof(suggestion));
        await MarkHandledAsync(suggestion.Key, ct);
        return message;
    }

    public Task DismissSuggestionAsync(string key, CancellationToken ct = default) => MarkHandledAsync(key, ct);

    /// <summary>Brings back every dismissed suggestion (ones already added stay added).</summary>
    public Task ResetSuggestionsAsync(CancellationToken ct = default) => settings.DeleteAsync(SuggestionsHandledKey, ct);

    private async Task MarkHandledAsync(string key, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        var handled = await HandledSuggestionsAsync(ct);
        if (!handled.Add(key)) return;
        // Keys for weeks more than eight weeks back can't show again; drop them so the list stays small.
        var oldest = WeekSuggestions.WeekPrefix(LifeOsViews.WeekStart(Today).AddDays(-56));
        var keep = handled
            .Where(k => k.Length < 11 || k[4] != '-' || string.CompareOrdinal(k, 0, oldest, 0, 11) >= 0)
            .OrderByDescending(k => k, StringComparer.Ordinal)
            .Take(MaxHandledKeys)
            .ToList();
        await settings.SetAsync(SuggestionsHandledKey, System.Text.Json.JsonSerializer.Serialize(keep, Json), ct);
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
        row.Notes = TypedText.OrNull(notes);
        await db.SaveChangesAsync(ct);
    }
}

public enum SlipDecision { NextWeek, Someday, Drop }
