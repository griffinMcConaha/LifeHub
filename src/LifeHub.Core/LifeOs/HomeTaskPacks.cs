using System.Text;

namespace LifeHub.Core.LifeOs;

public sealed record HomeTaskTemplate(string Key, string Title, string Room, int Minutes, HomeEffort Effort,
    RepeatUnit Unit, int Every, RepeatFrom From, string Notes, IReadOnlyList<string> Aliases)
{
    public TaskEdit Draft(DateOnly today) => new() { Title = Title, Area = HomeCare.Area, HomeRoom = Room,
        EstimateMinutes = Minutes, HomeEffort = Effort, RepeatUnit = Unit, RepeatEvery = Every,
        RepeatFrom = From, DueDate = Unit == RepeatUnit.None ? null : today, Notes = Notes };
}
public sealed record HomeTaskPack(string Key, string Name, string Description, IReadOnlyList<HomeTaskTemplate> Tasks);
public sealed record HomeCalendarEntry(int CalendarId, string Calendar, string Title, DateOnly Date);
public sealed record HomeCalendarStatus(string Name, DateTime? ReadAt, bool NeedsRefresh);
public sealed record HomePackContext(IReadOnlyList<LifeTask> Tasks, IReadOnlyList<HomeCalendarEntry> Events,
    IReadOnlyList<HomeCalendarStatus> Calendars, DateOnly From, DateOnly Through);
public enum HomePackMatchKind { AlreadyAdded, Task, StoppedTask, Calendar }
public sealed record HomePackMatch(string Key, HomePackMatchKind Kind, string Title, string Source, string Cadence,
    bool? SameCadence, int? TaskId = null)
{
    public bool BlocksAddition => Kind == HomePackMatchKind.AlreadyAdded;
}
public sealed record HomePackSelection(string TemplateKey, TaskEdit Edit, IReadOnlyList<string> AcknowledgedMatches);

/// <summary>Opt-in packs and conservative name matches. No calendar is modified and no match means only
/// that the saved data contains no exact name or known template alias, not that an external chore is absent.</summary>
public static class HomeTaskPacks
{
    public const string ImportPrefix = "homepack:";
    public static bool IsPackKey(string? key) => key?.StartsWith(ImportPrefix, StringComparison.Ordinal) == true;
    public static string ImportKey(string key) => ImportPrefix + Find(key).Key;
    public static HomeTaskTemplate Find(string key) => All.SelectMany(p => p.Tasks).SingleOrDefault(t => t.Key == key)
        ?? throw new ArgumentException("Choose a task from a known home pack.", nameof(key));

    public static IReadOnlyList<HomeTaskPack> All { get; } =
    [
        new("everyday", "Everyday home care", "Small resets and cleaning chores. Check existing upkeep schedules before adding.",
            [.. HomeCare.Starters.Select(s => new HomeTaskTemplate(s.Key, s.Title, s.Room, s.Minutes, s.Effort, s.Unit, s.Every,
                RepeatFrom.Completion, "Use existing storage and supplies. Adjust the schedule to fit your home.", s.Key switch
                {
                    "fridge" => ["Clean fridge", "Clean refrigerator"],
                    "bath" => ["Clean bathroom"],
                    "laundry" => ["Put laundry away"],
                    "desk" => ["Wipe desk and setup"],
                    _ => [],
                }))]),
        new("organization", "Keep things organized", "Organization tasks to complement an existing cleaning calendar; no purchases needed.",
        [
            new("org-closet", "Reset closet and entryway", "Closet", 10, HomeEffort.Low, RepeatUnit.Week, 1, RepeatFrom.Schedule,
                "Return clothes, shoes, accessories and mail to their homes. Keep walking paths clear.", ["Reset shoes and closet floor", "Sort mail and reset the entryway"]),
            new("org-pantry", "Review pantry and leftovers", "Kitchen", 10, HomeEffort.Low, RepeatUnit.Week, 1, RepeatFrom.Schedule,
                "Before groceries, use older food, plan meals and prepare one shopping list. Skip if another routine already covers this.", ["Pantry check", "Review pantry"]),
            new("org-supplies", "Review household supplies", "General", 15, HomeEffort.Low, RepeatUnit.Month, 1, RepeatFrom.Schedule,
                "Check toiletries, laundry, paper and cleaning supplies. List needed replacements; nothing is ordered automatically.", []),
            new("org-seasonal", "Reassess seasonal storage", "Closet", 20, HomeEffort.Normal, RepeatUnit.Month, 3, RepeatFrom.Completion,
                "Review seasonal clothes, accessories and spare electronics using existing storage.", ["Review seasonal storage"]),
            new("org-media", "Rotate displayed media", "Living room", 5, HomeEffort.Low, RepeatUnit.Month, 1, RepeatFrom.Completion,
                "Optional: rotate one existing album or display item, then return everything else to its home. Keep collection records in MediaVault.", ["Rotate media display", "Rotate displayed music"]),
        ]),
        new("reset", "One-time room reset", "Choose rooms to organize in small sessions. These have no deadline or repeat by default.",
        [
            Once("reset-entry", "Assign an entryway landing zone", "Entryway", 15, "Give keys, wallet, work bag and daily shoes a home using an existing shelf or drawer."),
            Once("reset-bedroom", "Clear bedroom floors and surfaces", "Bedroom", 25, "Clear the floor, dresser and nightstand. Keep only items used or intentionally displayed."),
            Once("reset-desk", "Organize the workstation and cables", "Workstation", 30, "Clear unrelated items, group spare electronics and route unused cables away from ventilation and walking paths."),
            Once("reset-kitchen", "Organize cooking and food storage", "Kitchen", 30, "Clear a preparation zone, group daily utensils and match containers to their lids. Use older food first."),
            Once("reset-closet", "Sort clothes and shoes into zones", "Closet", 40, "Group clothing by use and return shoes to their rack. Use the existing Closet view for garment records."),
            Once("reset-bath", "Organize toiletries and cabinets", "Bathroom", 20, "Keep daily-use products accessible and backups together. Separate cleaning supplies from personal care."),
            Once("reset-living", "Organize the media and living area", "Living room", 25, "Group remotes and accessories, clear the table, and keep records upright near the player. Use MediaVault for the collection."),
            Once("reset-storage", "Group spare supplies and electronics", "General", 20, "Give tools, cables and spare supplies a home using storage already available. Coordinate shared-area changes first."),
        ]),
    ];

    private static HomeTaskTemplate Once(string key, string title, string room, int minutes, string notes) =>
        new(key, title, room, minutes, HomeEffort.Normal, RepeatUnit.None, 1, RepeatFrom.Completion, notes, []);

    public static string Normalize(string? title) => string.Concat((title ?? "").Normalize(NormalizationForm.FormKC)
        .Replace("&", "and", StringComparison.Ordinal).Replace("+", "and", StringComparison.Ordinal)
        .Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant));

    private static HashSet<string> Names(HomeTaskTemplate template, TaskEdit edit)
    {
        var names = new HashSet<string>(StringComparer.Ordinal) { Normalize(edit.Title) };
        if (Normalize(edit.Title) == Normalize(template.Title)) names.UnionWith(template.Aliases.Select(Normalize));
        names.Remove(""); return names;
    }

    private static bool SameRoom(string? left, string? right) => string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right) || Normalize(left) == Normalize(right);
    private static string? RoomOf(LifeTask task) => task.HomeRoom ?? (task.Area?.StartsWith("Home /", StringComparison.OrdinalIgnoreCase) == true ? task.Area[6..].Trim() : null);

    public static IReadOnlyList<HomePackMatch> Matches(HomeTaskTemplate template, TaskEdit edit, HomePackContext context, string? stableKey = null)
    {
        var key = stableKey ?? ImportKey(template.Key);
        var tracked = context.Tasks.Where(t => t.ImportKey == key).OrderByDescending(t => t.IsOpen).ThenByDescending(t => t.Id).FirstOrDefault();
        if (tracked is not null) return [new("pack:" + tracked.Id, HomePackMatchKind.AlreadyAdded, tracked.Title,
            tracked.RepeatStoppedAt is not null ? "Previously stopped" : tracked.IsOpen ? "Already in LifeOS" : "Already in task history",
            TaskRepeats.Describe(tracked), null, tracked.Id)];
        var names = Names(template, edit);
        var matches = new List<HomePackMatch>();
        foreach (var task in context.Tasks.Where(t => (t.IsOpen || t.RepeatStoppedAt is not null)
            && names.Contains(Normalize(t.Title)) && SameRoom(RoomOf(t), edit.HomeRoom)).OrderBy(t => t.Id))
        {
            var kind = task.RepeatStoppedAt is not null ? HomePackMatchKind.StoppedTask : HomePackMatchKind.Task;
            matches.Add(new($"task:{task.Id}:{Normalize(task.Title)}:{task.RepeatUnit}:{task.RepeatEvery}:{task.RepeatFrom}:{task.RepeatStoppedAt?.Ticks}", kind,
                task.Title, kind == HomePackMatchKind.StoppedTask ? "Stopped LifeOS task" : "LifeOS task",
                TaskRepeats.Describe(task), task.RepeatUnit == edit.RepeatUnit && task.RepeatEvery == edit.RepeatEvery && task.RepeatFrom == edit.RepeatFrom, task.Id));
        }
        foreach (var group in context.Events.Where(e => names.Contains(Normalize(e.Title))).GroupBy(e => (e.CalendarId, Name: Normalize(e.Title))))
        {
            var dates = group.Select(e => e.Date).Distinct().Order().ToArray();
            var cadence = CalendarCadence(dates);
            var first = group.First();
            matches.Add(new($"calendar:{group.Key.CalendarId}:{group.Key.Name}:{string.Join(',', dates.Select(d => d.DayNumber))}", HomePackMatchKind.Calendar,
                first.Title, first.Calendar, cadence.Label, cadence.Unit is { } unit ? unit == edit.RepeatUnit && cadence.Every == edit.RepeatEvery : null));
        }
        return matches;
    }

    public static string? SelectionProblem(IReadOnlyList<HomePackSelection> selections)
    {
        for (var i = 0; i < selections.Count; i++)
            for (var j = i + 1; j < selections.Count; j++)
            {
                var left = selections[i]; var right = selections[j];
                if (SameRoom(left.Edit.HomeRoom, right.Edit.HomeRoom)
                    && (Names(Find(left.TemplateKey), left.Edit).Contains(Normalize(right.Edit.Title))
                        || Names(Find(right.TemplateKey), right.Edit).Contains(Normalize(left.Edit.Title))))
                    return "Two selected tasks overlap in name and room. Keep one, or change their names or rooms.";
            }
        return null;
    }

    private static (RepeatUnit? Unit, int Every, string Label) CalendarCadence(DateOnly[] dates)
    {
        if (dates.Length < 3) return (null, 0, "Cadence unconfirmed");
        var dayGaps = dates.Zip(dates.Skip(1), (a, b) => b.DayNumber - a.DayNumber).Distinct().ToArray();
        if (dayGaps.Length == 1 && dayGaps[0] is > 0 and <= 28)
        {
            var days = dayGaps[0];
            return days % 7 == 0 ? (RepeatUnit.Week, days / 7, days == 7 ? "Weekly occurrences" : $"Every {days / 7} weeks") : (RepeatUnit.Day, days, $"Every {days} days");
        }
        var months = dates.Zip(dates.Skip(1), (a, b) => (b.Year - a.Year) * 12 + b.Month - a.Month).Distinct().ToArray();
        if (months.Length == 1 && months[0] > 0 && dates.All(d => d.Day == Math.Min(dates.Max(x => x.Day), DateTime.DaysInMonth(d.Year, d.Month))))
            return (RepeatUnit.Month, months[0], months[0] == 1 ? "Monthly occurrences" : $"Every {months[0]} months");
        return (null, 0, "Cadence unconfirmed");
    }
}
