using System.Globalization;
using System.Text.RegularExpressions;
using LifeHub.Core.Finance;

namespace LifeHub.Core.LifeOs;

/// <summary>A step waiting for its project, which is matched by the source record id.</summary>
public sealed record PlannedStep(ProjectStep Step, string ProjectKey);

/// <summary>
/// What an import would add. Built from the backup and the record ids already in LifeHub; nothing is
/// saved until the owner confirms the preview.
/// </summary>
public sealed record PccImportPlan(
    IReadOnlyList<Project> Projects,
    IReadOnlyList<PlannedStep> Steps,
    IReadOnlyList<LifeTask> Tasks,
    IReadOnlyList<Goal> Goals,
    IReadOnlyList<ScheduleBlock> Blocks,
    IReadOnlyList<CheckIn> CheckIns,
    int AlreadyImported,
    IReadOnlyList<string> Problems)
{
    /// <summary>Rows of the Waiting On tab, as tasks in the Waiting state.</summary>
    public IReadOnlyList<LifeTask> Waiting { get; init; } = [];

    /// <summary>Rows of the Decision Log tab.</summary>
    public IReadOnlyList<DecisionEntry> Decisions { get; init; } = [];

    public int Total => Projects.Count + Steps.Count + Tasks.Count + Goals.Count + Blocks.Count + CheckIns.Count + Waiting.Count + Decisions.Count;
}

/// <summary>
/// Reads the Personal Command Center backup (an Airtable export to Google Sheets, one "PCC - …" tab per
/// table). Single-select values carry " [sel…]" and links " [rec…]"; both are stripped, and links are
/// kept as record ids to join steps to projects.
/// </summary>
public static partial class PccImport
{
    public const string ActionsTab = "PCC - Actions";
    public const string ProjectsTab = "PCC - Projects";
    public const string StepsTab = "PCC - Project Steps";
    public const string GoalsTab = "PCC - Goals";
    public const string ScheduleTab = "PCC - Daily Schedule";
    public const string HealthTab = "PCC - Health & Energy";
    public const string WaitingTab = "PCC - Waiting On";
    public const string DecisionsTab = "PCC - Decision Log";

    public static IReadOnlyList<string> Ranges { get; } =
        [$"'{ActionsTab}'!A1:Z2000", $"'{ProjectsTab}'!A1:Z500", $"'{StepsTab}'!A1:Z2000", $"'{GoalsTab}'!A1:Z500", $"'{ScheduleTab}'!A1:Z5000", $"'{HealthTab}'!A1:Z5000"];

    /// <summary>Tabs that later backups added. Read separately, so an older backup without them still imports.</summary>
    public static IReadOnlyList<string> OptionalRanges { get; } = [$"'{WaitingTab}'!A1:Z2000", $"'{DecisionsTab}'!A1:Z2000"];

    private const string Id = "_Record ID";

    // The Waiting On and Decision Log tabs name their id and created columns without the underscore.
    private const string PlainId = "Record ID";

    public static PccImportPlan Plan(IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>> tabs, IReadOnlySet<string> existingKeys, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(tabs);
        ArgumentNullException.ThrowIfNull(existingKeys);
        var problems = new List<string>();
        var already = 0;

        IReadOnlyList<SheetTableRow> Rows(string tab, string key, params string[] required)
        {
            if (!tabs.TryGetValue(tab, out var grid)) { problems.Add($"No \"{tab}\" tab."); return []; }
            var rows = SheetTable.Read(grid, [Id, .. required], key, maxBlankRows: 5);
            if (rows.Count == 0 && grid.Count > 1) problems.Add($"\"{tab}\" has no rows with {string.Join(", ", required)}.");
            return rows.Where(r => !string.IsNullOrWhiteSpace(r[Id])).ToList();
        }

        bool Fresh(SheetTableRow r) => FreshKey(r[Id]!.Trim());

        bool FreshKey(string key)
        {
            if (!existingKeys.Contains(key)) return true;
            already++;
            return false;
        }

        // A missing optional tab is not a problem: older backups don't have it.
        IReadOnlyList<SheetTableRow> PlainRows(string tab, string key, params string[] required) =>
            tabs.TryGetValue(tab, out var grid)
                ? [.. SheetTable.Read(grid, [PlainId, .. required], key, maxBlankRows: 5).Where(r => !string.IsNullOrWhiteSpace(r[PlainId])).Where(r => FreshKey(r[PlainId]!.Trim()))]
                : [];

        var projects = Rows(ProjectsTab, "Project", "Project", "Status").Where(Fresh).Select(r => new Project
        {
            Name = Clean(r["Project"])!,
            Area = Clean(r["Area"]),
            State = ProjectStateOf(Clean(r["Status"])),
            Outcome = Clean(r["Outcome"]),
            NextMilestone = Clean(r["Next Milestone"]),
            TargetDate = SheetValues.Date(r["Target Date"]),
            Priority = PriorityOf(Clean(r["Priority"]), TaskPriority.Medium),
            ProjectType = Clean(r["Project Type"]),
            Notes = Clean(r["Notes"]),
            CreatedAt = Created(r, nowUtc),
            ImportKey = r[Id]!.Trim(),
        }).Where(p => p.Name.Length > 0).ToList();

        var steps = new List<PlannedStep>();
        foreach (var r in Rows(StepsTab, "Step", "Step", "Project").Where(Fresh))
        {
            var projectKey = LinkId(r["Project"]);
            if (projectKey is null) { problems.Add($"Step \"{Clean(r["Step"])}\" has no project, so it was left out."); continue; }
            var state = StepStateOf(Clean(r["Status"]));
            steps.Add(new(new ProjectStep
            {
                Title = Clean(r["Step"])!,
                Phase = Clean(r["Phase"]),
                Sequence = (int)(SheetValues.Money(r["Sequence"]) ?? 0),
                State = state,
                Priority = PriorityOf(Clean(r["Priority"]), TaskPriority.Medium),
                Deliverable = Clean(r["Deliverable"]),
                EstimatedHours = SheetValues.Money(r["Estimated Hours"]),
                TargetDate = SheetValues.Date(r["Target Date"]),
                CompletedAt = state == StepState.Done ? nowUtc : null,
                ImportKey = r[Id]!.Trim(),
            }, projectKey));
        }

        var tasks = Rows(ActionsTab, "Action", "Action", "Status").Where(Fresh).Select(r =>
        {
            var state = TaskStateOf(Clean(r["Status"]));
            var completed = SheetValues.Date(r["Completed Date"]);
            return new LifeTask
            {
                Title = Clean(r["Action"])!,
                Area = Clean(r["Area"]),
                State = state,
                Priority = PriorityOf(Clean(r["Priority"]), TaskPriority.Normal),
                DueDate = SheetValues.Date(r["Due Date"]),
                PlannedFor = SheetValues.Date(r["Focus Date"]),
                Notes = Clean(r["Notes"]),
                Link = Clean(r["Link"]),
                WaitingOn = Clean(r["Waiting On"]),
                CreatedAt = Created(r, nowUtc),
                CompletedAt = state == TaskState.Done ? (completed?.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc) ?? nowUtc) : null,
                ImportKey = r[Id]!.Trim(),
            };
        }).ToList();

        var goals = Rows(GoalsTab, "Goal", "Goal").Where(Fresh).Select(r => new Goal
        {
            Name = Clean(r["Goal"])!,
            Area = Clean(r["Area"]),
            Cadence = CadenceOf(Clean(r["Cadence"])),
            Direction = DirectionOf(Clean(r["Direction"])),
            Target = SheetValues.Money(r["Target"]) ?? 1,
            Unit = Clean(r["Unit"]),
            DueDate = SheetValues.Date(r["Due Date"]),
            CreatedAt = Created(r, nowUtc),
            ImportKey = r[Id]!.Trim(),
        }).ToList();

        var blocks = new List<ScheduleBlock>();
        foreach (var r in Rows(ScheduleTab, "Block", "Block", "Start", "End").Where(Fresh))
        {
            var start = Instant(r["Start"]);
            var end = Instant(r["End"]);
            if (start is null || end is null || end <= start) { problems.Add($"Block \"{Clean(r["Block"])}\" has no usable start and end, so it was left out."); continue; }
            blocks.Add(new ScheduleBlock
            {
                Title = Clean(r["Block"])!,
                StartUtc = start.Value,
                EndUtc = end.Value,
                Area = Clean(r["Area"]),
                Kind = KindOf(Clean(r["Block Type"])),
                Focus = Clean(r["Focus / Outcome"]),
                Energy = EnergyOf(Clean(r["Energy Needed"])),
                Skipped = string.Equals(Clean(r["Status"]), "Skipped", StringComparison.OrdinalIgnoreCase),
                ImportKey = r[Id]!.Trim(),
            });
        }

        var checkIns = Rows(HealthTab, "Date", "Date").Where(Fresh).Select(r => (Row: r, Date: SheetValues.Date(r["Date"])))
            .Where(x => x.Date is not null)
            .Select(x => new CheckIn
            {
                Date = x.Date!.Value,
                SleepHours = SheetValues.Money(x.Row["Sleep Hours"]),
                SleepQuality = Rating(x.Row["Sleep Quality"]),
                Energy = Rating(x.Row["Energy"]),
                Mood = Rating(x.Row["Mood"]),
                MovementMinutes = (int?)SheetValues.Money(x.Row["Movement Minutes"]),
                Notes = Clean(x.Row["Notes"]),
                ImportKey = x.Row[Id]!.Trim(),
            }).ToList();

        var waiting = PlainRows(WaitingTab, "Waiting On", "Waiting On").Select(r =>
        {
            var state = WaitingStateOf(Clean(r["Status"]));
            var resolved = SheetValues.Date(r["Resolved Date"]);
            var started = SheetValues.Date(r["Started Date"]);
            return new LifeTask
            {
                Title = Clean(r["Waiting On"])!,
                Area = Clean(r["Area"]),
                State = state,
                Priority = PriorityOf(Clean(r["Priority"]), TaskPriority.Normal),
                WaitingOn = Clean(r["Counterparty"]),
                DueDate = SheetValues.Date(r["Expected By"]),
                PlannedFor = state == TaskState.Waiting ? SheetValues.Date(r["Follow-Up Date"]) : null,
                Link = Clean(r["Link"]),
                Notes = Clean(r["Notes"]),
                CreatedAt = started?.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc) ?? PlainCreated(r, nowUtc),
                CompletedAt = state is TaskState.Done or TaskState.Dropped ? (resolved?.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc) ?? nowUtc) : null,
                ImportKey = r[PlainId]!.Trim(),
            };
        }).ToList();

        var decisions = PlainRows(DecisionsTab, "Decision", "Decision").Select(r =>
        {
            var created = PlainCreated(r, nowUtc);
            return new DecisionEntry
            {
                Title = Cap(Clean(r["Decision"])!, 300),
                Date = SheetValues.Date(r["Decision Date"]) ?? DateOnly.FromDateTime(created),
                Why = DecisionWhy(r),
                ReviewOn = SheetValues.Date(r["Review Date"]),
                CreatedAt = created,
                ImportKey = r[PlainId]!.Trim(),
            };
        }).ToList();

        return new(projects, steps, tasks, goals, blocks, checkIns, already, problems) { Waiting = waiting, Decisions = decisions };
    }

    /// <summary>"Career [selCiK0QwUD4NVb2n]" → "Career"; links "Job Search [recOQJ…]" → "Job Search".</summary>
    public static string? Clean(string? value)
    {
        var text = SheetValues.Text(value);
        return text is null ? null : SheetValues.Text(Suffix().Replace(text, ""));
    }

    /// <summary>The record id of the first link in a cell: "Job Search System [recOQJ2J9W9iNFiSx]" → "recOQJ2J9W9iNFiSx".</summary>
    public static string? LinkId(string? value)
    {
        var m = value is null ? Match.Empty : LinkPattern().Match(value);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>
    /// The Decision Log's rule is the "why"; notes, what it applies to, a link and a status other
    /// than Active are kept below it, so nothing in the row is lost.
    /// </summary>
    private static string? DecisionWhy(SheetTableRow r)
    {
        var parts = new List<string>();
        if (Clean(r["Rule / Preference"]) is { } rule) parts.Add(rule);
        if (Clean(r["Notes"]) is { } notes) parts.Add(notes);
        if (Clean(r["Applies To"]) is { } applies) parts.Add($"Applies to: {applies}");
        if (Clean(r["Status"]) is { } status && Key(status) != "active") parts.Add($"Status: {status}");
        if (Clean(r["Link"]) is { } link) parts.Add($"Link: {link}");
        return parts.Count == 0 ? null : Cap(string.Join("\n\n", parts), 4000);
    }

    /// <summary>Waiting On statuses: anything resolved is done, anything cancelled is dropped, the rest still waits.</summary>
    public static TaskState WaitingStateOf(string? s) => Key(s) switch
    {
        "resolved" or "received" or "done" or "complete" or "completed" or "closed" => TaskState.Done,
        "dropped" or "cancelled" or "canceled" or "abandoned" => TaskState.Dropped,
        _ => TaskState.Waiting,
    };

    private static string Cap(string s, int max) => s.Length <= max ? s : s[..max];

    public static TaskState TaskStateOf(string? s) => Key(s) switch
    {
        "inbox" => TaskState.Inbox,
        "next" or "todo" => TaskState.Next,
        "scheduled" => TaskState.Scheduled,
        "doing" or "inprogress" => TaskState.Doing,
        "waiting" or "waitingon" or "blocked" => TaskState.Waiting,
        "someday" or "later" => TaskState.Someday,
        "done" or "complete" or "completed" => TaskState.Done,
        "dropped" or "cancelled" or "canceled" => TaskState.Dropped,
        _ => TaskState.Inbox,
    };

    public static ProjectState ProjectStateOf(string? s) => Key(s) switch
    {
        "paused" or "onhold" => ProjectState.Paused,
        "someday" or "idea" => ProjectState.Someday,
        "done" or "complete" or "completed" => ProjectState.Done,
        "dropped" or "cancelled" => ProjectState.Dropped,
        _ => ProjectState.Active,
    };

    public static StepState StepStateOf(string? s) => Key(s) switch
    {
        "next" => StepState.Next,
        "doing" or "inprogress" => StepState.Doing,
        "done" or "complete" or "completed" => StepState.Done,
        _ => StepState.Backlog,
    };

    public static TaskPriority PriorityOf(string? s, TaskPriority fallback) => Key(s) switch
    {
        "top3" => TaskPriority.Top3,
        "high" => TaskPriority.High,
        "medium" => TaskPriority.Medium,
        "normal" => TaskPriority.Normal,
        "low" => TaskPriority.Low,
        _ => fallback,
    };

    public static BlockKind KindOf(string? s) => Key(s) switch
    {
        "anchor" => BlockKind.Anchor,
        "deepwork" => BlockKind.DeepWork,
        "shallowwork" => BlockKind.ShallowWork,
        "recovery" => BlockKind.Recovery,
        "buffer" => BlockKind.Buffer,
        "event" => BlockKind.Event,
        _ => BlockKind.Routine,
    };

    private static GoalCadence CadenceOf(string? s) => Key(s) switch
    {
        "daily" => GoalCadence.Daily,
        "weekly" => GoalCadence.Weekly,
        "monthly" => GoalCadence.Monthly,
        "yearly" or "annual" => GoalCadence.Yearly,
        _ => GoalCadence.ByDate,
    };

    private static GoalDirection DirectionOf(string? s) => Key(s) switch
    {
        "atmost" => GoalDirection.AtMost,
        "exactly" => GoalDirection.Exactly,
        _ => GoalDirection.AtLeast,
    };

    private static EnergyLevel? EnergyOf(string? s) => Key(s) switch
    {
        "low" => EnergyLevel.Low,
        "medium" => EnergyLevel.Medium,
        "high" => EnergyLevel.High,
        _ => null,
    };

    private static int? Rating(string? s) => SheetValues.Money(s) is { } v && v is >= 1 and <= 5 ? (int)Math.Round(v) : null;

    private static DateTime? Instant(string? s) =>
        DateTimeOffset.TryParse(s?.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d.UtcDateTime : null;

    private static DateTime Created(SheetTableRow r, DateTime fallback) => Instant(r["_Created Time"]) ?? fallback;

    private static DateTime PlainCreated(SheetTableRow r, DateTime fallback) => Instant(r["Created Time"]) ?? fallback;

    private static string Key(string? s) => s is null ? "" : new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    [GeneratedRegex(@"\s*\[(?:sel|rec)[A-Za-z0-9]{6,}\]", RegexOptions.CultureInvariant)]
    private static partial Regex Suffix();

    [GeneratedRegex(@"\[(rec[A-Za-z0-9]{6,})\]", RegexOptions.CultureInvariant)]
    private static partial Regex LinkPattern();
}
