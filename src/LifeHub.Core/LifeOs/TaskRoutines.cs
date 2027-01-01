namespace LifeHub.Core.LifeOs;

public sealed record TaskRoutine(string Key, string Title, string Area, int Minutes, RepeatUnit Unit, int Every,
    RepeatFrom From, int StartAfterDays, DayOfWeek? Weekday, string Notes, string Link,
    string? HomeKey = null, string? Room = null, IReadOnlyList<string>? Aliases = null, bool Recommended = true)
{
    public string ImportKey => HomeKey is { } key ? HomeTaskPacks.ImportKey(key) : TaskRoutines.ImportPrefix + Key;
    public HomeTaskTemplate MatchTemplate => new(Key, Title, Room ?? "", Minutes, HomeEffort.Normal, Unit, Every, From, Notes, Aliases ?? []);
    public DateOnly FirstDue(DateOnly today)
    {
        var date = today.AddDays(StartAfterDays);
        if (Weekday is { } weekday) date = date.AddDays(((int)weekday - (int)date.DayOfWeek + 7) % 7);
        return date;
    }
    public TaskEdit Draft(DateOnly today) => MatchTemplate.Draft(today) with { Area = Area, HomeRoom = Room,
        DueDate = FirstDue(today), State = TaskState.Next };
}
public sealed record TaskRoutineGroup(string Key, string Name, string Description, IReadOnlyList<TaskRoutine> Routines);
public sealed record RoutineSelection(string Key, TaskEdit Edit, IReadOnlyList<string> AcknowledgedMatches);
public sealed record RoutineContext(HomePackContext Existing, bool StudySessionsEnabled, IReadOnlyList<Habit> Habits);

/// <summary>Generic, opt-in recurring work. Templates are routines, not payments, medical prescriptions or data writes.</summary>
public static class TaskRoutines
{
    public const string ImportPrefix = "routine:";
    public static bool IsRoutineKey(string? key) => key?.StartsWith(ImportPrefix, StringComparison.Ordinal) == true;
    public static TaskRoutine Find(string key) => Groups.SelectMany(g => g.Routines).SingleOrDefault(t => t.Key == key)
        ?? throw new ArgumentException("Choose a known automatic task.");
    private static TaskRoutine Home(string key, DayOfWeek? weekday, int offset, bool recommended = true)
    {
        var template = HomeTaskPacks.Find(key);
        return new(key, template.Title, HomeCare.Area, template.Minutes, template.Unit, template.Every, template.From, offset, weekday,
            template.Notes, "/lifeos/home", key, template.Room, template.Aliases, recommended);
    }
    private static TaskRoutine Weekly(string key, string title, string area, int minutes, DayOfWeek day, string notes, string link, bool recommended = true, string[]? aliases = null) =>
        new(key, title, area, minutes, RepeatUnit.Week, 1, RepeatFrom.Schedule, 1, day, notes, link, Aliases: aliases, Recommended: recommended);
    private static TaskRoutine Monthly(string key, string title, string area, int minutes, int offset, string notes, string link, int every = 1, bool recommended = true) =>
        new(key, title, area, minutes, RepeatUnit.Month, every, RepeatFrom.Completion, offset, null, notes, link, Recommended: recommended);
    public static IReadOnlyList<TaskRoutineGroup> Groups { get; } =
    [
        new("home", "Home upkeep", "Organization and small resets; existing upkeep calendars are checked before adding.",
        [Home("org-closet", DayOfWeek.Sunday, 1), Home("org-pantry", DayOfWeek.Sunday, 1), Home("org-supplies", null, 14),
            Home("org-seasonal", null, 28), Home("org-media", null, 21, false), Home("counter", null, 1, false), Home("laundry", DayOfWeek.Wednesday, 1)]),
        new("admin", "Personal admin", "Review work only. Nothing pays a bill, changes a subscription or sends a message.",
        [Weekly("admin-bills", "Review upcoming bills", "Money", 10, DayOfWeek.Sunday, "Check actual due dates, scheduled payments and available funding. This task never marks a bill paid.", "/finance/recurring"),
            Weekly("admin-transactions", "Review recent transactions", "Money", 15, DayOfWeek.Sunday, "Review categories and unfamiliar transactions using existing records.", "/finance/review"),
            Weekly("admin-reimbursements", "Check expected reimbursements", "Money", 5, DayOfWeek.Friday, "Check only reimbursements you actually expect. Record receipts once they arrive; no requests are sent.", "/finance/review", false),
            Monthly("admin-subscriptions", "Review active subscriptions", "Money", 15, 14, "Check what you still use and the provider's terms before making any change.", "/finance/recurring"),
            Monthly("admin-documents", "File important personal documents", "Personal admin", 10, 21, "Put newly received documents in their existing folders. Skip if there is nothing to file.", "/lifeos/tasks", recommended: false),
            Weekly("admin-calendar", "Review upcoming appointments", "Personal admin", 5, DayOfWeek.Sunday, "Check the calendar, travel time and anything to prepare. Existing events remain unchanged.", "/calendar"),
            Monthly("admin-records", "Check personal record backups", "Personal admin", 10, 7, "Confirm your existing backup completed. This task does not delete, upload or copy files.", "/settings#backups", recommended: false),
            Monthly("admin-details", "Review personal account details", "Personal admin", 15, 28, "Review contact information and document expiry dates where relevant; avoid unnecessary changes.", "/lifeos/tasks", 3, false)]),
        new("health", "Health routines", "Planning and preparation using your own routine; no duplicate health logging or medical targets.",
        [Weekly("health-meals", "Plan weekday meals", "Health", 15, DayOfWeek.Sunday, "Use your preferences, existing food and upcoming commitments to make a practical plan.", "/lifeos/home"),
            Weekly("health-prep", "Prepare workday meals", "Health", 30, DayOfWeek.Sunday, "Prepare what is useful for the coming days. Combine with existing meal preparation rather than doing it twice.", "/lifeos/home", false),
            Weekly("health-movement", "Choose movement opportunities", "Health", 5, DayOfWeek.Sunday, "Choose activities and times that fit your circumstances. This is planning, not an exercise prescription.", "/lifeos/week"),
            Weekly("health-trends", "Review weekly health trends", "Health", 10, DayOfWeek.Sunday, "Review available imported readings and missing data. Do not duplicate activity logs manually.", "/lifeos/health")]),
        new("learning", "Learning and practice", "Practice and review opportunities that link back to Study; existing study schedules are flagged.",
        [Weekly("learn-focus", "Choose a learning focus", "Learning", 10, DayOfWeek.Sunday, "Choose one small objective and a useful resource. Keep the existing learning plan where it already works.", "/lifeos/study"),
            Weekly("learn-practice", "Practice the chosen topic", "Learning", 30, DayOfWeek.Tuesday, "Continue a lesson or exercise. Existing scheduled Study sessions can cover this work.", "/lifeos/study", aliases: ["Study session", "Learning session", "Study"]),
            Weekly("learn-apply", "Apply learning in a small project", "Learning", 45, DayOfWeek.Thursday, "Use a fictional or personal example and record evidence. Run code locally, not on the LifeHub production server.", "/lifeos/study/labs", false),
            Weekly("learn-review", "Review due learning cards", "Learning", 10, DayOfWeek.Friday, "Review what is actually due in Study. Skip this occurrence if no review is needed.", "/lifeos/study?tab=cards", false),
            Weekly("learn-reflect", "Reflect on learning progress", "Learning", 10, DayOfWeek.Sunday, "Record one result and one next step. Combine with your existing weekly review where appropriate.", "/lifeos/study?tab=progress", false)]),
    ];
    public static IReadOnlyList<HomePackMatch> Matches(TaskRoutine routine, TaskEdit edit, RoutineContext context)
    {
        var matches = HomeTaskPacks.Matches(routine.MatchTemplate, edit, context.Existing, routine.ImportKey).ToList();
        if (matches.Any(m => m.BlocksAddition)) return matches;
        var names = new[] { routine.Title }.Concat(routine.Aliases ?? []).Select(HomeTaskPacks.Normalize).ToHashSet(StringComparer.Ordinal);
        if (HomeTaskPacks.Normalize(edit.Title) != HomeTaskPacks.Normalize(routine.Title)) names = [HomeTaskPacks.Normalize(edit.Title)];
        foreach (var habit in context.Habits.Where(h => !h.Archived && names.Contains(HomeTaskPacks.Normalize(h.Name))))
            matches.Add(new($"habit:{habit.Id}:{HomeTaskPacks.Normalize(habit.Name)}:{habit.TargetPerWeek}", HomePackMatchKind.Task,
                habit.Name, "Existing habit", $"Target {habit.TargetPerWeek} per week", null));
        if (routine.Key == "learn-practice" && context.StudySessionsEnabled)
            matches.Add(new("study:sessions-enabled", HomePackMatchKind.Calendar, "Study sessions", "LifeOS Study",
                "Automatic Study scheduling is already enabled", null));
        return matches;
    }
}
