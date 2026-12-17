using System.Globalization;
using System.Text.RegularExpressions;

namespace LifeHub.Core.LifeOs;

public enum SuggestionKind { Exercise, WindDown, Hobby, Task }

/// <summary>
/// One suggestion on the Week page (decision 065). It is one of three things: a block for the weekly routine
/// (<see cref="Days"/> set), a one-off block on <see cref="Date"/>, or planning an open task onto
/// <see cref="Date"/> (<see cref="TaskId"/> set). Nothing changes until it's added.
/// </summary>
public sealed record Suggestion(
    string Key,
    SuggestionKind Kind,
    string Title,
    string Reason,
    DateOnly? Date = null,
    TimeOnly? Start = null,
    TimeOnly? End = null,
    RoutineDays Days = RoutineDays.None,
    int? TaskId = null)
{
    public bool Weekly => Days != RoutineDays.None;
}

/// <summary>What the suggestions go by. Every value is changeable on the Week page.</summary>
public sealed record SuggestionPrefs
{
    public const int MaxHobbies = 30;
    public const int MaxHobbyLength = 60;
    public static readonly TimeOnly EarliestBedtime = new(20, 0);
    public static readonly TimeOnly LatestBedtime = new(23, 30);

    public bool Enabled { get; init; } = true;

    /// <summary>When the day should end; the wind-down block sits just before it and nothing is suggested after it.</summary>
    public TimeOnly Bedtime { get; init; } = new(23, 0);

    /// <summary>Hobbies are suggested from here until an hour before bedtime.</summary>
    public TimeOnly EveningStart { get; init; } = new(18, 30);

    /// <summary>How many days a week to aim to exercise; 0 turns exercise suggestions off.</summary>
    public int ExerciseDays { get; init; } = 3;

    public IReadOnlyList<string> Hobbies { get; init; } = WeekSuggestions.DefaultHobbies;

    /// <summary>The same preferences with out-of-range values pulled back in and the hobby list tidied.</summary>
    public SuggestionPrefs Normalised()
    {
        var hobbies = (Hobbies ?? [])
            .Select(h => (h ?? "").Trim())
            .Where(h => h.Length > 0)
            .Select(h => h.Length > MaxHobbyLength ? h[..MaxHobbyLength].TrimEnd() : h)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxHobbies)
            .ToList();
        return this with
        {
            ExerciseDays = Math.Clamp(ExerciseDays, 0, 7),
            // Bedtime runs from 8 PM to 11:30 PM: a time after midnight is read as the latest, one before 8 PM as 8.
            Bedtime = Bedtime < new TimeOnly(12, 0) ? LatestBedtime : Bedtime < EarliestBedtime ? EarliestBedtime : Bedtime > LatestBedtime ? LatestBedtime : Bedtime,
            Hobbies = hobbies,
        };
    }
}

/// <summary>
/// Suggestions for a week, worked out by fixed rules from the routine, the week's blocks and the open tasks
/// (decision 065). The same week always gives the same suggestions, so a dismissed one doesn't come back in
/// another form: each rule counts what was already added or dismissed this week against its limit.
/// </summary>
public static partial class WeekSuggestions
{
    public const int MaxHobbyEvenings = 2;
    public const int MaxTaskSuggestions = 3;
    private const int SlotStepMinutes = 30;

    public static readonly IReadOnlyList<string> DefaultHobbies =
    [
        "Cook something new",
        "Go for a walk",
        "Read",
        "Play a game",
        "Call a friend",
        "Sketch or doodle",
        "Practice an instrument",
        "Build or fix something",
    ];

    [GeneratedRegex(@"\b(gym|work ?out|exercise|run|running|jog|lift|lifting|weights|yoga|pilates|swim|swimming|bike|biking|cycling|spin|climb|climbing|hike|hiking|crossfit|tennis|basketball|soccer|pickleball)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExerciseWords();

    [GeneratedRegex(@"\b(read|reading|wind ?down|wind-down|stretch|stretching|meditate|meditation|journal|bedtime)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WindDownWords();

    public static bool LooksLikeExercise(string title) => ExerciseWords().IsMatch(title ?? "");

    public static bool LooksLikeWindDown(string title) => WindDownWords().IsMatch(title ?? "");

    /// <summary>The prefix every one-week key starts with, so old ones can be dropped.</summary>
    public static string WeekPrefix(DateOnly weekStart) => weekStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ":";

    /// <summary>
    /// Suggestions for the week in <paramref name="plan"/>. <paramref name="handled"/> holds the keys of
    /// suggestions already added or dismissed; none of those comes back.
    /// </summary>
    public static IReadOnlyList<Suggestion> For(WeekPlan plan, IReadOnlyList<RoutineBlock> routine, SuggestionPrefs prefs,
        int capacityMinutes, DateOnly today, TimeOnly nowLocal, IReadOnlySet<string> handled)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(routine);
        ArgumentNullException.ThrowIfNull(prefs);
        ArgumentNullException.ThrowIfNull(handled);
        prefs = prefs.Normalised();
        if (!prefs.Enabled || plan.Days.Count == 0) return [];
        var weekStart = plan.Days[0].Date;
        var days = plan.Days.Where(d => d.Date >= today).ToList();
        if (days.Count == 0) return [];

        var ctx = new Context(plan, days, routine, prefs, today, nowLocal, handled, WeekPrefix(weekStart));
        var list = new List<Suggestion>();
        list.AddRange(Exercise(ctx));
        list.AddRange(WindDown(ctx));
        list.AddRange(Hobbies(ctx, weekStart));
        list.AddRange(Tasks(ctx, capacityMinutes));
        return list.Where(s => !handled.Contains(s.Key)).ToList();
    }

    private sealed record Context(WeekPlan Plan, IReadOnlyList<WeekDay> Days, IReadOnlyList<RoutineBlock> Routine, SuggestionPrefs Prefs,
        DateOnly Today, TimeOnly Now, IReadOnlySet<string> Handled, string Prefix)
    {
        public int HandledThisWeek(string rule) => Handled.Count(k => k.StartsWith(Prefix + rule + ":", StringComparison.Ordinal));

        public bool WasHandled(string rule, DateOnly day) => Handled.Contains(Key(rule, day));

        public string Key(string rule, DateOnly day) => Prefix + rule + ":" + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        /// <summary>True when nothing on the day overlaps the slot and, today, the slot hasn't started.</summary>
        public bool Free(WeekDay day, TimeOnly start, TimeOnly end)
        {
            if (end <= start) return false;
            if (day.Date == Today && start <= Now) return false;
            var s = day.Date.ToDateTime(start);
            var e = day.Date.ToDateTime(end);
            return !day.Schedule.Any(i => s < i.EndLocal && e > i.StartLocal);
        }

        /// <summary>The first free slot of the given length, starting at <paramref name="preferred"/> and then
        /// trying half hours around it, never before <paramref name="earliest"/> or past <paramref name="latestEnd"/>.</summary>
        public TimeOnly? FindSlot(WeekDay day, TimeOnly preferred, int minutes, TimeOnly earliest, TimeOnly latestEnd, int reachMinutes)
        {
            for (var step = 0; step <= reachMinutes; step += SlotStepMinutes)
            {
                foreach (var offset in step == 0 ? new[] { 0 } : new[] { step, -step })
                {
                    var startMinutes = preferred.Hour * 60 + preferred.Minute + offset;
                    var endMinutes = startMinutes + minutes;
                    if (startMinutes < earliest.Hour * 60 + earliest.Minute) continue;
                    if (endMinutes > latestEnd.Hour * 60 + latestEnd.Minute || endMinutes >= 24 * 60) continue;
                    var start = new TimeOnly(startMinutes / 60, startMinutes % 60);
                    if (Free(day, start, start.AddMinutes(minutes))) return start;
                }
            }
            return null;
        }
    }

    // ---------- Exercise ----------

    private static IEnumerable<Suggestion> Exercise(Context ctx)
    {
        var target = ctx.Prefs.ExerciseDays;
        if (target == 0) return [];
        var latest = ctx.Prefs.Bedtime.AddMinutes(-60);
        var routineExercise = ctx.Routine.Where(r => LooksLikeExercise(r.Title)).ToList();

        // No exercise in the routine at all: suggest it once, as a weekly habit, rather than block by block.
        if (routineExercise.Count == 0)
        {
            const string key = "routine:exercise";
            if (ctx.Handled.Contains(key)) return OneOffExercise(ctx, target, null, latest);
            var start = new TimeOnly(17, 30);
            var end = start.AddMinutes(60);
            var days = SpacedDays.Where(d => !RoutineBusy(ctx.Routine, d, start, end)).Take(target).ToList();
            if (days.Count == 0) return OneOffExercise(ctx, target, null, latest);
            var flags = days.Aggregate(RoutineDays.None, (all, d) => all | RoutineDaysExtensions.For(d));
            return [new Suggestion(key, SuggestionKind.Exercise, "Exercise",
                $"Your routine has no exercise yet. {Count(days.Count, "day")} a week at the same time is easier to keep up.",
                Start: start, End: end, Days: flags)];
        }

        var usual = routineExercise.GroupBy(r => r.Start).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().First();
        return OneOffExercise(ctx, target, usual, latest);
    }

    /// <summary>Monday, Thursday, Saturday first: any count taken from the front is spread over the week.</summary>
    private static readonly DayOfWeek[] SpacedDays =
        [DayOfWeek.Monday, DayOfWeek.Thursday, DayOfWeek.Saturday, DayOfWeek.Tuesday, DayOfWeek.Friday, DayOfWeek.Sunday, DayOfWeek.Wednesday];

    private static bool RoutineBusy(IEnumerable<RoutineBlock> routine, DayOfWeek day, TimeOnly start, TimeOnly end) =>
        routine.Any(r => r.OnDay(day) && (r.End > r.Start ? start < r.End && end > r.Start : end > r.Start || start < r.End));

    private static IEnumerable<Suggestion> OneOffExercise(Context ctx, int target, RoutineBlock? usual, TimeOnly latest)
    {
        bool Exercised(WeekDay d) => d.Schedule.Any(i => LooksLikeExercise(i.Title));
        var done = ctx.Plan.Days.Count(Exercised);
        var need = target - done - ctx.HandledThisWeek("exercise");
        if (need <= 0) return [];

        var title = usual?.Title ?? "Exercise";
        var minutes = usual is { } u && u.End > u.Start ? (int)(u.End - u.Start).TotalMinutes : 60;
        var exerciseDates = ctx.Plan.Days.Where(Exercised).Select(d => d.Date).ToHashSet();
        var open = new List<(WeekDay Day, TimeOnly Start)>();
        foreach (var day in ctx.Days.Where(d => !Exercised(d) && !ctx.WasHandled("exercise", d.Date)))
        {
            var preferred = usual?.Start ?? (day.Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? new TimeOnly(10, 0) : new TimeOnly(17, 30));
            if (ctx.FindSlot(day, preferred, minutes, new TimeOnly(6, 0), latest, 120) is { } start) open.Add((day, start));
        }

        // Greedy, one day at a time: a day with no exercise either side first, so the picks stay spread out.
        bool NextToExercise(DateOnly d) => exerciseDates.Contains(d.AddDays(-1)) || exerciseDates.Contains(d.AddDays(1));
        var picks = new List<(WeekDay Day, TimeOnly Start)>();
        while (need > 0 && open.Count > 0)
        {
            var pick = open.OrderBy(o => NextToExercise(o.Day.Date) ? 1 : 0).ThenBy(o => o.Day.Date).First();
            open.Remove(pick);
            picks.Add(pick);
            exerciseDates.Add(pick.Day.Date);
            need--;
        }
        var reason = $"You're at {done} of {Count(target, "exercise day")} this week.";
        return picks.OrderBy(p => p.Day.Date).Select(p => new Suggestion(ctx.Key("exercise", p.Day.Date), SuggestionKind.Exercise, title, reason,
            Date: p.Day.Date, Start: p.Start, End: p.Start.AddMinutes(minutes))).ToList();
    }

    // ---------- Winding down ----------

    private static IEnumerable<Suggestion> WindDown(Context ctx)
    {
        const string key = "routine:winddown";
        if (ctx.Routine.Any(r => LooksLikeWindDown(r.Title))) yield break;
        var start = ctx.Prefs.Bedtime.AddMinutes(-45);
        var end = ctx.Prefs.Bedtime.AddMinutes(-15);
        var flags = RoutineDaysExtensions.WeekOrder.Where(d => !RoutineBusy(ctx.Routine, d, start, end))
            .Aggregate(RoutineDays.None, (all, d) => all | RoutineDaysExtensions.For(d));
        if (flags == RoutineDays.None) yield break;
        yield return new Suggestion(key, SuggestionKind.WindDown, "Read to wind down",
            $"Winding down at the same time each night helps keep a steady bedtime of {Clock(ctx.Prefs.Bedtime)}.",
            Start: start, End: end, Days: flags);
    }

    // ---------- Hobbies ----------

    private static IEnumerable<Suggestion> Hobbies(Context ctx, DateOnly weekStart)
    {
        var hobbies = ctx.Prefs.Hobbies;
        if (hobbies.Count == 0) yield break;
        var slots = MaxHobbyEvenings - ctx.HandledThisWeek("hobby");
        if (slots <= 0) yield break;

        var latestEnd = ctx.Prefs.Bedtime.AddMinutes(-60);
        var evening = ctx.Prefs.EveningStart;
        int EveningLoad(WeekDay d) => d.Schedule.Count(i => i.EndLocal > d.Date.ToDateTime(evening));
        var picks = ctx.Days
            .Where(d => !ctx.WasHandled("hobby", d.Date))
            .Select(d => (Day: d, Start: ctx.FindSlot(d, evening, 60, evening, latestEnd, 240)))
            .Where(x => x.Start is not null)
            .OrderBy(x => EveningLoad(x.Day)).ThenBy(x => x.Day.Date)
            .Take(slots)
            .OrderBy(x => x.Day.Date)
            .ToList();

        // A different hobby each week, and a different one on each evening of the same week.
        var offset = weekStart.DayNumber / 7;
        for (var i = 0; i < picks.Count; i++)
        {
            var (day, start) = picks[i];
            var hobby = hobbies[(offset + i) % hobbies.Count];
            yield return new Suggestion(ctx.Key("hobby", day.Date), SuggestionKind.Hobby, hobby,
                $"Your {day.Date.ToString("dddd", CultureInfo.InvariantCulture)} evening has an open hour.",
                Date: day.Date, Start: start, End: start!.Value.AddMinutes(60));
        }
    }

    // ---------- Tasks with no day ----------

    private static IEnumerable<Suggestion> Tasks(Context ctx, int capacityMinutes)
    {
        var slots = MaxTaskSuggestions - ctx.HandledThisWeek("task");
        if (slots <= 0) yield break;
        var load = ctx.Days.ToDictionary(d => d.Date, d => d.PlannedMinutes);
        foreach (var task in ctx.Plan.Unplanned)
        {
            if (slots == 0) yield break;
            var key = ctx.Prefix + "task:" + task.Id.ToString(CultureInfo.InvariantCulture);
            if (ctx.Handled.Contains(key)) continue;
            var minutes = task.EstimateMinutes ?? LifeOsViews.DefaultEstimate;
            // The lightest day after today; today only when it's the one day left.
            var pool = ctx.Days.Count > 1 ? ctx.Days.Where(d => d.Date > ctx.Today).ToList() : ctx.Days.ToList();
            var best = pool.OrderBy(d => load[d.Date]).ThenBy(d => d.Date).First();
            if (load[best.Date] + minutes > capacityMinutes) continue;
            var planned = load[best.Date];
            load[best.Date] += minutes;
            slots--;
            var dayName = best.Date.ToString("dddd", CultureInfo.InvariantCulture);
            yield return new Suggestion(key, SuggestionKind.Task, task.Title,
                planned == 0 ? $"Nothing is planned for {dayName} yet." : $"{dayName} has the most room, with {LifeOsViews.Duration(planned)} planned.",
                Date: best.Date, TaskId: task.Id);
        }
    }

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

    public static string Clock(TimeOnly t) => t.ToString("h:mm tt", CultureInfo.InvariantCulture);
}
