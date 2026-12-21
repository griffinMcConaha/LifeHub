using LifeHub.Core.Calendar;
using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.Calendar;

/// <summary>Links, names, the Week page and common blocks (decision 083).</summary>
public sealed class LinkedCalendarRulesTests
{
    [Theory]
    [InlineData("webcal://p52-caldav.icloud.com/published/2/abc", "https://p52-caldav.icloud.com/published/2/abc")]
    [InlineData("  https://calendar.google.com/calendar/ical/me%40gmail.com/private-xyz/basic.ics ", "https://calendar.google.com/calendar/ical/me%40gmail.com/private-xyz/basic.ics")]
    public void Webcal_becomes_https(string text, string expected)
    {
        Assert.Equal(expected, LinkedCalendarRules.Normalise(text, out var problem)!.AbsoluteUri);
        Assert.Null(problem);
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://example.com/cal.ics")]
    [InlineData("not a link")]
    [InlineData("https://me:secret@example.com/cal.ics")]
    [InlineData("ftp://example.com/cal.ics")]
    public void Links_that_cant_be_used_say_why(string text)
    {
        Assert.Null(LinkedCalendarRules.Normalise(text, out var problem));
        Assert.False(string.IsNullOrWhiteSpace(problem));
    }

    [Fact]
    public void Links_get_a_name_from_where_they_come_from()
    {
        Assert.Equal("Google Calendar", LinkedCalendarRules.CleanName(null, new Uri("https://calendar.google.com/x.ics")));
        Assert.Equal("Apple Calendar", LinkedCalendarRules.CleanName(" ", new Uri("https://p52-caldav.icloud.com/x")));
        Assert.Equal("Family", LinkedCalendarRules.CleanName(" Family ", new Uri("https://p52-caldav.icloud.com/x")));
        Assert.Equal("cal.example.com", LinkedCalendarRules.CleanName(null, new Uri("https://cal.example.com/x")));
    }

    private static LinkedEvent Event(string title, DateTime startUtc, DateTime endUtc, bool allDay = false, DateOnly? end = null) => new()
    {
        Title = title,
        StartUtc = startUtc,
        EndUtc = endUtc,
        AllDay = allDay,
        StartDate = DateOnly.FromDateTime(startUtc),
        EndDate = end ?? DateOnly.FromDateTime(startUtc).AddDays(1),
        Busy = !allDay,
        Calendar = new LinkedCalendar { Name = "Google Calendar" },
    };

    [Fact]
    public void The_week_shows_linked_events_read_only_and_suggestions_plan_around_them()
    {
        var monday = new DateOnly(2026, 12, 21);
        var linked = new[]
        {
            Event("Team dinner", new DateTime(2026, 12, 22, 18, 30, 0, DateTimeKind.Utc), new DateTime(2026, 12, 22, 21, 0, 0, DateTimeKind.Utc)),
            Event("Christmas break", new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 27, 0, 0, 0, DateTimeKind.Utc), true, new DateOnly(2026, 12, 27)),
        };
        var plan = LifeOsViews.Week([], [], [], monday, monday, TimeZoneInfo.Utc, monday.ToDateTime(new TimeOnly(8, 0)), linked);

        var tuesday = plan.Days[1];
        var dinner = Assert.Single(tuesday.Schedule);
        Assert.True(dinner.Linked);
        Assert.Equal("Google Calendar", dinner.Calendar);
        Assert.Null(dinner.BlockId);
        Assert.Null(dinner.RoutineId);
        Assert.Equal(["Christmas break"], plan.Days[3].AllDayEvents.Select(e => e.Title));
        Assert.Equal(["Christmas break"], plan.Days[5].AllDayEvents.Select(e => e.Title));
        Assert.Empty(plan.Days[6].AllDayEvents);
        Assert.Empty(plan.Days[3].Schedule);

        // No hobby evening lands on Tuesday's dinner.
        var suggestions = WeekSuggestions.For(plan, [], new SuggestionPrefs(), 360, monday, new TimeOnly(8, 0), new HashSet<string>());
        Assert.DoesNotContain(suggestions, s => s.Kind == SuggestionKind.Hobby && s.Date == tuesday.Date
            && s.Start < new TimeOnly(21, 0) && s.End > new TimeOnly(18, 30));
    }

    [Fact]
    public void The_calendar_page_lists_linked_events_but_the_feed_never_sees_them()
    {
        var day = new DateOnly(2026, 12, 22);
        var e = Event("Team dinner", new DateTime(2026, 12, 22, 18, 30, 0, DateTimeKind.Utc), new DateTime(2026, 12, 22, 21, 0, 0, DateTimeKind.Utc));
        var entries = CalendarViews.Build([], [], [], [], TimeZoneInfo.Utc, day, day, linked: [e]);
        var entry = Assert.Single(entries);
        Assert.Equal(EntryKind.Linked, entry.Kind);
        Assert.Equal(new TimeOnly(18, 30), entry.Start);
        Assert.Equal("Calendar", CalendarViews.KindLabel(entry.Kind));
        Assert.Empty(CalendarViews.Build([], [], [], [], TimeZoneInfo.Utc, day, day));
    }

    [Fact]
    public void Common_blocks_start_with_work_eight_to_five_and_skip_what_is_already_there()
    {
        var work = RoutinePresets.Common[0];
        Assert.Equal("Work", work.Title);
        Assert.Equal(RoutineDays.Weekdays, work.Days);
        Assert.Equal((new TimeOnly(8, 0), new TimeOnly(17, 0)), (work.Start, work.End));
        Assert.Equal(RoutinePresets.Common.Count, RoutinePresets.Common.Select(p => p.Key).Distinct().Count());

        var routine = new[] { new RoutineBlock { Title = " work ", Days = RoutineDays.Monday } };
        Assert.True(RoutinePresets.AlreadyIn(work, routine));
        Assert.False(RoutinePresets.AlreadyIn(RoutinePresets.Common.Single(p => p.Key == "gym"), routine));
        Assert.False(RoutinePresets.AlreadyIn(work, [new RoutineBlock { Title = "Work", Days = RoutineDays.Saturday }]));

        var block = RoutinePresets.ToBlock(work, new TimeOnly(7, 30), new TimeOnly(16, 30));
        Assert.Equal(("Work", RoutineDays.Weekdays, BlockKind.Anchor), (block.Title, block.Days, block.Kind));
        Assert.Equal(new TimeOnly(7, 30), block.Start);
    }
}
