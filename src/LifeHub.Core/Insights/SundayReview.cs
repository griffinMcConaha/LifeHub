using System.Globalization;
using LifeHub.Core.Common;
using LifeHub.Core.LifeOs;
using LifeHub.Core.MediaVault;

namespace LifeHub.Core.Insights;

// The Sunday review (decision 075): one page each week, worked out on every visit from stored rows,
// like Year in review. Nothing about it is saved and nothing in it is estimated.

/// <summary>A copy added to the collection, flattened for the week.</summary>
public sealed record WeekAdd(DateTime AddedAtUtc, string Title, string Artist, MediaType Kind, ReleaseFormat Format);

/// <summary>An unpaid bill due in the week ahead. Names only: the page doesn't need the amount.</summary>
public sealed record WeekBill(string Name, DateOnly Due);

/// <summary>
/// Everything the review reads. <see cref="CheckIns"/>, <see cref="Habits"/> and <see cref="Tasks"/> should
/// cover <see cref="SundayReviews.TrendWeeks"/> weeks up to the end of the week, for the trend.
/// </summary>
public sealed record SundayInputs(
    DateOnly WeekOf,
    DateOnly Today,
    TimeZoneInfo Zone,
    IReadOnlyList<CheckIn> CheckIns,
    IReadOnlyList<Habit> Habits,
    IReadOnlyList<LifeTask> Tasks,
    IReadOnlyList<DailySkill> Skills,
    IReadOnlyList<LearningSession> Sessions,
    int CardsAdded,
    IReadOnlyList<WeekAdd> Adds,
    int Plays,
    int Wins,
    WeekPlan? Ahead = null,
    IReadOnlyList<WeekBill>? Bills = null,
    WeeklyReview? Guided = null,
    int ExerciseTarget = 3);

/// <summary>One figure at the top of the page, with the page that has the rows.</summary>
public sealed record WeekTile(string Label, string Value, string Detail, string Href);

/// <summary>One day of the week: sleep the night before, minutes moving, and whether it counts as an active day.</summary>
public sealed record WeekDayLine(DateOnly Date, decimal? Sleep, int? Moving, bool Active, bool Future);

/// <summary>One week of the trend, oldest first. <see cref="Sleep"/> is null with no nights logged.</summary>
public sealed record WeekTrend(DateOnly WeekOf, decimal? Sleep, int Nights, int ActiveDays);

/// <summary>A habit's days that week, against what it aims for.</summary>
public sealed record WeekHabitLine(string Name, int Days, int Target);

/// <summary>One day of the week ahead: a few lines from the Week page, and how many more there are.</summary>
public sealed record AheadDay(DateOnly Date, IReadOnlyList<string> Items, int More);

public sealed record SundayReview(
    DateOnly WeekOf,
    bool SoFar,
    string Headline,
    IReadOnlyList<WeekTile> Tiles,
    IReadOnlyList<WeekDayLine> Days,
    IReadOnlyList<WeekTrend> Trend,
    IReadOnlyList<YearSection> Sections,
    IReadOnlyList<WeekHabitLine> Habits,
    IReadOnlyList<AheadDay> Ahead,
    IReadOnlyList<string> AheadNotes,
    IReadOnlyList<string> TopThree,
    bool GuidedDone)
{
    public DateOnly WeekEnd => WeekOf.AddDays(6);
    public bool IsEmpty => Sections.Count == 0 && Habits.All(h => h.Days == 0);
}

public static class SundayReviews
{
    /// <summary>Weeks in the sleep and exercise trend, this one included.</summary>
    public const int TrendWeeks = 4;

    /// <summary>Minutes moving that make a day active on their own, without an exercise habit or task.</summary>
    public const int ActiveMinutes = 20;

    /// <summary>Lines shown for one day of the week ahead before "and N more".</summary>
    public const int AheadItems = 4;

    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    /// <summary>
    /// The week the page opens on: this week from Saturday (so on Sunday it's the week ending today),
    /// otherwise the week just finished. The same rule as the guided weekly review.
    /// </summary>
    public static DateOnly DefaultWeek(DateOnly today) => LifeOsViews.ReviewWeek(today);

    public static SundayReview Build(SundayInputs input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var weekOf = LifeOsViews.WeekStart(input.WeekOf);
        var end = weekOf.AddDays(6);
        var soFar = input.Today < end;
        var last = soFar ? input.Today : end;
        bool InWeek(DateOnly d) => d >= weekOf && d <= last;
        DateOnly Local(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), input.Zone));

        var checkIns = input.CheckIns.GroupBy(c => c.Date).ToDictionary(g => g.Key, g => g.First());
        var exerciseHabitDays = input.Habits.Where(h => WeekSuggestions.LooksLikeExercise(h.Name))
            .SelectMany(h => h.Logs.Select(l => l.Date)).ToHashSet();
        var done = input.Tasks.Where(t => t.State == TaskState.Done && t.CompletedAt is not null)
            .Select(t => (Task: t, Day: Local(t.CompletedAt!.Value))).ToList();
        var exerciseTaskDays = done.Where(x => WeekSuggestions.LooksLikeExercise(x.Task.Title)).Select(x => x.Day).ToHashSet();

        bool Active(DateOnly d) =>
            (checkIns.TryGetValue(d, out var c) && c.MovementMinutes >= ActiveMinutes) || exerciseHabitDays.Contains(d) || exerciseTaskDays.Contains(d);

        WeekTrend TrendFor(DateOnly start)
        {
            var stop = start.AddDays(6) < input.Today ? start.AddDays(6) : input.Today;
            var nights = Enumerable.Range(0, 7).Select(start.AddDays).Where(d => d <= stop)
                .Select(d => checkIns.GetValueOrDefault(d)?.SleepHours).OfType<decimal>().ToList();
            var active = Enumerable.Range(0, 7).Select(start.AddDays).Count(d => d <= stop && Active(d));
            return new(start, nights.Count == 0 ? null : Math.Round(nights.Average(), 1), nights.Count, active);
        }

        var days = Enumerable.Range(0, 7).Select(i =>
        {
            var d = weekOf.AddDays(i);
            var c = checkIns.GetValueOrDefault(d);
            var future = d > last;
            return new WeekDayLine(d, future ? null : c?.SleepHours, future ? null : c?.MovementMinutes, !future && Active(d), future);
        }).ToList();
        var trend = Enumerable.Range(0, TrendWeeks).Select(i => TrendFor(weekOf.AddDays(-7 * (TrendWeeks - 1 - i)))).ToList();
        var week = trend[^1];
        var before = trend[^2];

        var doneThisWeek = done.Where(x => InWeek(x.Day)).Select(x => x.Task).ToList();
        var learned = input.Skills.Where(s => s.Status == DailySkillStatus.Learned && !s.FromCheck && InWeek(s.Date))
            .GroupBy(s => s.Title, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(s => s.Date).ToList();
        var sessions = input.Sessions.Where(s => InWeek(s.Date)).ToList();
        var minutes = sessions.Sum(s => s.Minutes);
        var studyDays = sessions.Where(s => s.Minutes > 0).Select(s => s.Date).Distinct().Count();
        var quizzes = sessions.Where(s => s.Kind is LearningKind.Quiz or LearningKind.Study && s.Total is > 0).ToList();
        var adds = input.Adds.Where(a => InWeek(Local(a.AddedAtUtc))).OrderBy(a => a.AddedAtUtc).ToList();
        var moving = days.Where(d => !d.Future).Sum(d => d.Moving ?? 0);
        var activeDays = days.Where(d => d.Active).Select(d => d.Date).ToList();

        // ---------- tiles ----------
        var tiles = new List<WeekTile>
        {
            new("Sleep",
                week.Sleep is { } avg ? $"{Hours(avg)} a night" : "No nights logged",
                week.Nights == 0 ? "Check-ins fill this from Apple Health." : $"{Count(week.Nights, "night")} logged{Change(week, before)}.",
                "/lifeos"),
            new("Exercise",
                input.ExerciseTarget > 0 ? $"{week.ActiveDays} of {input.ExerciseTarget} days" : Count(week.ActiveDays, "active day"),
                (moving > 0 ? $"{moving.ToString("N0", Us)} minutes moving. " : "") + $"{Count(before.ActiveDays, "active day")} the week before.",
                "/lifeos/week"),
            new("Learned",
                learned.Count > 0 ? Count(learned.Count, "lesson") : minutes > 0 ? $"{minutes.ToString("N0", Us)} minutes" : "Nothing yet",
                minutes > 0 ? $"{minutes.ToString("N0", Us)} minutes of study on {Count(studyDays, "day")}." : "Lessons and study rounds count here.",
                "/lifeos/study"),
            new("Collection",
                adds.Count > 0 ? $"{adds.Count} added" : "Nothing added",
                adds.Count > 0 ? Cap(KindsLine(adds)) + "." : input.Plays > 0 ? $"{Count(input.Plays, "play")} logged." : "New records, games and books count here.",
                "/media"),
            new("Tasks",
                $"{doneThisWeek.Count} done",
                input.Wins > 0 ? $"{Count(input.Wins, "work win")} logged too." : "Finished tasks from LifeOS.",
                "/lifeos/review"),
        };

        // ---------- sections ----------
        var sections = new List<YearSection>();

        var body = new List<string>();
        if (week.Sleep is { } sleep)
        {
            var nights = days.Where(d => d.Sleep is not null).ToList();
            var line = $"You slept {Hours(sleep)} a night on average over {Count(nights.Count, "night")} logged.";
            if (nights.Count >= 3)
            {
                var low = nights.MinBy(d => d.Sleep)!;
                var high = nights.MaxBy(d => d.Sleep)!;
                if (low.Sleep != high.Sleep) line += $" Shortest {Day(low.Date)} ({Hours(low.Sleep!.Value)}), longest {Day(high.Date)} ({Hours(high.Sleep!.Value)}).";
            }
            body.Add(line);
        }
        if (activeDays.Count > 0)
            body.Add($"You were active on {Join([.. activeDays.Select(Day)])}" + (moving > 0 ? $", {moving.ToString("N0", Us)} minutes moving in all." : "."));
        else if (week.Nights > 0)
            body.Add("No active days logged this week.");
        if (trend.Count(t => t.Nights > 0) >= 2)
        {
            var firstSleep = trend.First(t => t.Sleep is not null);
            if (firstSleep != week && week.Sleep is { } now && firstSleep.Sleep is { } then)
            {
                var diff = now - then;
                body.Add(diff == 0
                    ? $"Sleep is level with the week of {Short(firstSleep.WeekOf)}."
                    : $"Sleep is {(diff > 0 ? "up" : "down")} {Hours(Math.Abs(diff))} on the week of {Short(firstSleep.WeekOf)}.");
            }
        }
        if (body.Count > 0) sections.Add(new("Sleep and exercise", body, "/lifeos", "Today's check-in"));

        var study = new List<string>();
        if (learned.Count > 0)
            study.Add($"You learned {Join([.. learned.Take(5).Select(s => s.Title)])}{(learned.Count > 5 ? $" and {learned.Count - 5} more" : "")}.");
        if (minutes > 0) study.Add($"You studied for {minutes.ToString("N0", Us)} minutes on {Count(studyDays, "day")}.");
        if (quizzes.Count > 0)
            study.Add($"Card rounds and quizzes: {quizzes.Sum(q => q.Right ?? 0)} of {quizzes.Sum(q => q.Total!.Value)} right.");
        if (input.CardsAdded > 0) study.Add($"{Cap(Count(input.CardsAdded, "new Study card"))}.");
        if (study.Count > 0) sections.Add(new("Learned", study, "/lifeos/study", "Study"));

        var media = new List<string>();
        if (adds.Count > 0)
        {
            media.Add($"New this week: {Join([.. adds.Take(5).Select(a => string.IsNullOrWhiteSpace(a.Artist) ? $"{a.Title} ({FormatName(a)})" : $"{a.Title} by {a.Artist} ({FormatName(a)})")])}" +
                (adds.Count > 5 ? $" and {adds.Count - 5} more." : "."));
        }
        if (input.Plays > 0) media.Add($"You logged {Count(input.Plays, "play")}.");
        if (media.Count > 0) sections.Add(new("Collection", media, "/media", "Library"));

        var tasks = new List<string>();
        if (doneThisWeek.Count > 0)
            tasks.Add($"You finished {Count(doneThisWeek.Count, "task")}" +
                (doneThisWeek.OrderByDescending(t => t.Priority == TaskPriority.Top3).ThenBy(t => t.Priority).Take(3).ToList() is { Count: > 0 } top
                    ? $", including {Join([.. top.Select(t => t.Title)])}." : "."));
        if (input.Wins > 0) tasks.Add($"You logged {Count(input.Wins, "work win")} in the Journal.");
        if (tasks.Count > 0) sections.Add(new("Done", tasks, "/lifeos/review", "Weekly review"));

        // ---------- habits ----------
        var habits = input.Habits.Where(h => !h.Archived)
            .Select(h => new WeekHabitLine(h.Name, h.Logs.Select(l => l.Date).Distinct().Count(InWeek), Math.Clamp(h.TargetPerWeek, 1, 7)))
            .ToList();

        // ---------- week ahead ----------
        var ahead = new List<AheadDay>();
        var notes = new List<string>();
        if (input.Ahead is { } plan)
        {
            foreach (var day in plan.Days)
            {
                var items = new List<string>();
                // One-off blocks and exercise from the routine, with their times; other routine blocks repeat
                // every day and would crowd out what's different about it.
                foreach (var s in day.Schedule.Where(s => s.Kind != "Routine" || WeekSuggestions.LooksLikeExercise(s.Title)).OrderBy(s => s.StartLocal))
                    items.Add($"{Clocks.Time(s.StartLocal)} {s.Title}");
                foreach (var t in day.Tasks.Where(t => t.IsOpen))
                    items.Add(t.DueDate == day.Date ? $"{t.Title} (due)" : t.Title);
                foreach (var r in day.Repeats) items.Add(r.Source.Title);
                var routine = day.Schedule.Count(s => s.Kind == "Routine" && !WeekSuggestions.LooksLikeExercise(s.Title));
                ahead.Add(new(day.Date, [.. items.Take(AheadItems)], Math.Max(0, items.Count - AheadItems) + routine));
            }
            if (plan.Unplanned.Count > 0)
                notes.Add($"{Cap(Count(plan.Unplanned.Count, "open task"))} {(plan.Unplanned.Count == 1 ? "has" : "have")} no day yet.");
        }
        if (input.Bills is { Count: > 0 } bills)
            notes.Insert(0, $"Bills due: {Join([.. bills.OrderBy(b => b.Due).Take(5).Select(b => $"{b.Name} ({b.Due.ToString("ddd", Us)})")])}{(bills.Count > 5 ? " and more" : "")}.");

        var guided = input.Guided is { Skipped: false } g ? g : null;
        var topThree = guided is null ? [] : new[] { guided.Priority1, guided.Priority2, guided.Priority3 }.OfType<string>().Where(p => p.Length > 0).ToList();

        // ---------- headline ----------
        var parts = new List<string>();
        if (week.Sleep is { } s1) parts.Add($"{Hours(s1)} of sleep a night");
        if (week.ActiveDays > 0) parts.Add(Count(week.ActiveDays, "active day"));
        if (learned.Count > 0) parts.Add(Count(learned.Count, "lesson") + " learned");
        else if (minutes > 0) parts.Add($"{minutes.ToString("N0", Us)} minutes of study");
        if (adds.Count > 0) parts.Add($"{adds.Count} new in the collection");
        if (doneThisWeek.Count > 0) parts.Add(Count(doneThisWeek.Count, "task") + " done");
        var headline = parts.Count == 0
            ? (soFar ? "Nothing logged this week yet." : "Nothing was logged that week.")
            : Cap(Join(parts)) + ".";

        return new(weekOf, soFar, headline, tiles, days, trend, sections, habits, ahead, notes, topThree, input.Guided is not null);
    }

    /// <summary>"Dec 15 to 21", or across months "Dec 29 to Jan 4".</summary>
    public static string Span(DateOnly weekOf)
    {
        var end = weekOf.AddDays(6);
        return weekOf.Month == end.Month
            ? $"{weekOf.ToString("MMM d", Us)} to {end.Day.ToString(Us)}"
            : $"{weekOf.ToString("MMM d", Us)} to {end.ToString("MMM d", Us)}";
    }

    public static string Hours(decimal hours) => $"{hours.ToString("0.#", Us)} h";

    private static string Change(WeekTrend now, WeekTrend before)
    {
        if (now.Sleep is not { } a || before.Sleep is not { } b || now.Nights < 3 || before.Nights < 3) return "";
        var diff = a - b;
        return diff == 0 ? ", the same as the week before" : $", {(diff > 0 ? "up" : "down")} {Hours(Math.Abs(diff))} on the week before";
    }

    private static string KindsLine(IReadOnlyList<WeekAdd> adds) =>
        Join([.. adds.GroupBy(a => a.Kind).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(g => Count(g.Count(), g.Key switch { MediaType.Game => "game", MediaType.Book => "book", MediaType.Movie => "movie", _ => "record" }))]);

    private static string FormatName(WeekAdd a) => a.Format switch
    {
        ReleaseFormat.Vinyl => "vinyl",
        ReleaseFormat.CD => "CD",
        ReleaseFormat.Cassette => "cassette",
        ReleaseFormat.Hardcover => "hardcover",
        ReleaseFormat.Paperback => "paperback",
        _ => a.Kind switch { MediaType.Game => "game", MediaType.Book => "book", MediaType.Movie => "movie", _ => "record" },
    };

    private static string Day(DateOnly d) => d.ToString("ddd", Us);
    private static string Short(DateOnly d) => d.ToString("MMM d", Us);
    private static string Count(int n, string noun) => $"{n.ToString("N0", Us)} {noun}{(n == 1 ? "" : "s")}";
    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    private static string Join(List<string> parts) => parts.Count switch
    {
        0 => "",
        1 => parts[0],
        _ => string.Join(", ", parts[..^1]) + " and " + parts[^1],
    };
}
