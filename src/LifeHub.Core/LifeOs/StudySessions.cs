using System.Globalization;

namespace LifeHub.Core.LifeOs;

/// <summary>When study sessions go on the calendar (decision 077). Off until you pick days and turn it on.</summary>
public sealed record StudySessionPrefs
{
    public bool Enabled { get; init; }
    public RoutineDays Days { get; init; } = RoutineDays.Monday | RoutineDays.Wednesday | RoutineDays.Friday;
    public TimeOnly Start { get; init; } = new(19, 0);
    public int Minutes { get; init; } = StudySessions.DefaultMinutes;

    /// <summary>Lengths offered, in minutes.</summary>
    public static IReadOnlyList<int> Lengths { get; } = [15, 20, 30, 45, 60, 90];

    public StudySessionPrefs Normalised()
    {
        var days = Days & RoutineDays.Every;
        var minutes = Lengths.Contains(Minutes) ? Minutes : StudySessions.DefaultMinutes;
        var start = new TimeOnly(Start.Hour, Start.Minute - Start.Minute % 5);
        // A session has to finish by the end of the day.
        var latest = StudySessions.DayEnd.AddMinutes(-minutes);
        if (start > latest) start = latest;
        return this with { Days = days, Minutes = minutes, Start = start, Enabled = Enabled && days != RoutineDays.None };
    }
}

/// <summary>Something already on a day, in local time.</summary>
public sealed record BusyTime(DateOnly Date, TimeOnly Start, TimeOnly End);

/// <summary>A session to put on the calendar.</summary>
public sealed record PlannedStudySession(DateOnly Date, TimeOnly Start, TimeOnly End)
{
    public string Key => StudySessions.Key(Date);
}

/// <summary>
/// Places study sessions a week ahead on the days you picked. A session that would overlap something
/// already there moves to just after it, up to three hours later; if that doesn't fit, that day gets none.
/// A day gets a session once: if you move or delete it, it isn't put back.
/// </summary>
public static class StudySessions
{
    public const int DefaultMinutes = 30;
    public const int DaysAhead = 7;
    public const int MaxShiftMinutes = 180;
    public const string KeyPrefix = "study:";
    public const string PlainTitle = "Study session";
    public const string TitlePrefix = "Study: ";

    /// <summary>Sessions end by 11:30 PM.</summary>
    public static readonly TimeOnly DayEnd = new(23, 30);

    public static string Key(DateOnly date) => KeyPrefix + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static bool IsStudyKey(string? key) => key is not null && key.StartsWith(KeyPrefix, StringComparison.Ordinal);

    /// <summary>The date in a key, or null for anything else.</summary>
    public static DateOnly? DateOf(string? key) =>
        IsStudyKey(key) && DateOnly.TryParseExact(key![KeyPrefix.Length..], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>"Study: Queues" for a lesson, or "Study session" when it isn't known yet.</summary>
    public static string TitleFor(string? lesson) =>
        string.IsNullOrWhiteSpace(lesson) ? PlainTitle : Truncate(TitlePrefix + lesson.Trim(), 300);

    /// <summary>A title LifeHub wrote, so it may be replaced with the day's lesson. A title you changed is left alone.</summary>
    public static bool IsOurTitle(string title) =>
        title == PlainTitle || title.StartsWith(TitlePrefix, StringComparison.Ordinal);

    /// <summary>
    /// Sessions to add from today to <see cref="DaysAhead"/> days out. <paramref name="placed"/> holds the
    /// days that already had one put on them, kept or not.
    /// </summary>
    public static IReadOnlyList<PlannedStudySession> Plan(StudySessionPrefs prefs, DateOnly today, TimeOnly now,
        IEnumerable<BusyTime> busy, IReadOnlySet<DateOnly> placed)
    {
        ArgumentNullException.ThrowIfNull(prefs);
        ArgumentNullException.ThrowIfNull(busy);
        ArgumentNullException.ThrowIfNull(placed);
        var p = prefs.Normalised();
        if (!p.Enabled) return [];

        var byDay = busy.Where(b => b.End > b.Start).GroupBy(b => b.Date).ToDictionary(g => g.Key, g => g.ToList());
        var list = new List<PlannedStudySession>();
        for (var i = 0; i < DaysAhead; i++)
        {
            var day = today.AddDays(i);
            if (!p.Days.HasFlag(RoutineDaysExtensions.For(day.DayOfWeek)) || placed.Contains(day)) continue;
            if (Fit(p, byDay.GetValueOrDefault(day) ?? [], i == 0 ? now : null) is { } start)
                list.Add(new(day, start, start.AddMinutes(p.Minutes)));
        }
        return list;
    }

    private static TimeOnly? Fit(StudySessionPrefs p, List<BusyTime> busy, TimeOnly? now)
    {
        var first = Minutes(p.Start);
        var start = first;
        var dayEnd = Minutes(DayEnd);
        while (true)
        {
            var end = start + p.Minutes;
            if (start - first > MaxShiftMinutes || end > dayEnd) return null;
            // Today, only a session that hasn't started yet.
            if (now is { } n && start <= Minutes(n)) return null;
            var clashes = busy.Where(b => Minutes(b.Start) < end && start < Minutes(b.End)).ToList();
            if (clashes.Count == 0) return new TimeOnly(start / 60, start % 60);
            start = clashes.Max(b => Minutes(b.End));
            // Round up to the next five minutes, so sessions start at tidy times.
            if (start % 5 != 0) start += 5 - start % 5;
        }
    }

    private static int Minutes(TimeOnly t) => t.Hour * 60 + t.Minute;

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    /// <summary>Busy times from blocks of the routine on each day from <paramref name="from"/> for <paramref name="days"/> days.</summary>
    public static IEnumerable<BusyTime> RoutineBusy(IEnumerable<RoutineBlock> routine, DateOnly from, int days)
    {
        ArgumentNullException.ThrowIfNull(routine);
        var blocks = routine.ToList();
        for (var i = 0; i < days; i++)
        {
            var day = from.AddDays(i);
            var flag = RoutineDaysExtensions.For(day.DayOfWeek);
            foreach (var r in blocks.Where(r => !r.Archived && r.Days.HasFlag(flag)))
                yield return new(day, r.Start, r.End);
        }
    }
}
