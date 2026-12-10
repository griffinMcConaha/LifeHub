using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace LifeHub.Core.Calendar;

/// <summary>
/// The calendar as an iCalendar (RFC 5545) feed that a phone or Google Calendar can subscribe to.
/// Read-only, rebuilt on every fetch from the same entries the Calendar page shows. Titles say
/// what each item is ("Bill: Rent"); amounts and notes are left out because calendar apps often
/// sync subscriptions through their own servers.
/// </summary>
public static class CalendarFeed
{
    public const int DaysBack = 30;
    public const int DaysAhead = 180;
    /// <summary>How long a timed reminder lasts in the feed: a point in time shows better as a short event.</summary>
    public static readonly TimeSpan ReminderLength = TimeSpan.FromMinutes(15);

    public static string Write(IEnumerable<CalendarEntry> entries, TimeZoneInfo zone, DateTime nowUtc, string? baseUrl)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(zone);
        var stamp = Utc(nowUtc);
        var sb = new StringBuilder();
        Line(sb, "BEGIN:VCALENDAR");
        Line(sb, "VERSION:2.0");
        Line(sb, "PRODID:-//LifeHub//Calendar feed//EN");
        Line(sb, "CALSCALE:GREGORIAN");
        Line(sb, "METHOD:PUBLISH");
        Line(sb, "X-WR-CALNAME:LifeHub");
        Line(sb, "X-PUBLISHED-TTL:PT1H");
        Line(sb, "REFRESH-INTERVAL;VALUE=DURATION:PT1H");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in entries.Where(e => !e.Done))
        {
            var uid = Uid(e);
            if (!seen.Add(uid)) continue;
            Line(sb, "BEGIN:VEVENT");
            Line(sb, "UID:" + uid);
            Line(sb, "DTSTAMP:" + stamp);
            if (e.Start is { } start)
            {
                var from = ToUtc(e.Date, start, zone);
                var to = e.End is { } end && end > start ? ToUtc(e.Date, end, zone) : from + ReminderLength;
                Line(sb, "DTSTART:" + Utc(from));
                Line(sb, "DTEND:" + Utc(to));
            }
            else
            {
                Line(sb, "DTSTART;VALUE=DATE:" + e.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
                Line(sb, "DTEND;VALUE=DATE:" + e.Date.AddDays(1).ToString("yyyyMMdd", CultureInfo.InvariantCulture));
                Line(sb, "TRANSP:TRANSPARENT");
            }
            Line(sb, "SUMMARY:" + Escape($"{Label(e.Kind)}: {e.Title}"));
            Line(sb, "CATEGORIES:" + Escape(CalendarViews.KindLabel(e.Kind)));
            if (baseUrl is not null && Uri.TryCreate(baseUrl, UriKind.Absolute, out var root) && root.Scheme == Uri.UriSchemeHttps)
                Line(sb, "URL:" + new Uri(root, e.Href));
            Line(sb, "END:VEVENT");
        }
        Line(sb, "END:VCALENDAR");
        return sb.ToString();
    }

    /// <summary>The word in front of each title, so the kind isn't carried by a color the other app picks.</summary>
    public static string Label(EntryKind kind) => kind switch
    {
        EntryKind.Block => "Schedule",
        EntryKind.Planned => "Planned",
        EntryKind.TaskDue => "Due",
        EntryKind.Bill => "Bill",
        EntryKind.Goal => "Goal deadline",
        EntryKind.Reminder => "Reminder",
        _ => kind.ToString(),
    };

    /// <summary>Stable across fetches for the same item on the same day, so apps update rather than duplicate.</summary>
    private static string Uid(CalendarEntry e) => ItemHash(e) + "@lifehub";

    /// <summary>32 hex characters naming one item on one day (and start time). Shared with the Google Calendar sync.</summary>
    public static string ItemHash(CalendarEntry e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var key = string.Join('|', e.Kind, e.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture), e.Start?.ToString("HHmm", CultureInfo.InvariantCulture), e.Title);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32];
    }

    /// <summary>A local date and time as UTC; a time skipped by a clock change moves to the hour after.</summary>
    public static DateTime LocalToUtc(DateOnly date, TimeOnly time, TimeZoneInfo zone) => ToUtc(date, time, zone);

    private static DateTime ToUtc(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        // A time skipped by a clock change (2:30 on a spring-forward night) moves to the hour after.
        if (zone.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    private static string Utc(DateTime utc) => utc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    /// <summary>RFC 5545 text escaping: backslash, semicolon, comma, and newlines.</summary>
    public static string Escape(string text) => text
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace(";", "\\;", StringComparison.Ordinal)
        .Replace(",", "\\,", StringComparison.Ordinal)
        .Replace("\r\n", "\\n", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal)
        .Replace("\r", "\\n", StringComparison.Ordinal);

    /// <summary>Writes one content line, folded at 75 bytes without splitting a UTF-8 character.</summary>
    private static void Line(StringBuilder sb, string line)
    {
        var bytes = 0;
        var first = true;
        foreach (var rune in line.EnumerateRunes())
        {
            var size = rune.Utf8SequenceLength;
            if (bytes + size > (first ? 75 : 74))
            {
                sb.Append("\r\n ");
                bytes = 0;
                first = false;
            }
            sb.Append(rune.ToString());
            bytes += size;
        }
        sb.Append("\r\n");
    }
}
