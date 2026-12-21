using System.Globalization;
using System.Text;

namespace LifeHub.Core.Calendar;

/// <summary>One occurrence read from a calendar link, before it's stored.</summary>
public sealed record IcsOccurrence(string Uid, string Title, DateTime StartUtc, DateTime EndUtc, bool AllDay, DateOnly StartDate, DateOnly EndDate, bool Busy);

/// <summary>
/// Reads an iCalendar (RFC 5545) feed into occurrences within a window (decision 075). Covers what Google
/// Calendar and iCloud write: timed and all-day events, time zones by name, DURATION, repeats (RRULE with
/// FREQ, INTERVAL, COUNT, UNTIL, BYDAY, BYMONTHDAY and BYMONTH), EXDATE, moved or cancelled copies
/// (RECURRENCE-ID) and cancelled events. Only titles and times are read.
/// </summary>
public static class IcsReader
{
    /// <summary>Steps one repeating event may take, so a broken rule can't run forever.</summary>
    public const int MaxSteps = 5000;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static IReadOnlyList<IcsOccurrence> Read(string text, TimeZoneInfo zone, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(zone);
        var events = Parse(text, zone);
        var windowStart = ToUtc(from.ToDateTime(TimeOnly.MinValue), zone);
        var windowEnd = ToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), zone);

        // A moved or cancelled copy of a repeating event takes the place of the copy it names.
        var overridden = events.Where(e => e.RecurrenceId is not null)
            .Select(e => (e.Uid, Key: e.RecurrenceId!))
            .ToHashSet();

        var list = new List<IcsOccurrence>();
        foreach (var e in events)
        {
            if (LinkedCalendarRules.IsLifeHubOwn(e.Uid)) continue;
            if (e.RecurrenceId is not null)
            {
                if (!e.Cancelled) Add(list, e, e.Start, e.RecurrenceId, zone, windowStart, windowEnd, single: true);
                continue;
            }
            if (e.Cancelled) continue;
            if (e.Rule is null)
            {
                Add(list, e, e.Start, e.Start, zone, windowStart, windowEnd, single: true);
                continue;
            }
            foreach (var start in Expand(e, windowStart, windowEnd))
            {
                if (e.ExDates.Contains(start) || overridden.Contains((e.Uid, start))) continue;
                Add(list, e, start, start, zone, windowStart, windowEnd, single: false);
            }
        }
        return [.. list.OrderBy(o => o.StartUtc).ThenBy(o => o.Title, StringComparer.Ordinal)];
    }

    private static void Add(List<IcsOccurrence> list, Event e, Moment start, Moment original, TimeZoneInfo zone, DateTime windowStart, DateTime windowEnd, bool single)
    {
        var length = e.Length;
        var uid = single && e.RecurrenceId is null ? e.Uid : e.Uid + "|" + original.Key;
        if (start.AllDay)
        {
            var days = Math.Max(1, (int)Math.Round(length.TotalDays));
            var startDate = DateOnly.FromDateTime(start.Local);
            var endDate = startDate.AddDays(days);
            var s = ToUtc(startDate.ToDateTime(TimeOnly.MinValue), zone);
            var en = ToUtc(endDate.ToDateTime(TimeOnly.MinValue), zone);
            if (en <= windowStart || s >= windowEnd) return;
            // An all-day event never takes up hours of the day.
            list.Add(new(uid, e.Title, s, en, true, startDate, endDate, false));
            return;
        }
        var startUtc = start.Utc;
        // Durations are kept in wall-clock time across a clock change, as calendar apps do.
        var endUtc = start.Zone is { } z ? ToUtc(start.Local + length, z) : startUtc + length;
        if (endUtc < startUtc) endUtc = startUtc;
        if (endUtc <= windowStart && !(endUtc == startUtc && startUtc >= windowStart)) return;
        if (startUtc >= windowEnd) return;
        var localStart = TimeZoneInfo.ConvertTimeFromUtc(startUtc, zone);
        var localEnd = TimeZoneInfo.ConvertTimeFromUtc(endUtc, zone);
        var sd = DateOnly.FromDateTime(localStart);
        var ed = DateOnly.FromDateTime(localEnd);
        if (localEnd.TimeOfDay > TimeSpan.Zero || ed == sd) ed = ed.AddDays(1);
        list.Add(new(uid, e.Title, startUtc, endUtc, false, sd, ed, e.Busy));
    }

    // ---------- Repeats ----------

    private static IEnumerable<Moment> Expand(Event e, DateTime windowStartUtc, DateTime windowEndUtc)
    {
        var rule = e.Rule!;
        var first = e.Start;
        var count = 0;
        var steps = 0;
        // Periods past the window's end (and a day's margin for zones) can't hold an occurrence it shows.
        var stop = windowEndUtc.AddDays(2);
        // Without a COUNT, periods long before the window can't matter, so a years-old daily event starts near it.
        var skipTo = rule.Count is null ? windowStartUtc.AddDays(-2) - e.Length : DateTime.MinValue;
        foreach (var local in Candidates(rule, first.Local, skipTo, stop))
        {
            if (++steps > MaxSteps) yield break;
            if (local < first.Local) continue;
            var m = first with { Local = local };
            if (rule.Until is { } until && Compare(m, until) > 0) yield break;
            if (rule.Count is { } max && count >= max) yield break;
            count++;
            if (m.Utc >= windowEndUtc) yield break;
            yield return m;
        }
    }

    private static int Compare(Moment m, Moment until)
    {
        if (until.AllDay || m.AllDay) return DateOnly.FromDateTime(m.Local).CompareTo(DateOnly.FromDateTime(until.Local));
        return m.Utc.CompareTo(until.Utc);
    }

    /// <summary>Starts in order, in the event's own wall-clock time, from the first period on.</summary>
    private static IEnumerable<DateTime> Candidates(Rule rule, DateTime first, DateTime skipTo, DateTime stop)
    {
        var time = first.TimeOfDay;
        var interval = Math.Max(1, rule.Interval);
        switch (rule.Freq)
        {
            case "DAILY":
                for (var d = first.Date.AddDays(Periods((skipTo.Date - first.Date).Days, interval) * interval); ; d = d.AddDays(interval))
                {
                    if (Matches(rule, d)) yield return d + time;
                    if (d > stop) yield break;
                }
            case "WEEKLY":
            {
                var days = rule.ByDay.Count > 0 ? rule.ByDay.Select(b => b.Day).Distinct().ToList() : [first.DayOfWeek];
                var weekStart = first.Date.AddDays(-(((int)first.DayOfWeek + 6) % 7));
                weekStart = weekStart.AddDays(7 * interval * Periods((skipTo.Date - weekStart).Days / 7, interval));
                for (var w = weekStart; ; w = w.AddDays(7 * interval))
                {
                    foreach (var d in days.Select(day => w.AddDays(((int)day + 6) % 7)).Order())
                    {
                        if (rule.ByMonth.Count == 0 || rule.ByMonth.Contains(d.Month)) yield return d + time;
                    }
                    if (w > stop) yield break;
                }
            }
            case "MONTHLY":
                var firstMonth = new DateTime(first.Year, first.Month, 1);
                var monthsGone = (skipTo.Year - first.Year) * 12 + skipTo.Month - first.Month - 1;
                for (var m = firstMonth.AddMonths(Periods(monthsGone, interval) * interval); ; m = m.AddMonths(interval))
                {
                    if (rule.ByMonth.Count == 0 || rule.ByMonth.Contains(m.Month))
                        foreach (var d in DaysInMonth(rule, m, first)) yield return d + time;
                    if (m > stop) yield break;
                }
            case "YEARLY":
                for (var y = first.Year + Periods(skipTo.Year - first.Year - 1, interval) * interval; y <= stop.Year; y += interval)
                {
                    var months = rule.ByMonth.Count > 0 ? rule.ByMonth.Order().ToList() : [first.Month];
                    foreach (var month in months)
                    {
                        var m = new DateTime(y, month, 1);
                        var byDayInMonth = rule.ByDay.Count > 0 || rule.ByMonthDay.Count > 0;
                        if (byDayInMonth)
                        {
                            foreach (var d in DaysInMonth(rule, m, first)) yield return d + time;
                        }
                        else if (first.Day <= DateTime.DaysInMonth(y, month))
                        {
                            yield return new DateTime(y, month, first.Day) + time;
                        }
                    }
                }
                yield break;
            default:
                yield break;
        }
    }

    /// <summary>Whole periods that fit in <paramref name="units"/>, never below zero.</summary>
    private static int Periods(int units, int interval) => units <= 0 ? 0 : units / interval;

    private static bool Matches(Rule rule, DateTime d) =>
        (rule.ByDay.Count == 0 || rule.ByDay.Any(b => b.Day == d.DayOfWeek))
        && (rule.ByMonth.Count == 0 || rule.ByMonth.Contains(d.Month))
        && (rule.ByMonthDay.Count == 0 || rule.ByMonthDay.Any(n => n == d.Day || (n < 0 && DateTime.DaysInMonth(d.Year, d.Month) + n + 1 == d.Day)));

    /// <summary>The days of one month a monthly or yearly rule falls on, in order. Days a month doesn't have are skipped.</summary>
    private static IEnumerable<DateTime> DaysInMonth(Rule rule, DateTime month, DateTime first)
    {
        var length = DateTime.DaysInMonth(month.Year, month.Month);
        var all = Enumerable.Range(1, length).Select(n => new DateTime(month.Year, month.Month, n)).ToList();
        IEnumerable<DateTime> days;
        if (rule.ByDay.Count > 0)
        {
            var picked = new HashSet<DateTime>();
            foreach (var b in rule.ByDay)
            {
                var matching = all.Where(d => d.DayOfWeek == b.Day).ToList();
                if (b.Ordinal == 0) picked.UnionWith(matching);
                else
                {
                    var i = b.Ordinal > 0 ? b.Ordinal - 1 : matching.Count + b.Ordinal;
                    if (i >= 0 && i < matching.Count) picked.Add(matching[i]);
                }
            }
            days = picked;
            if (rule.ByMonthDay.Count > 0) days = days.Where(d => Matches(rule with { ByDay = [] }, d));
        }
        else if (rule.ByMonthDay.Count > 0)
        {
            days = rule.ByMonthDay
                .Select(n => n > 0 ? n : length + n + 1)
                .Where(n => n >= 1 && n <= length)
                .Select(n => new DateTime(month.Year, month.Month, n));
        }
        else
        {
            days = first.Day <= length ? [new DateTime(month.Year, month.Month, first.Day)] : [];
        }
        return days.Distinct().Order();
    }

    // ---------- Parsing ----------

    private sealed record ByDay(int Ordinal, DayOfWeek Day);

    private sealed record Rule(string Freq, int Interval, int? Count, Moment? Until, IReadOnlyList<ByDay> ByDay, IReadOnlyList<int> ByMonthDay, IReadOnlyList<int> ByMonth);

    /// <summary>
    /// A start as the feed wrote it: a local wall-clock time in a zone (or the owner's zone when the feed gives
    /// none), a UTC instant, or a date. <see cref="Key"/> names it the same way whichever form an EXDATE or
    /// RECURRENCE-ID uses.
    /// </summary>
    private sealed record Moment(DateTime Local, TimeZoneInfo? Zone, bool AllDay)
    {
        public DateTime Utc => Zone is null ? DateTime.SpecifyKind(Local, DateTimeKind.Utc) : ToUtc(Local, Zone);

        public string Key => AllDay ? Local.ToString("yyyyMMdd", Inv) : Utc.ToString("yyyyMMdd'T'HHmmss'Z'", Inv);

        public bool Equals(Moment? other) => other is not null && Key == other.Key;

        public override int GetHashCode() => Key.GetHashCode(StringComparison.Ordinal);
    }

    private sealed class Event
    {
        public string Uid = "";
        public string Title = "Busy";
        public Moment Start = new(DateTime.MinValue, null, false);
        public TimeSpan Length;
        public bool Busy = true;
        public bool Cancelled;
        public Rule? Rule;
        public Moment? RecurrenceId;
        public HashSet<Moment> ExDates = [];
    }

    private sealed record Property(string Name, Dictionary<string, string> Params, string Value);

    private static List<Event> Parse(string text, TimeZoneInfo zone)
    {
        var events = new List<Event>();
        Event? current = null;
        var depth = 0;
        Moment? end = null;
        TimeSpan? duration = null;
        string? rrule = null;
        var n = 0;
        foreach (var line in Unfold(text))
        {
            var p = ParseLine(line);
            if (p is null) continue;
            if (p.Name == "BEGIN")
            {
                if (current is not null) { depth++; continue; }
                if (p.Value.Equals("VEVENT", StringComparison.OrdinalIgnoreCase))
                {
                    current = new Event();
                    depth = 0;
                    end = null;
                    duration = null;
                    rrule = null;
                }
                continue;
            }
            if (p.Name == "END")
            {
                if (current is null) continue;
                if (depth > 0) { depth--; continue; }
                if (current.Start.Local != DateTime.MinValue)
                {
                    current.Length = Length(current.Start, end, duration);
                    if (rrule is not null) current.Rule = ParseRule(rrule, current.Start, zone);
                    if (current.Uid.Length == 0) current.Uid = "event-" + (++n).ToString(Inv);
                    events.Add(current);
                }
                current = null;
                continue;
            }
            if (current is null || depth > 0) continue;
            switch (p.Name)
            {
                case "UID": current.Uid = p.Value.Trim(); break;
                case "SUMMARY":
                    var title = Unescape(p.Value).Trim();
                    current.Title = title.Length == 0 ? "Busy" : title.Length > 300 ? title[..300] : title;
                    break;
                case "DTSTART": if (ParseMoment(p, zone) is { } s) current.Start = s; break;
                case "DTEND": end = ParseMoment(p, zone); break;
                case "DURATION": duration = ParseDuration(p.Value); break;
                case "RRULE": rrule = p.Value; break;
                case "EXDATE":
                    foreach (var part in p.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        if (ParseMoment(p with { Value = part }, zone) is { } x) current.ExDates.Add(x);
                    break;
                case "RECURRENCE-ID": current.RecurrenceId = ParseMoment(p, zone); break;
                case "STATUS": current.Cancelled = p.Value.Trim().Equals("CANCELLED", StringComparison.OrdinalIgnoreCase); break;
                case "TRANSP": current.Busy = !p.Value.Trim().Equals("TRANSPARENT", StringComparison.OrdinalIgnoreCase); break;
            }
        }
        return events;
    }

    private static TimeSpan Length(Moment start, Moment? end, TimeSpan? duration)
    {
        if (end is { } e)
        {
            if (start.AllDay || e.AllDay) return DateOnly.FromDateTime(e.Local).DayNumber - DateOnly.FromDateTime(start.Local).DayNumber is var days and > 0 ? TimeSpan.FromDays(days) : TimeSpan.FromDays(1);
            // Wall-clock length when both ends share a zone; otherwise the real time between them.
            var span = start.Zone is not null && ReferenceEquals(start.Zone, e.Zone) ? e.Local - start.Local : e.Utc - start.Utc;
            return span > TimeSpan.Zero ? span : TimeSpan.Zero;
        }
        if (duration is { } d && d > TimeSpan.Zero) return d;
        return start.AllDay ? TimeSpan.FromDays(1) : TimeSpan.Zero;
    }

    /// <summary>Lines with the folds (a line break then a space or tab) taken out.</summary>
    private static IEnumerable<string> Unfold(string text)
    {
        var sb = new StringBuilder();
        using var reader = new StringReader(text.TrimStart('\uFEFF'));
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0 && (line[0] == ' ' || line[0] == '\t'))
            {
                sb.Append(line, 1, line.Length - 1);
                continue;
            }
            if (sb.Length > 0) yield return sb.ToString();
            sb.Clear();
            sb.Append(line);
        }
        if (sb.Length > 0) yield return sb.ToString();
    }

    private static Property? ParseLine(string line)
    {
        // The value starts at the first colon outside a quoted parameter.
        var quoted = false;
        var colon = -1;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') quoted = !quoted;
            else if (line[i] == ':' && !quoted) { colon = i; break; }
        }
        if (colon <= 0) return null;
        var head = line[..colon].Split(';');
        var name = head[0].Trim().ToUpperInvariant();
        var pars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in head.Skip(1))
        {
            var eq = part.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0) pars[part[..eq].Trim()] = part[(eq + 1)..].Trim().Trim('"');
        }
        return new Property(name, pars, line[(colon + 1)..]);
    }

    private static Moment? ParseMoment(Property p, TimeZoneInfo owner)
    {
        var v = p.Value.Trim();
        var isDate = (p.Params.TryGetValue("VALUE", out var kind) && kind.Equals("DATE", StringComparison.OrdinalIgnoreCase)) || v.Length == 8;
        if (isDate)
        {
            return DateTime.TryParseExact(v.Length >= 8 ? v[..8] : v, "yyyyMMdd", Inv, DateTimeStyles.None, out var d)
                ? new Moment(d, owner, true) : null;
        }
        var utc = v.EndsWith('Z');
        if (!DateTime.TryParseExact(utc ? v[..^1] : v, ["yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm"], Inv, DateTimeStyles.None, out var t)) return null;
        if (utc) return new Moment(t, null, false);
        var zone = p.Params.TryGetValue("TZID", out var id) ? FindZone(id) ?? owner : owner;
        return new Moment(t, zone, false);
    }

    /// <summary>A zone by its IANA or Windows name, or by the end of a longer path like /mozilla.org/…/America/New_York.</summary>
    public static TimeZoneInfo? FindZone(string id)
    {
        var name = id.Trim().Trim('"');
        if (name.Length == 0) return null;
        if (TimeZoneInfo.TryFindSystemTimeZoneById(name, out var z)) return z;
        var parts = name.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var take = Math.Min(3, parts.Length); take >= 1; take--)
        {
            var tail = string.Join('/', parts[^take..]);
            if (TimeZoneInfo.TryFindSystemTimeZoneById(tail, out z)) return z;
        }
        return null;
    }

    private static Rule? ParseRule(string text, Moment start, TimeZoneInfo owner)
    {
        var parts = text.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Split('=', 2))
            .Where(x => x.Length == 2)
            .GroupBy(x => x[0].Trim().ToUpperInvariant())
            .ToDictionary(g => g.Key, g => g.First()[1].Trim(), StringComparer.Ordinal);
        if (!parts.TryGetValue("FREQ", out var freq)) return null;
        freq = freq.ToUpperInvariant();
        if (freq is not ("DAILY" or "WEEKLY" or "MONTHLY" or "YEARLY")) return null;
        var interval = parts.TryGetValue("INTERVAL", out var iv) && int.TryParse(iv, NumberStyles.Integer, Inv, out var i) && i > 0 ? i : 1;
        int? count = parts.TryGetValue("COUNT", out var cv) && int.TryParse(cv, NumberStyles.Integer, Inv, out var c) && c > 0 ? c : null;
        Moment? until = null;
        if (parts.TryGetValue("UNTIL", out var uv))
        {
            var param = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (uv.Length == 8) param["VALUE"] = "DATE";
            until = ParseMoment(new Property("UNTIL", param, uv), start.Zone ?? owner);
            // A floating UNTIL is in the event's own zone.
            if (until is { AllDay: false, Zone: not null } && start.Zone is null) until = until with { Zone = null };
        }
        var byDay = new List<ByDay>();
        if (parts.TryGetValue("BYDAY", out var bd))
        {
            foreach (var raw in bd.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (raw.Length < 2) continue;
                var code = raw[^2..].ToUpperInvariant();
                DayOfWeek? day = code switch
                {
                    "MO" => DayOfWeek.Monday, "TU" => DayOfWeek.Tuesday, "WE" => DayOfWeek.Wednesday, "TH" => DayOfWeek.Thursday,
                    "FR" => DayOfWeek.Friday, "SA" => DayOfWeek.Saturday, "SU" => DayOfWeek.Sunday, _ => null,
                };
                if (day is null) continue;
                var ord = raw.Length > 2 && int.TryParse(raw[..^2], NumberStyles.AllowLeadingSign, Inv, out var o) ? o : 0;
                byDay.Add(new ByDay(ord, day.Value));
            }
        }
        static List<int> Ints(Dictionary<string, string> d, string key, int min, int max) =>
            d.TryGetValue(key, out var v)
                ? [.. v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(x => int.TryParse(x, NumberStyles.AllowLeadingSign, Inv, out var n) ? n : 0)
                    .Where(n => n != 0 && Math.Abs(n) >= min && Math.Abs(n) <= max)]
                : [];
        var byMonthDay = Ints(parts, "BYMONTHDAY", 1, 31);
        var byMonth = Ints(parts, "BYMONTH", 1, 12).Where(m => m > 0).ToList();
        return new Rule(freq, interval, count, until, byDay, byMonthDay, byMonth);
    }

    /// <summary>An RFC 5545 duration like PT1H30M, P1D or P2W.</summary>
    private static TimeSpan? ParseDuration(string text)
    {
        var v = text.Trim().ToUpperInvariant();
        var negative = v.StartsWith('-');
        v = v.TrimStart('+', '-');
        if (!v.StartsWith('P')) return null;
        var total = TimeSpan.Zero;
        var number = 0;
        var inTime = false;
        foreach (var ch in v[1..])
        {
            if (char.IsAsciiDigit(ch)) { number = number * 10 + (ch - '0'); continue; }
            switch (ch)
            {
                case 'T': inTime = true; break;
                case 'W': total += TimeSpan.FromDays(7 * number); break;
                case 'D': total += TimeSpan.FromDays(number); break;
                case 'H': total += TimeSpan.FromHours(number); break;
                case 'M': total += inTime ? TimeSpan.FromMinutes(number) : TimeSpan.Zero; break;
                case 'S': total += TimeSpan.FromSeconds(number); break;
                default: return null;
            }
            number = 0;
        }
        return negative ? -total : total;
    }

    private static string Unescape(string v) => v
        .Replace("\\n", "\n", StringComparison.OrdinalIgnoreCase)
        .Replace("\\,", ",", StringComparison.Ordinal)
        .Replace("\\;", ";", StringComparison.Ordinal)
        .Replace("\\\\", "\\", StringComparison.Ordinal)
        .Split('\n')[0];

    private static DateTime ToUtc(DateTime local, TimeZoneInfo zone)
    {
        var l = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(l)) l = l.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(l, zone);
    }
}
