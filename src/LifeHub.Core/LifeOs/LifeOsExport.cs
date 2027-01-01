using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LifeHub.Core.Insights;
using LifeHub.Core.MediaVault.Export;

namespace LifeHub.Core.LifeOs;

/// <summary>Everything LifeOS and Insights store, read at once for an export.</summary>
public sealed record LifeOsExportData(
    IReadOnlyList<LifeTask> Tasks,
    IReadOnlyList<Project> Projects,
    IReadOnlyList<Goal> Goals,
    IReadOnlyList<Habit> Habits,
    IReadOnlyList<ScheduleBlock> Blocks,
    IReadOnlyList<CheckIn> CheckIns,
    IReadOnlyList<WeeklyReview> Reviews,
    IReadOnlyList<Reminder> Reminders)
{
    public IReadOnlyList<Connection> Connections { get; init; } = [];
    public IReadOnlyList<DecisionEntry> Decisions { get; init; } = [];
    public IReadOnlyList<WorkWin> Wins { get; init; } = [];
    public IReadOnlyList<StudyCard> StudyCards { get; init; } = [];
    public IReadOnlyList<LearningTopic> LearningTopics { get; init; } = [];
    public IReadOnlyList<DailySkill> DailySkills { get; init; } = [];
    public IReadOnlyList<LearningSession> LearningSessions { get; init; } = [];
    public IReadOnlyList<RoutineBlock> Routine { get; init; } = [];
    public IReadOnlyList<HomeStorage> HomeStorage { get; init; } = [];
}

/// <summary>
/// LifeOS and reminders as files you can keep: a full JSON with every stored fact (no derived
/// values such as streaks or progress), and a tasks CSV for a spreadsheet. Finance isn't here:
/// it already lives in your own budget sheet.
/// </summary>
public static class LifeOsExport
{
    public const string FormatName = "lifehub-lifeos-export";
    public const int FormatVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private static bool IsHome(LifeTask task) => task.HomeRoom is not null
        || string.Equals(task.Area, HomeCare.Area, StringComparison.OrdinalIgnoreCase)
        || task.Area?.StartsWith("Home /", StringComparison.OrdinalIgnoreCase) == true;

    public static string Json(LifeOsExportData data, DateTime exportedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(data);
        var doc = new Document(FormatName, FormatVersion, exportedAtUtc,
            [.. data.Tasks.OrderBy(t => t.Id).Select(t => new TaskDto(t.Id, t.Title, t.State, t.Priority, t.Area, t.ProjectId, t.DueDate, t.PlannedFor,
                t.EstimateMinutes, t.WaitingOn, t.Link, t.Notes, t.CreatedAt, t.CompletedAt)
                {
                    GoalId = t.GoalId,
                    HomeRoom = t.HomeRoom, Responsibility = t.Responsibility, HomeEffort = IsHome(t) ? t.HomeEffort : null, RepeatStoppedAt = t.RepeatStoppedAt,
                    Repeat = t.RepeatUnit != RepeatUnit.None ? new RepeatDto(t.RepeatUnit, t.RepeatEvery, t.RepeatFrom, t.RepeatAnchor) : null,
                    RepeatedFromId = t.RepeatedFromId,
                })],
            [.. data.Projects.OrderBy(p => p.Id).Select(p => new ProjectDto(p.Id, p.Name, p.State, p.Priority, p.Area, p.ProjectType, p.Outcome,
                p.NextMilestone, p.TargetDate, p.Notes, p.CreatedAt,
                [.. p.Steps.OrderBy(s => s.Sequence).Select(s => new StepDto(s.Title, s.Phase, s.State, s.Priority, s.Deliverable, s.EstimatedHours, s.TargetDate, s.CompletedAt))]))],
            [.. data.Goals.OrderBy(g => g.Id).Select(g => new GoalDto(g.Id, g.Name, g.Area, g.Cadence, g.Direction, g.Target, g.Unit, g.DueDate,
                g.ProjectId, g.FinanceGoal, g.Archived ? true : null, g.CreatedAt,
                [.. g.Entries.OrderBy(e => e.Date).Select(e => new GoalEntryDto(e.Date, e.Amount, e.Note))]))],
            [.. data.Habits.OrderBy(h => h.SortOrder).ThenBy(h => h.Id).Select(h => new HabitDto(h.Name, h.Area, h.TargetPerWeek, h.Archived ? true : null, h.CreatedAt,
                [.. h.Logs.Select(l => l.Date).Order()]))],
            [.. data.Blocks.OrderBy(b => b.StartUtc).Select(b => new BlockDto(b.Title, b.StartUtc, b.EndUtc, b.Kind, b.Area, b.Focus, b.Energy, b.Skipped ? true : null))],
            [.. data.CheckIns.OrderBy(c => c.Date).Select(c => new CheckInDto(c.Date, c.SleepHours, c.SleepQuality, c.Energy, c.Mood, c.MovementMinutes, c.Notes))],
            [.. data.Reviews.OrderBy(r => r.WeekOf).Select(r => new ReviewDto(r.WeekOf, r.FinishedAt, r.Skipped ? true : null,
                [.. new[] { r.Priority1, r.Priority2, r.Priority3 }.OfType<string>()], r.Notes))],
            [.. data.Reminders.OrderBy(r => r.Date).Select(r => new ReminderDto(r.Title, r.Date, r.Time, r.Repeat, r.Link, r.Notes, r.SnoozedUntil, r.CreatedAt, r.DoneAt) { RepeatAnchor = r.RepeatAnchor, StoppedAt = r.StoppedAt })],
            [.. data.Connections.OrderBy(c => c.Name).Select(c => new ConnectionDto(c.Name, c.Context, c.EveryDays, c.LastContact, c.Notes, c.Archived ? true : null, c.CreatedAt))],
            [.. data.Decisions.OrderBy(d => d.Date).ThenBy(d => d.Id).Select(d => new DecisionDto(d.Date, d.Title, d.Why, d.Expected, d.ReviewOn, d.Outcome, d.Verdict, d.ReviewedAt, d.CreatedAt))],
            [.. data.Wins.OrderBy(w => w.Date).ThenBy(w => w.Id).Select(w => new WinDto(w.Date, w.Title, w.Impact, w.Tag, w.CreatedAt))],
            [.. data.StudyCards.OrderBy(c => c.Deck).ThenBy(c => c.Id).Select(c => new StudyCardDto(c.Deck, c.Front, c.Back, c.Box, c.DueOn, c.Reviews, c.Lapses, c.CreatedAt))],
            [.. data.LearningTopics.OrderBy(t => t.CreatedAt).ThenBy(t => t.Id).Select(t => new LearningTopicDto(t.Id, t.Title, t.Area, t.Notes, t.Archived ? true : null, t.CreatedAt))],
            [.. data.DailySkills.OrderBy(d => d.Date).ThenBy(d => d.Id).Select(d => new DailySkillDto(d.Date, d.SkillKey, d.TopicId, d.Title, d.Area, d.Status, d.AnsweredAt, d.Explanation, d.FromCheck ? true : null))],
            [.. data.LearningSessions.OrderBy(l => l.Date).ThenBy(l => l.Id).Select(l => new LearningSessionDto(l.Date, l.Kind, l.Topic, l.Area, l.Minutes, l.Note, l.Right, l.Total, l.CreatedAt, l.SkillKey))])
        {
            HomeStorage = data.HomeStorage,
            Routine = [.. data.Routine.OrderBy(r => r.Start).ThenBy(r => r.Id).Select(r => new RoutineDto(r.Title, r.Days.ToString(), r.Start, r.End, r.Kind, r.Area, r.Notes, r.Archived ? true : null, r.CreatedAt))],
        };
        return JsonSerializer.Serialize(doc, Options);
    }

    public static readonly string[] TaskHeader =
        ["Title", "State", "Priority", "Area", "Project", "Due", "Planned for", "Estimate (min)", "Waiting on", "Created", "Completed", "Notes", "Repeats", "Room", "Responsibility", "Effort", "Repeat stopped"];

    /// <summary>One row per task, RFC 4180 quoting, formula-safe, like the collection CSV.</summary>
    public static string TasksCsv(IEnumerable<LifeTask> tasks)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        var sb = new StringBuilder();
        Row(sb, TaskHeader);
        foreach (var t in tasks.OrderBy(t => t.Id))
        {
            Row(sb,
            [
                t.Title, LifeOsViews.StateLabel(t.State), LifeOsViews.PriorityLabel(t.Priority), t.Area ?? "", t.Project?.Name ?? "",
                Day(t.DueDate), Day(t.PlannedFor), t.EstimateMinutes?.ToString(CultureInfo.InvariantCulture) ?? "", t.WaitingOn ?? "",
                t.CreatedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                t.CompletedAt?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "", t.Notes ?? "",
                t.RepeatUnit != RepeatUnit.None ? TaskRepeats.Describe(t) : "",
                t.HomeRoom ?? "", t.Responsibility ?? "", IsHome(t) ? t.HomeEffort.ToString() : "",
                t.RepeatStoppedAt?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
            ]);
        }
        return sb.ToString();
    }

    private static string Day(DateOnly? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";

    private static void Row(StringBuilder sb, IReadOnlyList<string> fields)
    {
        for (var i = 0; i < fields.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(CollectionCsv.Escape(fields[i]));
        }
        sb.Append("\r\n");
    }

    public sealed record Document(string Format, int Version, DateTime ExportedAt,
        IReadOnlyList<TaskDto> Tasks, IReadOnlyList<ProjectDto> Projects, IReadOnlyList<GoalDto> Goals, IReadOnlyList<HabitDto> Habits,
        IReadOnlyList<BlockDto> Schedule, IReadOnlyList<CheckInDto> CheckIns, IReadOnlyList<ReviewDto> WeeklyReviews, IReadOnlyList<ReminderDto> Reminders,
        IReadOnlyList<ConnectionDto> Connections, IReadOnlyList<DecisionDto> Decisions, IReadOnlyList<WinDto> WorkWins, IReadOnlyList<StudyCardDto> StudyCards,
        IReadOnlyList<LearningTopicDto> LearningTopics, IReadOnlyList<DailySkillDto> DailySkills, IReadOnlyList<LearningSessionDto> LearningLog)
    {
        /// <summary>The weekly routine (decision 061). Days is a list such as "Monday, Wednesday".</summary>
        public IReadOnlyList<RoutineDto> Routine { get; init; } = [];
        public IReadOnlyList<HomeStorage> HomeStorage { get; init; } = [];
    }
    public sealed record RoutineDto(string Title, string Days, TimeOnly Start, TimeOnly End, BlockKind Kind, string? Area, string? Notes, bool? Archived, DateTime CreatedAt);
    /// <summary>How a task comes back: every <c>Every</c> units, counted from the calendar (Anchor) or from when it's done.</summary>
    public sealed record RepeatDto(RepeatUnit Unit, int Every, RepeatFrom From, DateOnly? Anchor);
    public sealed record LearningTopicDto(int Id, string Title, string? Area, string? Notes, bool? Archived, DateTime CreatedAt);
    public sealed record DailySkillDto(DateOnly Date, string? SkillKey, int? TopicId, string Title, string? Area, DailySkillStatus Status, DateTime? AnsweredAt,
        string? Explanation = null, bool? FromCheck = null);
    public sealed record LearningSessionDto(DateOnly Date, LearningKind Kind, string Topic, string? Area, int Minutes, string? Note, int? Right, int? Total, DateTime CreatedAt, string? SkillKey = null);
    public sealed record ConnectionDto(string Name, string? Context, int? EveryDays, DateOnly? LastContact, string? Notes, bool? Archived, DateTime CreatedAt);
    public sealed record DecisionDto(DateOnly Date, string Title, string? Why, string? Expected, DateOnly? ReviewOn, string? Outcome, DecisionVerdict? Verdict, DateTime? ReviewedAt, DateTime CreatedAt);
    public sealed record WinDto(DateOnly Date, string Title, string? Impact, string? Tag, DateTime CreatedAt);
    public sealed record StudyCardDto(string Deck, string Front, string Back, int Box, DateOnly DueOn, int Reviews, int Lapses, DateTime CreatedAt);
    public sealed record TaskDto(int Id, string Title, TaskState State, TaskPriority Priority, string? Area, int? ProjectId, DateOnly? Due, DateOnly? PlannedFor,
        int? EstimateMinutes, string? WaitingOn, string? Link, string? Notes, DateTime CreatedAt, DateTime? CompletedAt)
    {
        public int? GoalId { get; init; }
        public string? HomeRoom { get; init; }
        public string? Responsibility { get; init; }
        public HomeEffort? HomeEffort { get; init; }
        public DateTime? RepeatStoppedAt { get; init; }
        public RepeatDto? Repeat { get; init; }
        /// <summary>The finished or skipped occurrence this one was made from.</summary>
        public int? RepeatedFromId { get; init; }
    }
    public sealed record StepDto(string Title, string? Phase, StepState State, TaskPriority Priority, string? Deliverable, decimal? EstimatedHours, DateOnly? TargetDate, DateTime? CompletedAt);
    public sealed record ProjectDto(int Id, string Name, ProjectState State, TaskPriority Priority, string? Area, string? Type, string? Outcome, string? NextMilestone,
        DateOnly? TargetDate, string? Notes, DateTime CreatedAt, IReadOnlyList<StepDto> Steps);
    public sealed record GoalEntryDto(DateOnly Date, decimal Amount, string? Note);
    public sealed record GoalDto(int Id, string Name, string? Area, GoalCadence Cadence, GoalDirection Direction, decimal Target, string? Unit, DateOnly? Due,
        int? ProjectId, string? FinanceGoal, bool? Archived, DateTime CreatedAt, IReadOnlyList<GoalEntryDto> Entries);
    public sealed record HabitDto(string Name, string? Area, int TargetPerWeek, bool? Archived, DateTime CreatedAt, IReadOnlyList<DateOnly> DoneOn);
    public sealed record BlockDto(string Title, DateTime StartUtc, DateTime EndUtc, BlockKind Kind, string? Area, string? Focus, EnergyLevel? Energy, bool? Skipped);
    public sealed record CheckInDto(DateOnly Date, decimal? SleepHours, int? SleepQuality, int? Energy, int? Mood, int? MovementMinutes, string? Notes);
    public sealed record ReviewDto(DateOnly WeekOf, DateTime FinishedAt, bool? Skipped, IReadOnlyList<string> Priorities, string? Notes);
    public sealed record ReminderDto(string Title, DateOnly Date, TimeOnly? Time, ReminderRepeat Repeat, string? Link, string? Notes, DateTime? SnoozedUntil, DateTime CreatedAt, DateTime? DoneAt) { public DateOnly? RepeatAnchor { get; init; } public DateTime? StoppedAt { get; init; } }
}
