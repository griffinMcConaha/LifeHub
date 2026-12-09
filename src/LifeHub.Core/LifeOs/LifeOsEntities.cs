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
    public int? ProjectId { get; set; }
    public Project? Project { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    /// <summary>The source record id when imported, so a second import never duplicates.</summary>
    public string? ImportKey { get; set; }

    public bool IsOpen => State is not (TaskState.Done or TaskState.Dropped);
}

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
