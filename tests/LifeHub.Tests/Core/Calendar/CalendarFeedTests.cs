using LifeHub.Core.Calendar;

namespace LifeHub.Tests.Core.Calendar;

public sealed class CalendarFeedTests
{
    private static readonly TimeZoneInfo Chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static readonly DateTime Now = new(2026, 12, 9, 18, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Day = new(2026, 12, 10);

    private static CalendarEntry Entry(string title, EntryKind kind, TimeOnly? start = null, TimeOnly? end = null, bool done = false, decimal? amount = null) =>
        new(Day, start, end, title, kind, "LifeOS", "a private note", "/lifeos", done, amount);

    private static string[] Lines(string ics) => ics.Split("\r\n");

    [Fact]
    public void A_calendar_wraps_events_and_uses_crlf()
    {
        var ics = CalendarFeed.Write([Entry("Rent", EntryKind.Bill, amount: 1200m)], Chicago, Now, null);

        Assert.StartsWith("BEGIN:VCALENDAR\r\nVERSION:2.0\r\n", ics);
        Assert.EndsWith("END:VCALENDAR\r\n", ics);
        Assert.DoesNotContain("\n", ics.Replace("\r\n", "", StringComparison.Ordinal));
        Assert.Contains("SUMMARY:Bill: Rent", Lines(ics));
        Assert.Contains("DTSTAMP:20261209T180000Z", Lines(ics));
    }

    [Fact]
    public void Amounts_and_notes_are_left_out()
    {
        var ics = CalendarFeed.Write([Entry("Rent", EntryKind.Bill, amount: 1234.56m)], Chicago, Now, null);

        Assert.DoesNotContain("1234", ics);
        Assert.DoesNotContain("private note", ics);
        Assert.DoesNotContain("DESCRIPTION", ics);
    }

    [Fact]
    public void All_day_items_use_dates_and_timed_items_use_utc()
    {
        var ics = Lines(CalendarFeed.Write([Entry("Plan trip", EntryKind.Planned), Entry("Gym", EntryKind.Block, new TimeOnly(9, 0), new TimeOnly(10, 30))], Chicago, Now, null));

        Assert.Contains("DTSTART;VALUE=DATE:20261210", ics);
        Assert.Contains("DTEND;VALUE=DATE:20261211", ics);
        Assert.Contains("DTSTART:20261210T150000Z", ics);   // 9:00 CST
        Assert.Contains("DTEND:20261210T163000Z", ics);
    }

    [Fact]
    public void A_reminder_without_an_end_lasts_fifteen_minutes()
    {
        var ics = Lines(CalendarFeed.Write([Entry("Call mom", EntryKind.Reminder, new TimeOnly(17, 0))], Chicago, Now, null));

        Assert.Contains("DTSTART:20261210T230000Z", ics);
        Assert.Contains("DTEND:20261210T231500Z", ics);
    }

    [Fact]
    public void Done_items_are_skipped_and_duplicates_written_once()
    {
        var ics = CalendarFeed.Write([Entry("Finished", EntryKind.TaskDue, done: true), Entry("Pay", EntryKind.TaskDue), Entry("Pay", EntryKind.TaskDue)], Chicago, Now, null);

        Assert.DoesNotContain("Finished", ics);
        Assert.Single(Lines(ics), l => l == "BEGIN:VEVENT");
    }

    [Fact]
    public void Uids_are_stable_across_fetches()
    {
        string Uid(DateTime now) => Lines(CalendarFeed.Write([Entry("Pay", EntryKind.TaskDue)], Chicago, now, null)).Single(l => l.StartsWith("UID:", StringComparison.Ordinal));

        Assert.Equal(Uid(Now), Uid(Now.AddHours(3)));
        Assert.EndsWith("@lifehub", Uid(Now));
    }

    [Fact]
    public void Text_is_escaped()
    {
        Assert.Equal(@"a\, b\; c\\d\nnext", CalendarFeed.Escape("a, b; c\\d\nnext"));
    }

    [Fact]
    public void Long_lines_fold_at_75_bytes_without_splitting_characters()
    {
        var title = string.Concat(Enumerable.Repeat("café ☕ ", 30));
        var ics = CalendarFeed.Write([Entry(title, EntryKind.TaskDue)], Chicago, Now, null);

        Assert.All(Lines(ics), l => Assert.True(System.Text.Encoding.UTF8.GetByteCount(l) <= 75, l));
        var unfolded = ics.Replace("\r\n ", "", StringComparison.Ordinal);
        Assert.Contains("SUMMARY:Due: " + CalendarFeed.Escape(title), unfolded);
    }

    [Fact]
    public void Links_are_only_added_for_an_https_address()
    {
        var entries = new[] { Entry("Pay", EntryKind.TaskDue) };

        Assert.Contains("URL:https://hub.example.test/lifeos", Lines(CalendarFeed.Write(entries, Chicago, Now, "https://hub.example.test/")));
        Assert.DoesNotContain("URL:", CalendarFeed.Write(entries, Chicago, Now, "http://hub.example.test/"));
    }
}
