using System.Globalization;
using System.Text.RegularExpressions;

namespace LifeHub.Core.Insights.Ask;

/// <summary>
/// Reads the date and time phrases people actually type ("tomorrow at 5", "on Friday", "last month",
/// "Dec 12") and can take them back out of a drafted title. English only; anything it can't read is
/// left for the owner to set on the draft.
/// </summary>
public static partial class AskDates
{
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    private const string Months = "jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sep(?:t(?:ember)?)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?";
    private const string Weekdays = "mon(?:day)?|tue(?:s(?:day)?)?|wed(?:nesday)?|thu(?:rs(?:day)?)?|fri(?:day)?|sat(?:urday)?|sun(?:day)?";

    // ---------- days ----------

    [GeneratedRegex(@"\b(?:on\s+)?(\d{4})-(\d{2})-(\d{2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex IsoDay();

    [GeneratedRegex(@"\b(?:on\s+)?(?:the\s+)?(" + Months + @")\.?\s+(\d{1,2})(?:st|nd|rd|th)?\b", RegexOptions.IgnoreCase)]
    private static partial Regex MonthDay();

    [GeneratedRegex(@"\b(?:on\s+)?(?:the\s+)?(\d{1,2})(?:st|nd|rd|th)?\s+(?:of\s+)?(" + Months + @")\b", RegexOptions.IgnoreCase)]
    private static partial Regex DayMonth();

    [GeneratedRegex(@"\b(?:on\s+)?(\d{1,2})/(\d{1,2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex SlashDay();

    [GeneratedRegex(@"\b(?:the\s+)?day\s+after\s+tomorrow\b", RegexOptions.IgnoreCase)]
    private static partial Regex DayAfterTomorrow();

    [GeneratedRegex(@"\b(today|tonight|tomorrow|tmrw)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Relative();

    [GeneratedRegex(@"\bin\s+(\d{1,3}|a|an|one|two|three)\s+(day|week)s?\b", RegexOptions.IgnoreCase)]
    private static partial Regex InSome();

    [GeneratedRegex(@"\b(?:on\s+|this\s+|next\s+)?(" + Weekdays + @")\b", RegexOptions.IgnoreCase)]
    private static partial Regex Weekday();

    [GeneratedRegex(@"\bnext\s+week\b", RegexOptions.IgnoreCase)]
    private static partial Regex NextWeek();

    /// <summary>The day a phrase names, or null when the text names none.</summary>
    public static DateOnly? Day(string text, DateOnly today) => FindDay(text, today)?.Day;

    private static (DateOnly Day, Match Match)? FindDay(string text, DateOnly today)
    {
        if (IsoDay().Match(text) is { Success: true } iso
            && DateOnly.TryParseExact($"{iso.Groups[1].Value}-{iso.Groups[2].Value}-{iso.Groups[3].Value}", "yyyy-MM-dd", Us, DateTimeStyles.None, out var d))
            return (d, iso);
        if (MonthDay().Match(text) is { Success: true } md && Upcoming(MonthNumber(md.Groups[1].Value), int.Parse(md.Groups[2].Value, Us), today) is { } a)
            return (a, md);
        if (DayMonth().Match(text) is { Success: true } dm && Upcoming(MonthNumber(dm.Groups[2].Value), int.Parse(dm.Groups[1].Value, Us), today) is { } b)
            return (b, dm);
        if (SlashDay().Match(text) is { Success: true } sl && Upcoming(int.Parse(sl.Groups[1].Value, Us), int.Parse(sl.Groups[2].Value, Us), today) is { } c)
            return (c, sl);
        if (DayAfterTomorrow().Match(text) is { Success: true } dat) return (today.AddDays(2), dat);
        if (Relative().Match(text) is { Success: true } rel)
            return (rel.Groups[1].Value.ToLowerInvariant() is "tomorrow" or "tmrw" ? today.AddDays(1) : today, rel);
        if (InSome().Match(text) is { Success: true } ins)
        {
            var n = ins.Groups[1].Value.ToLowerInvariant() switch { "a" or "an" or "one" => 1, "two" => 2, "three" => 3, var v => int.Parse(v, Us) };
            return (today.AddDays(ins.Groups[2].Value.Equals("week", StringComparison.OrdinalIgnoreCase) ? n * 7 : n), ins);
        }
        if (NextWeek().Match(text) is { Success: true } nw) return (today.AddDays(7), nw);
        if (Weekday().Match(text) is { Success: true } wd)
        {
            var target = WeekdayOf(wd.Groups[1].Value);
            var ahead = ((int)target - (int)today.DayOfWeek + 7) % 7;
            // "Friday" said on a Friday means next Friday; "today" covers this one.
            if (ahead == 0) ahead = 7;
            return (today.AddDays(ahead), wd);
        }
        return null;
    }

    /// <summary>The next time this month and day comes round: this year, or next if it has passed.</summary>
    private static DateOnly? Upcoming(int month, int day, DateOnly today)
    {
        if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(today.Year, month) && !(month == 2 && day == 29)) return null;
        for (var year = today.Year; year <= today.Year + 4; year++)
        {
            if (day > DateTime.DaysInMonth(year, month)) continue;
            var d = new DateOnly(year, month, day);
            if (d >= today) return d;
        }
        return null;
    }

    private static int MonthNumber(string name) => name[..3].ToLowerInvariant() switch
    {
        "jan" => 1, "feb" => 2, "mar" => 3, "apr" => 4, "may" => 5, "jun" => 6,
        "jul" => 7, "aug" => 8, "sep" => 9, "oct" => 10, "nov" => 11, _ => 12,
    };

    private static DayOfWeek WeekdayOf(string name) => name[..3].ToLowerInvariant() switch
    {
        "mon" => DayOfWeek.Monday, "tue" => DayOfWeek.Tuesday, "wed" => DayOfWeek.Wednesday, "thu" => DayOfWeek.Thursday,
        "fri" => DayOfWeek.Friday, "sat" => DayOfWeek.Saturday, _ => DayOfWeek.Sunday,
    };

    // ---------- times ----------

    [GeneratedRegex(@"\b(?:at\s+)?(noon|midday)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Noon();

    [GeneratedRegex(@"\b(?:at\s+)?(\d{1,2})(?::(\d{2}))?\s*(a\.?m\.?|p\.?m\.?)(?=\W|$)", RegexOptions.IgnoreCase)]
    private static partial Regex ClockWithMeridiem();

    [GeneratedRegex(@"\bat\s+(\d{1,2})(?::(\d{2}))?\b(?!\s*(?:/|-|st|nd|rd|th))", RegexOptions.IgnoreCase)]
    private static partial Regex AtClock();

    [GeneratedRegex(@"\b(?:in\s+the\s+|this\s+)(morning|afternoon|evening)\b|\btonight\b", RegexOptions.IgnoreCase)]
    private static partial Regex PartOfDay();

    /// <summary>
    /// The time a phrase names. "At 5" with no am/pm reads as 5 pm for 1–7 and as morning for 8–11,
    /// the way people say it; the draft shows the time so it can be put right.
    /// </summary>
    public static TimeOnly? Time(string text) => FindTime(text)?.Time;

    private static (TimeOnly Time, Match Match)? FindTime(string text)
    {
        if (Noon().Match(text) is { Success: true } noon) return (new TimeOnly(12, 0), noon);
        if (ClockWithMeridiem().Match(text) is { Success: true } m)
        {
            var hour = int.Parse(m.Groups[1].Value, Us);
            var minute = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, Us) : 0;
            if (hour is < 1 or > 12 || minute > 59) return null;
            var pm = m.Groups[3].Value.StartsWith('p') || m.Groups[3].Value.StartsWith('P');
            return (new TimeOnly(hour % 12 + (pm ? 12 : 0), minute), m);
        }
        if (AtClock().Match(text) is { Success: true } at)
        {
            var hour = int.Parse(at.Groups[1].Value, Us);
            var minute = at.Groups[2].Success ? int.Parse(at.Groups[2].Value, Us) : 0;
            if (hour > 23 || minute > 59) return null;
            if (!at.Groups[2].Success || hour <= 12) hour = hour is >= 1 and <= 7 ? hour + 12 : hour;
            return (new TimeOnly(hour, minute), at);
        }
        if (PartOfDay().Match(text) is { Success: true } part)
        {
            var t = part.Groups[1].Value.ToLowerInvariant() switch { "morning" => new TimeOnly(9, 0), "afternoon" => new TimeOnly(14, 0), "evening" => new TimeOnly(18, 0), _ => new TimeOnly(20, 0) };
            return (t, part);
        }
        return null;
    }

    // ---------- ranges ----------

    [GeneratedRegex(@"\b(?:in\s+the\s+)?(?:last|past)\s+(\d{1,3})\s+(day|week|month)s?\b", RegexOptions.IgnoreCase)]
    private static partial Regex LastN();

    [GeneratedRegex(@"\b(this|last|next)\s+(weekend|week|month|quarter|year)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ThisLast();

    [GeneratedRegex(@"\b(?:in|during|for)?\s*(" + Months + @")\.?(?:\s+(\d{4}))?\b", RegexOptions.IgnoreCase)]
    private static partial Regex MonthName();

    [GeneratedRegex(@"\b(today|yesterday|tomorrow)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OneDay();

    /// <summary>The stretch of days a question asks about, or null when it names none.</summary>
    public static AskRange? Range(string text, DateOnly today)
    {
        if (LastN().Match(text) is { Success: true } n)
        {
            var count = Math.Clamp(int.Parse(n.Groups[1].Value, Us), 1, 400);
            var unit = n.Groups[2].Value.ToLowerInvariant();
            var from = unit switch { "week" => today.AddDays(-7 * count + 1), "month" => today.AddMonths(-count).AddDays(1), _ => today.AddDays(-count + 1) };
            return new(from, today, $"the last {count} {unit}{(count == 1 ? "" : "s")}");
        }
        if (ThisLast().Match(text) is { Success: true } tl)
        {
            var which = tl.Groups[1].Value.ToLowerInvariant();
            var shift = which switch { "last" => -1, "next" => 1, _ => 0 };
            var label = $"{which} {tl.Groups[2].Value.ToLowerInvariant()}";
            switch (tl.Groups[2].Value.ToLowerInvariant())
            {
                case "weekend":
                    var saturday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).AddDays(5 + 7 * shift);
                    return new(saturday, saturday.AddDays(1), label);
                case "week":
                    var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).AddDays(7 * shift);
                    return new(monday, monday.AddDays(6), label);
                case "month":
                    var first = new DateOnly(today.Year, today.Month, 1).AddMonths(shift);
                    return new(first, first.AddMonths(1).AddDays(-1), label);
                case "quarter":
                    var q = new DateOnly(today.Year, (today.Month - 1) / 3 * 3 + 1, 1).AddMonths(3 * shift);
                    return new(q, q.AddMonths(3).AddDays(-1), label);
                default:
                    var jan = new DateOnly(today.Year + shift, 1, 1);
                    return new(jan, new DateOnly(jan.Year, 12, 31), label);
            }
        }
        if (OneDay().Match(text) is { Success: true } od)
        {
            var word = od.Groups[1].Value.ToLowerInvariant();
            var day = word switch { "yesterday" => today.AddDays(-1), "tomorrow" => today.AddDays(1), _ => today };
            return new(day, day, word);
        }
        if (MonthName().Match(text) is { Success: true } mn)
        {
            var month = MonthNumber(mn.Groups[1].Value);
            // "May" is also a word; only take it as a month when it's capitalised or has a year.
            if (mn.Groups[1].Value.Equals("may", StringComparison.OrdinalIgnoreCase) && mn.Groups[1].Value[0] == 'm' && !mn.Groups[2].Success)
                return null;
            var year = mn.Groups[2].Success ? int.Parse(mn.Groups[2].Value, Us) : (month > today.Month ? today.Year - 1 : today.Year);
            if (year is < 1900 or > 2200) return null;
            var first = new DateOnly(year, month, 1);
            return new(first, first.AddMonths(1).AddDays(-1), first.ToString(year == today.Year ? "MMMM" : "MMMM yyyy", Us));
        }
        return null;
    }

    /// <summary>
    /// The days a question looks ahead to: a stretch ("next week"), or one named day ("Friday",
    /// "Dec 12"), which <see cref="Range"/> alone would miss or widen to the whole month.
    /// </summary>
    public static AskRange? Ahead(string text, DateOnly today)
    {
        var range = Range(text, today);
        var monthOnly = range is { IsWholeMonth: true } && !ThisLast().IsMatch(text);
        if (range is not null && !monthOnly) return range;
        if (Day(text, today) is not { } day) return range;
        var label = day == today ? "today" : day == today.AddDays(1) ? "tomorrow"
            : day <= today.AddDays(7) ? "on " + day.ToString("dddd", Us) : "on " + day.ToString("ddd MMM d", Us);
        return new(day, day, label);
    }

    /// <summary>A month range with the usual words: "this month", "last month", or its name.</summary>
    public static AskRange MonthOf(DateOnly day, DateOnly today)
    {
        var first = new DateOnly(day.Year, day.Month, 1);
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        var label = first == thisMonth ? "this month" : first == thisMonth.AddMonths(-1) ? "last month" : first.ToString(first.Year == today.Year ? "MMMM" : "MMMM yyyy", Us);
        return new(first, first.AddMonths(1).AddDays(-1), label);
    }

    // ---------- titles ----------

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();

    /// <summary>A drafted title with the date and time words taken out: "call mom tomorrow at 5" → "call mom".</summary>
    public static string StripWhen(string text, DateOnly today)
    {
        var s = text;
        for (var i = 0; i < 4; i++)
        {
            var hit = false;
            if (FindTime(s) is { } t) { s = s.Remove(t.Match.Index, t.Match.Length); hit = true; }
            if (FindDay(s, today) is { } d) { s = s.Remove(d.Match.Index, d.Match.Length); hit = true; }
            if (!hit) break;
        }
        s = Spaces().Replace(s, " ").Trim().TrimEnd('.', ',', '!', '?', ';', ':').Trim();
        foreach (var tail in new[] { " on", " at", " by", " for", " this", " next", " and" })
            if (s.EndsWith(tail, StringComparison.OrdinalIgnoreCase)) s = s[..^tail.Length].TrimEnd();
        return s;
    }
}
