namespace LifeHub.Core.LifeOs;

// LifeOS data belongs to LifeHub (decision 023). The shapes follow the Personal Command Center
// tables (Actions, Projects, Project Steps, Goals, Daily Schedule, Health & Energy) so the
// one-time import maps across directly. Progress, rates and capacity are never stored: they are
// worked out from these rows when shown (LifeOsViews).

public enum TaskState { Inbox, Next, Scheduled, Doing, Waiting, Someday, Done, Dropped }

public enum TaskPriority { Top3, High, Medium, Normal, Low }

/// <summary>An action: something to do. "Planned" is the day it is meant for (the Today list).</summary>
public class LifeTask
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string? Area { get; set; }
    public TaskState State { get; set; } = TaskState.Inbox;
    public TaskPriority Priority { get; set; } = TaskPriority.Normal;
    public DateOnly? DueDate { get; set; }
    /// <summary>The day it's planned for. Today's list is everything planned for today plus anything due.</summary>
    public DateOnly? PlannedFor { get; set; }
    public int? EstimateMinutes { get; set; }
    public string? Notes { get; set; }
    public string? Link { get; set; }
    public string? WaitingOn { get; set; }
    public string? HomeRoom { get; set; }
    public string? Responsibility { get; set; }
    public HomeEffort HomeEffort { get; set; } = HomeEffort.Normal;
    public DateTime? RepeatStoppedAt { get; set; }
    public int? ProjectId { get; set; }
    public Project? Project { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    /// <summary>The source record id when imported, so a second import never duplicates.</summary>
    public string? ImportKey { get; set; }
    public int? GoalId { get; set; }
    public Goal? Goal { get; set; }

    /// <summary>How often it comes back (decision 061). <see cref="RepeatUnit.None"/> for a one-off.</summary>
    public RepeatUnit RepeatUnit { get; set; }
    /// <summary>Every how many units: 1 for monthly, 3 for every three months.</summary>
    public int RepeatEvery { get; set; } = 1;
    public RepeatFrom RepeatFrom { get; set; }
    /// <summary>The date the schedule counts from, so a task on the 31st comes back to the 31st after a short month.</summary>
    public DateOnly? RepeatAnchor { get; set; }
    /// <summary>For a repeat's next copy: the task it was made from when that one was finished or skipped.</summary>
    public int? RepeatedFromId { get; set; }

    public bool IsOpen => State is not (TaskState.Done or TaskState.Dropped);
    public bool Repeats => RepeatUnit != RepeatUnit.None && RepeatStoppedAt is null;
}

public enum RepeatUnit { None, Day, Week, Month, Year }

/// <summary>On a schedule (rent on the 1st) or counted from the day it was finished (a filter every 3 months).</summary>
public enum RepeatFrom { Schedule, Completion }

public enum ProjectState { Active, Paused, Someday, Done, Dropped }

public class Project
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Area { get; set; }
    public ProjectState State { get; set; } = ProjectState.Active;
    public string? Outcome { get; set; }
    public string? NextMilestone { get; set; }
    public DateOnly? TargetDate { get; set; }
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;
    public string? ProjectType { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? ImportKey { get; set; }
    public List<ProjectStep> Steps { get; set; } = [];
}

public enum StepState { Backlog, Next, Doing, Done }

/// <summary>A milestone-sized step of a project. A project's progress is its done steps over all steps.</summary>
public class ProjectStep
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project? Project { get; set; }
    public string Title { get; set; } = "";
    public string? Phase { get; set; }
    public int Sequence { get; set; }
    public StepState State { get; set; } = StepState.Backlog;
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;
    public string? Deliverable { get; set; }
    public decimal? EstimatedHours { get; set; }
    public DateOnly? TargetDate { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? ImportKey { get; set; }
}

public enum GoalCadence { Daily, Weekly, Monthly, Yearly, ByDate }

public enum GoalDirection { AtLeast, AtMost, Exactly }

/// <summary>
/// A goal is measured one of three ways: by a project's steps (ProjectId), by a Finance goal of the
/// same name (FinanceGoal), or by counting logged entries against a target per cadence.
/// </summary>
public class Goal
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Area { get; set; }
    public GoalCadence Cadence { get; set; } = GoalCadence.ByDate;
    public GoalDirection Direction { get; set; } = GoalDirection.AtLeast;
    public decimal Target { get; set; }
    public string? Unit { get; set; }
    public DateOnly? DueDate { get; set; }
    public int? ProjectId { get; set; }
    public Project? Project { get; set; }
    /// <summary>Name of a goal on the Finance sheet's Goals table; progress then comes from Finance.</summary>
    public string? FinanceGoal { get; set; }
    public bool Archived { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? ImportKey { get; set; }
    public List<GoalEntry> Entries { get; set; } = [];
}

public class GoalEntry
{
    public int Id { get; set; }
    public int GoalId { get; set; }
    public Goal? Goal { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; } = 1;
    public string? Note { get; set; }
}

/// <summary>A routine to keep up. Shown as rolling rates: a missed day lowers the rate, nothing resets.</summary>
public class Habit
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Area { get; set; }
    /// <summary>How many days a week counts as on track (7 = daily).</summary>
    public int TargetPerWeek { get; set; } = 7;
    public int SortOrder { get; set; }
    public bool Archived { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<HabitLog> Logs { get; set; } = [];
}

public class HabitLog
{
    public int HabitId { get; set; }
    public Habit? Habit { get; set; }
    public DateOnly Date { get; set; }
}

public enum BlockKind { Anchor, DeepWork, ShallowWork, Recovery, Buffer, Routine, Event }

public enum EnergyLevel { Low, Medium, High }

/// <summary>A planned block of time on a day (the Daily Schedule). Times are stored in UTC.</summary>
public class ScheduleBlock
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public string? Area { get; set; }
    public BlockKind Kind { get; set; } = BlockKind.Routine;
    public string? Focus { get; set; }
    public EnergyLevel? Energy { get; set; }
    public bool Skipped { get; set; }
    public string? ImportKey { get; set; }
}

/// <summary>
/// A block of the weekly routine (decision 061): the same wall-clock time on chosen weekdays, every week,
/// so it stays at 4 PM across daylight-saving changes. Shown with the day's own blocks; never stored per day.
/// </summary>
public class RoutineBlock
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public RoutineDays Days { get; set; }
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }
    public BlockKind Kind { get; set; } = BlockKind.Routine;
    public string? Area { get; set; }
    public string? Notes { get; set; }
    public bool Archived { get; set; }
    public DateTime CreatedAt { get; set; }

    public bool OnDay(DayOfWeek day) => Days.HasFlag(RoutineDaysExtensions.For(day));
}

[Flags]
public enum RoutineDays
{
    None = 0,
    Monday = 1,
    Tuesday = 2,
    Wednesday = 4,
    Thursday = 8,
    Friday = 16,
    Saturday = 32,
    Sunday = 64,
    Weekdays = Monday | Tuesday | Wednesday | Thursday | Friday,
    Weekend = Saturday | Sunday,
    Every = Weekdays | Weekend,
}

public static class RoutineDaysExtensions
{
    public static RoutineDays For(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => RoutineDays.Monday,
        DayOfWeek.Tuesday => RoutineDays.Tuesday,
        DayOfWeek.Wednesday => RoutineDays.Wednesday,
        DayOfWeek.Thursday => RoutineDays.Thursday,
        DayOfWeek.Friday => RoutineDays.Friday,
        DayOfWeek.Saturday => RoutineDays.Saturday,
        _ => RoutineDays.Sunday,
    };

    /// <summary>Monday first, the order the Week page uses.</summary>
    public static readonly IReadOnlyList<DayOfWeek> WeekOrder =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    /// <summary>"Every day", "Weekdays", "Weekends", or "Mon, Wed, Fri".</summary>
    public static string Label(this RoutineDays days) => days switch
    {
        RoutineDays.Every => "Every day",
        RoutineDays.Weekdays => "Weekdays",
        RoutineDays.Weekend => "Weekends",
        RoutineDays.None => "No days",
        _ => string.Join(", ", WeekOrder.Where(d => days.HasFlag(For(d))).Select(d => d.ToString()[..3])),
    };
}

/// <summary>The daily Health &amp; Energy check-in: honest 1–5 ratings for planning, not diagnosis.</summary>
public class CheckIn
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public decimal? SleepHours { get; set; }
    public int? SleepQuality { get; set; }
    public int? Energy { get; set; }
    public int? Mood { get; set; }
    public int? MovementMinutes { get; set; }
    public string? Notes { get; set; }
    public string? ImportKey { get; set; }

    /// <summary>Sleep hours came from Apple Health (decision 070). Typing your own number turns this off.</summary>
    public bool SleepFromHealth { get; set; }
    /// <summary>Movement minutes came from Apple Health's exercise minutes. Typing your own number turns this off.</summary>
    public bool MovementFromHealth { get; set; }
    /// <summary>When Health last changed this check-in.</summary>
    public DateTime? HealthUpdatedAt { get; set; }

    /// <summary>Sleep quality worked out from Health's sleep stages (decision 082). Rating it yourself turns this off.</summary>
    public bool SleepQualityFromHealth { get; set; }
    /// <summary>Energy estimated from heart rate variability, resting heart rate and sleep (decision 082). Rating it yourself turns this off.</summary>
    public bool EnergyFromHealth { get; set; }
    /// <summary>That morning's resting heart rate from Health, in beats a minute. Kept so energy can compare a day with your usual.</summary>
    public int? RestingHeartRate { get; set; }
    /// <summary>Heart rate variability from Health (SDNN, milliseconds), the night's average. Kept for the same reason.</summary>
    public int? HeartRateVariability { get; set; }

    public bool AnyFromHealth => SleepFromHealth || MovementFromHealth || SleepQualityFromHealth || EnergyFromHealth;
}

/// <summary>A finished (or skipped) weekly review: when, and the top three picked for the next week.</summary>
public class WeeklyReview
{
    public int Id { get; set; }
    /// <summary>The Monday of the week reviewed.</summary>
    public DateOnly WeekOf { get; set; }
    public DateTime FinishedAt { get; set; }
    public bool Skipped { get; set; }
    public string? Priority1 { get; set; }
    public string? Priority2 { get; set; }
    public string? Priority3 { get; set; }
    public string? Notes { get; set; }
}
