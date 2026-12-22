using System.Globalization;
using System.Text.RegularExpressions;
using LifeHub.Core.Calendar;

namespace LifeHub.Core.LifeOs;

public sealed record CapacityView(int PlannedMinutes, int CapacityMinutes, string Basis)
{
    public double Ratio => CapacityMinutes <= 0 ? 0 : PlannedMinutes / (double)CapacityMinutes;
    public bool Over => PlannedMinutes > CapacityMinutes;
    public bool Near => !Over && Ratio > 0.8;
}

public sealed record HabitView(Habit Habit, IReadOnlyList<bool> Last7, int DoneLast7, int Rate30, IReadOnlyList<bool> Last84, bool DoneToday);

public sealed record GoalProgress(decimal Current, decimal Target, string Summary)
{
    public double Ratio => Target <= 0 ? 0 : Math.Clamp((double)(Current / Target), 0, 1);
}

public sealed record TimelineItem(DateTime StartLocal, DateTime EndLocal, string Title, string Kind, string? Detail, bool Past, int? BlockId, int? RoutineId = null, string? Calendar = null)
{
    /// <summary>Read from a linked calendar (decision 085): shown, never edited in LifeHub.</summary>
    public bool Linked => Calendar is not null;
}

/// <summary>A repeat that falls on a day but has no row yet: the copy is made when the current one is done.</summary>
public sealed record ProjectedTask(LifeTask Source, DateOnly Date);

/// <summary>One day of the Week page.</summary>
public sealed record WeekDay(DateOnly Date, IReadOnlyList<LifeTask> Tasks, IReadOnlyList<ProjectedTask> Repeats, IReadOnlyList<TimelineItem> Schedule, IReadOnlyList<LinkedEvent>? AllDay = null)
{
    /// <summary>All-day events from linked calendars (decision 085), like a birthday or a day off.</summary>
    public IReadOnlyList<LinkedEvent> AllDayEvents => AllDay ?? [];

    /// <summary>Open tasks' minutes, a guess of 30 for those with no estimate, as on Today.</summary>
    public int PlannedMinutes => Tasks.Where(t => t.IsOpen).Sum(t => t.EstimateMinutes ?? LifeOsViews.DefaultEstimate);
}

public sealed record WeekPlan(IReadOnlyList<WeekDay> Days, IReadOnlyList<LifeTask> Unplanned);

public sealed record QuickTask(string Title, int? Minutes);

/// <summary>
/// Everything LifeOS shows that is worked out rather than typed in: today's list, capacity, habit
/// rates, progress, the weekly review. Plain rules over stored rows; nothing here is stored.
/// </summary>
public static partial class LifeOsViews
{
    /// <summary>Minutes assumed for a task with no estimate, so it still counts against the day.</summary>
    public const int DefaultEstimate = 30;

    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>
    /// The week a review looks back on: this week from Saturday, otherwise the week just finished
    /// (Monday's review covers the week before).
    /// </summary>
    public static DateOnly ReviewWeek(DateOnly today) =>
        today.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? WeekStart(today) : WeekStart(today).AddDays(-7);

    public static IReadOnlyList<DateOnly> Week(DateOnly day)
    {
        var start = WeekStart(day);
        return Enumerable.Range(0, 7).Select(start.AddDays).ToList();
    }

    /// <summary>
    /// Today's list: open tasks planned for today or earlier (carried over), open tasks due by today,
    /// and what was finished today. Highest priority first, then due date.
    /// </summary>
    public static IReadOnlyList<LifeTask> Today(IEnumerable<LifeTask> tasks, DateOnly today, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        return tasks.Where(t =>
                t.IsOpen ? (t.PlannedFor <= today || t.DueDate <= today) && t.State is not (TaskState.Someday or TaskState.Waiting)
                : t.State == TaskState.Done && t.CompletedAt is { } c && LocalDate(c, zone) == today)
            .OrderBy(t => t.IsOpen ? 0 : 1)
            .ThenBy(t => t.Priority)
            .ThenBy(t => t.DueDate ?? DateOnly.MaxValue)
            .ThenBy(t => t.Id)
            .ToList();
    }

    /// <summary>Under this much sleep, a day with no energy rating plans like a low-energy one (decision 078).</summary>
    public const decimal ShortNightHours = 6m;

    /// <summary>
    /// Planned minutes against the day's capacity. Capacity starts from the owner's setting and follows
    /// the morning check-in: low energy (1–2) takes a third off, high energy (5) adds an hour. With no
    /// energy rating, a short night (under <see cref="ShortNightHours"/>, from Health or typed) takes the
    /// same third off, so the day adjusts without a check-in (decision 078). A rating always wins.
    /// </summary>
    public static CapacityView Capacity(IEnumerable<LifeTask> todayTasks, int baseMinutes, CheckIn? checkIn)
    {
        ArgumentNullException.ThrowIfNull(todayTasks);
        var planned = todayTasks.Where(t => t.IsOpen).Sum(t => t.EstimateMinutes ?? DefaultEstimate);
        if (checkIn?.Energy is null && checkIn?.SleepHours is { } sleep and > 0 && sleep < ShortNightHours)
        {
            return new(planned, baseMinutes * 2 / 3, $"{sleep.ToString("0.#", CultureInfo.InvariantCulture)} hours of sleep last night, so a lighter day");
        }
        return checkIn?.Energy switch
        {
            <= 2 and > 0 => new(planned, baseMinutes * 2 / 3, $"{EnergyWords(checkIn)} {checkIn.Energy} of 5 this morning, so a lighter day"),
            5 => new(planned, baseMinutes + 60, $"{EnergyWords(checkIn)} 5 of 5 this morning"),
            _ => new(planned, baseMinutes, checkIn?.Energy is null ? "Your usual day" : $"{EnergyWords(checkIn)} {checkIn.Energy} of 5 this morning"),
        };
    }

    // Health's estimate says so, so a lighter day never reads as something you rated (decision 082).
    private static string EnergyWords(CheckIn c) => c.EnergyFromHealth ? "Health estimates energy" : "Energy";

    public static HabitView Habit(Habit habit, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(habit);
        var days = habit.Logs.Select(l => l.Date).ToHashSet();
        bool[] Range(int n) => Enumerable.Range(0, n).Select(i => days.Contains(today.AddDays(i - n + 1))).ToArray();
        var last7 = Range(7);
        var last30 = Range(30);
        return new(habit, last7, last7.Count(d => d), (int)Math.Round(last30.Count(d => d) * 100.0 / 30), Range(84), days.Contains(today));
    }

    public static (int Done, int Total) ProjectProgress(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return (project.Steps.Count(s => s.State == StepState.Done), project.Steps.Count);
    }

    /// <summary>The next steps to work on: in progress first, then "Next", then backlog by sequence.</summary>
    public static IReadOnlyList<ProjectStep> NextSteps(Project project, int max = 3) =>
        project.Steps.Where(s => s.State != StepState.Done)
            .OrderBy(s => s.State switch { StepState.Doing => 0, StepState.Next => 1, _ => 2 })
            .ThenBy(s => s.Sequence).ThenBy(s => s.Id)
            .Take(max).ToList();

    /// <param name="financeGoal">Allocated and target of the Finance goal of the same name, when the goal links one.</param>
    public static GoalProgress Progress(Goal goal, DateOnly today, (decimal Allocated, decimal Target)? financeGoal = null)
    {
        ArgumentNullException.ThrowIfNull(goal);
        if (goal.Project is { } p)
        {
            var (done, total) = ProjectProgress(p);
            return new(done, total, $"{done} of {total} steps");
        }
        if (financeGoal is { } f)
        {
            return new(f.Allocated, f.Target, "From Finance");
        }
        var from = PeriodStart(goal.Cadence, today);
        var current = goal.Entries.Where(e => from is null || (e.Date >= from && e.Date <= today)).Sum(e => e.Amount);
        var unit = string.IsNullOrWhiteSpace(goal.Unit) ? "" : " " + goal.Unit;
        var period = goal.Cadence switch
        {
            GoalCadence.Daily => " today",
            GoalCadence.Weekly => " this week",
            GoalCadence.Monthly => " this month",
            GoalCadence.Yearly => " this year",
            _ => "",
        };
        return new(current, goal.Target, $"{Num(current)} of {Num(goal.Target)}{unit}{period}");
    }

    public static DateOnly? PeriodStart(GoalCadence cadence, DateOnly today) => cadence switch
    {
        GoalCadence.Daily => today,
        GoalCadence.Weekly => WeekStart(today),
        GoalCadence.Monthly => new DateOnly(today.Year, today.Month, 1),
        GoalCadence.Yearly => new DateOnly(today.Year, 1, 1),
        _ => null,
    };

    /// <summary>A day in order: schedule blocks plus timed nothing else; tasks stay on the Today list.</summary>
    public static IReadOnlyList<TimelineItem> Timeline(IEnumerable<ScheduleBlock> blocks, DateOnly day, TimeZoneInfo zone, DateTime nowUtc) =>
        Timeline(blocks, [], day, zone, nowUtc);

    /// <summary>
    /// A day in order: that day's blocks, the weekly routine's blocks for its weekday, and timed events from linked
    /// calendars that start that day (decision 085).
    /// </summary>
    public static IReadOnlyList<TimelineItem> Timeline(IEnumerable<ScheduleBlock> blocks, IEnumerable<RoutineBlock> routine, DateOnly day, TimeZoneInfo zone, DateTime nowUtc,
        IEnumerable<LinkedEvent>? linked = null)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(routine);
        var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), zone);
        var dayBlocks = blocks
            .Select(b => (Block: b, Start: TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(b.StartUtc, DateTimeKind.Utc), zone), End: TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(b.EndUtc, DateTimeKind.Utc), zone)))
            .Where(x => DateOnly.FromDateTime(x.Start) == day && !x.Block.Skipped)
            .Select(x => new TimelineItem(x.Start, x.End, x.Block.Title, KindLabel(x.Block.Kind), x.Block.Focus, x.Block.EndUtc <= nowUtc, x.Block.Id));
        // Routine times are wall-clock, so 4 PM is 4 PM on both sides of a daylight-saving change.
        var routineItems = routine
            .Where(r => !r.Archived && r.OnDay(day.DayOfWeek))
            .Select(r => (Routine: r, Start: day.ToDateTime(r.Start), End: r.End > r.Start ? day.ToDateTime(r.End) : day.AddDays(1).ToDateTime(r.End)))
            .Select(x => new TimelineItem(x.Start, x.End, x.Routine.Title, "Routine", x.Routine.Notes, x.End <= nowLocal, null, x.Routine.Id));
        var linkedItems = (linked ?? [])
            .Where(e => !e.AllDay && e.StartDate == day)
            .Select(e => new TimelineItem(
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(e.StartUtc, DateTimeKind.Utc), zone),
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(e.EndUtc, DateTimeKind.Utc), zone),
                e.Title, "Calendar", null, e.EndUtc <= nowUtc, null, null, e.Calendar?.Name ?? "Calendar"));
        return dayBlocks.Concat(routineItems).Concat(linkedItems).OrderBy(i => i.StartLocal).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// The Week page: each day's tasks (planned for it, or due that day when not planned), the copies repeats
    /// will make that week, and the day's blocks and routine. In the current week, anything carried over or
    /// overdue sits on today, as on the Today list. Copies a repeat will make show after today only, since finishing
    /// it today would skip any date already reached. Open tasks with no day and no due date go in the tray.
    /// </summary>
    public static WeekPlan Week(IEnumerable<LifeTask> tasks, IEnumerable<ScheduleBlock> blocks, IEnumerable<RoutineBlock> routine,
        DateOnly weekStart, DateOnly today, TimeZoneInfo zone, DateTime nowUtc, IEnumerable<LinkedEvent>? linked = null)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        var all = tasks.ToList();
        var blockList = blocks.ToList();
        var routineList = routine.ToList();
        var linkedList = (linked ?? []).ToList();
        var weekEnd = weekStart.AddDays(6);
        var thisWeek = today >= weekStart && today <= weekEnd;

        DateOnly? DayFor(LifeTask t)
        {
            if (!t.IsOpen)
                return t.State == TaskState.Done && t.CompletedAt is { } c ? LocalDate(c, zone) : null;
            if (t.State is TaskState.Someday or TaskState.Waiting) return null;
            if ((t.PlannedFor ?? t.DueDate) is not { } d) return null;
            // Planned for an earlier day but due later: it still counts as carried over to today.
            var late = (t.PlannedFor is { } p && p < today) || (t.DueDate is { } due && due < today);
            return thisWeek && late ? today : d;
        }

        var placed = all.Select(t => (Task: t, Day: DayFor(t))).Where(x => x.Day is { } d && d >= weekStart && d <= weekEnd).ToList();
        var days = Enumerable.Range(0, 7).Select(i =>
        {
            var day = weekStart.AddDays(i);
            var dayTasks = placed.Where(x => x.Day == day).Select(x => x.Task)
                .OrderBy(t => t.IsOpen ? 0 : 1).ThenBy(t => t.Priority).ThenBy(t => t.DueDate ?? DateOnly.MaxValue).ThenBy(t => t.Id).ToList();
            var repeats = all.SelectMany(t => TaskRepeats.Upcoming(t, day, day).Select(d => new ProjectedTask(t, d)))
                .Where(r => r.Date > today).OrderBy(r => r.Source.Title, StringComparer.OrdinalIgnoreCase).ToList();
            var allDay = linkedList.Where(e => e.AllDay && e.OnDay(day)).OrderBy(e => e.Title, StringComparer.OrdinalIgnoreCase).ToList();
            return new WeekDay(day, dayTasks, repeats, Timeline(blockList, routineList, day, zone, nowUtc, linkedList), allDay);
        }).ToList();

        var unplanned = all.Where(t => t.IsOpen && t.State is not (TaskState.Someday or TaskState.Waiting) && t.PlannedFor is null && t.DueDate is null)
            .OrderBy(t => t.Priority).ThenBy(t => t.Id).ToList();
        return new WeekPlan(days, unplanned);
    }

    public static string KindLabel(BlockKind kind) => kind switch
    {
        BlockKind.DeepWork => "Deep work",
        BlockKind.ShallowWork => "Shallow work",
        _ => kind.ToString(),
    };

    public static string PriorityLabel(TaskPriority priority) => priority == TaskPriority.Top3 ? "Top 3" : priority.ToString();

    public static string StateLabel(TaskState state) => state switch
    {
        TaskState.Doing => "In progress",
        _ => state.ToString(),
    };

    /// <summary>Done in the week starting <paramref name="weekStart"/>, newest first.</summary>
    public static IReadOnlyList<LifeTask> DoneInWeek(IEnumerable<LifeTask> tasks, DateOnly weekStart, TimeZoneInfo zone) =>
        tasks.Where(t => t.State == TaskState.Done && t.CompletedAt is { } c && LocalDate(c, zone) is var d && d >= weekStart && d < weekStart.AddDays(7))
            .OrderByDescending(t => t.CompletedAt).ToList();

    /// <summary>Open tasks that were planned or due in the week and didn't happen. Decided once in the review.</summary>
    public static IReadOnlyList<LifeTask> Slipped(IEnumerable<LifeTask> tasks, DateOnly weekStart, DateOnly today) =>
        tasks.Where(t => t.IsOpen && t.State != TaskState.Someday
                && ((t.PlannedFor is { } p && p >= weekStart && p < today) || (t.DueDate is { } d && d >= weekStart && d < today)))
            .OrderBy(t => t.Priority).ThenBy(t => t.Id).ToList();

    /// <summary>
    /// Candidates for next week's top three: what slipped, then open Top 3 / High tasks, then each active
    /// project's next step. Suggestions only; the owner picks.
    /// </summary>
    public static IReadOnlyList<string> TopThreeIdeas(IEnumerable<LifeTask> tasks, IEnumerable<Project> projects, DateOnly weekStart, DateOnly today, int max = 6)
    {
        var list = tasks.ToList();
        var ideas = Slipped(list, weekStart, today).Select(t => t.Title)
            .Concat(list.Where(t => t.IsOpen && t.Priority <= TaskPriority.High && t.State is not (TaskState.Someday or TaskState.Waiting)).OrderBy(t => t.Priority).ThenBy(t => t.DueDate ?? DateOnly.MaxValue).Select(t => t.Title))
            .Concat(projects.Where(p => p.State == ProjectState.Active).SelectMany(p => NextSteps(p, 1)).Select(s => s.Title));
        return ideas.Distinct(StringComparer.OrdinalIgnoreCase).Take(max).ToList();
    }

    /// <summary>"Call mom 15m", "Write case study 1h 30m", "Taxes 90 min" → title and minutes.</summary>
    public static QuickTask ParseQuick(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.Trim();
        var m = DurationAtEnd().Match(trimmed);
        if (!m.Success || m.Index == 0) return new(trimmed, null);
        var hours = m.Groups["h"].Success ? int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture) : 0;
        var minutes = m.Groups["m"].Success ? int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture) : 0;
        var total = hours * 60 + minutes;
        return total is > 0 and <= 24 * 60 ? new(trimmed[..m.Index].TrimEnd(), total) : new(trimmed, null);
    }

    public static string Duration(int minutes) =>
        minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60}h" : $"{minutes / 60}h {minutes % 60}m";

    public static DateOnly LocalDate(DateTime utc, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone));

    private static string Num(decimal v) => v.ToString(v == Math.Round(v) ? "N0" : "N1", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\s+(?:(?<h>\d{1,2})\s*h(?:ours?|rs?)?)?\s*(?:(?<m>\d{1,3})\s*m(?:in(?:utes?|s)?)?)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DurationAtEnd();
}
