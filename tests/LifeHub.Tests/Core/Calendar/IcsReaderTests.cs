using LifeHub.Core.Calendar;

namespace LifeHub.Tests.Core.Calendar;

/// <summary>Reading Google and Apple calendar links (decision 085).</summary>
public sealed class IcsReaderTests
{
    private static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
    private static readonly DateOnly From = new(2026, 12, 14);
    private static readonly DateOnly To = new(2026, 12, 31);

    private static string Cal(params string[] events) =>
        "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Google Inc//Google Calendar 70.9054//EN\r\n"
        + string.Concat(events.Select(e => "BEGIN:VEVENT\r\n" + e.Trim().Replace("\n", "\r\n", StringComparison.Ordinal) + "\r\nEND:VEVENT\r\n"))
        + "END:VCALENDAR\r\n";

    private static IReadOnlyList<IcsOccurrence> Read(string text, DateOnly? from = null, DateOnly? to = null) =>
        IcsReader.Read(text, NewYork, from ?? From, to ?? To);

    private static DateTime Utc(int month, int day, int hour, int minute = 0) => new(2026, month, day, hour, minute, 0, DateTimeKind.Utc);

    [Fact]
    public void A_timed_event_in_a_named_zone_becomes_utc_with_its_title_unescaped()
    {
        var o = Assert.Single(Read(Cal("""
            UID:a1@google.com
            SUMMARY:Dentist\, Dr. Lee\; bring card
            DTSTART;TZID=America/New_York:20261222T090000
            DTEND;TZID=America/New_York:20261222T100000
            DESCRIPTION:Notes that must not be kept
            """)));
        Assert.Equal("Dentist, Dr. Lee; bring card", o.Title);
        Assert.Equal(Utc(12, 22, 14), o.StartUtc);
        Assert.Equal(Utc(12, 22, 15), o.EndUtc);
        Assert.False(o.AllDay);
        Assert.True(o.Busy);
        Assert.Equal(new DateOnly(2026, 12, 22), o.StartDate);
        Assert.Equal(new DateOnly(2026, 12, 23), o.EndDate);
    }

    [Fact]
    public void Utc_floating_and_windows_zone_times_all_land_right()
    {
        var list = Read(Cal(
            "UID:u\nSUMMARY:Utc\nDTSTART:20261221T150000Z\nDTEND:20261221T160000Z",
            "UID:f\nSUMMARY:Floating\nDTSTART:20261221T090000\nDURATION:PT45M",
            "UID:w\nSUMMARY:Windows\nDTSTART;TZID=\"Eastern Standard Time\":20261221T110000\nDTEND;TZID=\"Eastern Standard Time\":20261221T113000"));
        Assert.Equal(Utc(12, 21, 15), list.Single(o => o.Title == "Utc").StartUtc);
        var floating = list.Single(o => o.Title == "Floating");
        Assert.Equal(Utc(12, 21, 14), floating.StartUtc);
        Assert.Equal(Utc(12, 21, 14, 45), floating.EndUtc);
        Assert.Equal(Utc(12, 21, 16), list.Single(o => o.Title == "Windows").StartUtc);
    }

    [Fact]
    public void An_all_day_event_spans_its_days_and_never_counts_as_busy()
    {
        var o = Assert.Single(Read(Cal("UID:x\nSUMMARY:Holiday\nDTSTART;VALUE=DATE:20261224\nDTEND;VALUE=DATE:20261226")));
        Assert.True(o.AllDay);
        Assert.False(o.Busy);
        Assert.Equal(new DateOnly(2026, 12, 24), o.StartDate);
        Assert.Equal(new DateOnly(2026, 12, 26), o.EndDate);
        Assert.Equal(Utc(12, 24, 5), o.StartUtc);
    }

    [Fact]
    public void A_weekly_repeat_skips_its_exceptions_and_takes_moved_and_cancelled_copies()
    {
        var list = Read(Cal(
            """
            UID:work@google.com
            SUMMARY:Standup
            DTSTART;TZID=America/New_York:20261102T090000
            DTEND;TZID=America/New_York:20261102T091500
            RRULE:FREQ=WEEKLY;BYDAY=MO,WE,FR
            EXDATE;TZID=America/New_York:20261223T090000
            """,
            """
            UID:work@google.com
            RECURRENCE-ID;TZID=America/New_York:20261221T090000
            SUMMARY:Standup (late)
            DTSTART;TZID=America/New_York:20261221T100000
            DTEND;TZID=America/New_York:20261221T101500
            """,
            """
            UID:work@google.com
            RECURRENCE-ID:20261225T140000Z
            STATUS:CANCELLED
            DTSTART;TZID=America/New_York:20261225T090000
            """), new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 27));
        var o = Assert.Single(list);
        Assert.Equal("Standup (late)", o.Title);
        Assert.Equal(Utc(12, 21, 15), o.StartUtc);
    }

    [Fact]
    public void A_weekly_repeat_keeps_its_local_time_across_the_clock_change()
    {
        var list = Read(Cal("UID:g\nSUMMARY:Gym\nDTSTART;TZID=America/New_York:20261026T170000\nDTEND;TZID=America/New_York:20261026T180000\nRRULE:FREQ=WEEKLY;INTERVAL=1"),
            new DateOnly(2026, 10, 26), new DateOnly(2026, 11, 9));
        Assert.Equal([Utc(10, 26, 21), Utc(11, 2, 22), Utc(11, 9, 22)], list.Select(o => o.StartUtc));
        Assert.All(list, o => Assert.Equal(TimeSpan.FromHours(1), o.EndUtc - o.StartUtc));
    }

    [Fact]
    public void Count_and_until_end_a_repeat()
    {
        var list = Read(Cal(
            "UID:c\nSUMMARY:Course\nDTSTART;TZID=America/New_York:20261218T190000\nDTEND;TZID=America/New_York:20261218T200000\nRRULE:FREQ=DAILY;COUNT=3",
            "UID:u\nSUMMARY:Trial\nDTSTART:20261220T120000Z\nDTEND:20261220T130000Z\nRRULE:FREQ=DAILY;INTERVAL=2;UNTIL=20261224T120000Z"));
        Assert.Equal([18, 19, 20], list.Where(o => o.Title == "Course").Select(o => o.StartDate.Day));
        Assert.Equal([20, 22, 24], list.Where(o => o.Title == "Trial").Select(o => o.StartDate.Day));
    }

    [Fact]
    public void Monthly_rules_by_weekday_and_day_of_month()
    {
        var list = Read(Cal(
            "UID:m1\nSUMMARY:Book club\nDTSTART;TZID=America/New_York:20260908T200000\nDTEND;TZID=America/New_York:20260908T220000\nRRULE:FREQ=MONTHLY;BYDAY=2TU",
            "UID:m2\nSUMMARY:Last Friday\nDTSTART;TZID=America/New_York:20260925T170000\nDURATION:PT1H\nRRULE:FREQ=MONTHLY;BYDAY=-1FR",
            "UID:m3\nSUMMARY:Rent\nDTSTART;VALUE=DATE:20260131\nRRULE:FREQ=MONTHLY;BYMONTHDAY=-1"),
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));
        Assert.Equal(8, list.Single(o => o.Title == "Book club").StartDate.Day);
        Assert.Equal(25, list.Single(o => o.Title == "Last Friday").StartDate.Day);
        Assert.Equal(31, list.Single(o => o.Title == "Rent").StartDate.Day);
    }

    [Fact]
    public void A_yearly_birthday_from_long_ago_and_a_daily_event_from_years_back_still_show()
    {
        var list = Read(Cal(
            "UID:b\nSUMMARY:Mom's birthday\nDTSTART;VALUE=DATE:19650830\nDTEND;VALUE=DATE:19650831\nRRULE:FREQ=YEARLY",
            "UID:d\nSUMMARY:Vitamins\nDTSTART;TZID=America/New_York:20050101T080000\nDURATION:PT5M\nRRULE:FREQ=DAILY"),
            new DateOnly(2026, 8, 30), new DateOnly(2026, 8, 31));
        Assert.Equal(new DateOnly(2026, 8, 30), list.Single(o => o.Title == "Mom's birthday").StartDate);
        Assert.Equal(2, list.Count(o => o.Title == "Vitamins"));
    }

    [Fact]
    public void Cancelled_free_folded_and_lifehubs_own_events_are_handled()
    {
        var text = Cal(
            "UID:x1\nSUMMARY:Called off\nSTATUS:CANCELLED\nDTSTART:20261221T150000Z\nDTEND:20261221T160000Z",
            "UID:x2\nSUMMARY:Lunch with\n  Sam and Priya\nTRANSP:TRANSPARENT\nDTSTART:20261222T170000Z\nDTEND:20261222T180000Z",
            "UID:0123456789abcdef@lifehub\nSUMMARY:Schedule: Deep work\nDTSTART:20261223T150000Z\nDTEND:20261223T160000Z",
            "UID:x4\nDTSTART:20261224T150000Z\nDTEND:20261224T160000Z\nBEGIN:VALARM\nTRIGGER:-PT10M\nSUMMARY:Alarm text\nEND:VALARM");
        var list = Read(text);
        Assert.Equal(2, list.Count);
        var lunch = list[0];
        Assert.Equal("Lunch with Sam and Priya", lunch.Title);
        Assert.False(lunch.Busy);
        Assert.Equal("Busy", list[1].Title);
    }

    [Fact]
    public void Events_outside_the_window_and_broken_lines_are_left_out()
    {
        var list = Read(Cal(
            "UID:old\nSUMMARY:Old\nDTSTART:20261101T150000Z\nDTEND:20261101T160000Z",
            "UID:bad\nSUMMARY:No start",
            "UID:ok\nSUMMARY:Ok\nDTSTART:20261215T150000Z\nDTEND:20261215T160000Z\nRRULE:FREQ=SOMETIMES"));
        var o = Assert.Single(list);
        Assert.Equal("Ok", o.Title);
    }
}
