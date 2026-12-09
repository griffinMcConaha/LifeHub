using LifeHub.Core.Insights;

namespace LifeHub.Tests.Core.Insights;

public sealed class ReminderRulesTests
{
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    [Theory]
    [InlineData(ReminderRepeat.Daily, "2026-12-09", "2026-12-09", "2026-12-10")]
    [InlineData(ReminderRepeat.Daily, "2026-12-01", "2026-12-09", "2026-12-10")]
    [InlineData(ReminderRepeat.Weekly, "2026-12-07", "2026-12-09", "2026-12-14")]
    [InlineData(ReminderRepeat.Weekdays, "2026-12-11", "2026-12-11", "2026-12-14")] // Friday → Monday
    [InlineData(ReminderRepeat.Monthly, "2026-01-31", "2026-01-31", "2026-02-28")]
    [InlineData(ReminderRepeat.Monthly, "2026-01-31", "2026-02-28", "2026-03-31")]  // back to the 31st
    [InlineData(ReminderRepeat.Yearly, "2024-02-29", "2024-02-29", "2025-02-28")]
    [InlineData(ReminderRepeat.Weekly, "2026-12-20", "2026-12-09", "2026-12-20")]   // not started yet
    public void Next_date_follows_the_repeat(ReminderRepeat repeat, string anchor, string after, string expected) =>
        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            ReminderRules.Next(DateOnly.Parse(anchor, System.Globalization.CultureInfo.InvariantCulture), repeat, DateOnly.Parse(after, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void One_off_reminders_have_no_next_date() =>
        Assert.Throws<ArgumentException>(() => ReminderRules.Next(D(2026, 12, 9), ReminderRepeat.None, D(2026, 12, 9)));

    [Fact]
    public void Status_follows_time_snooze_and_done()
    {
        var now = new DateTime(2026, 12, 9, 10, 0, 0);
        var r = new Reminder { Date = D(2026, 12, 9), Time = new TimeOnly(9, 30) };
        Assert.Equal(ReminderStatus.Due, ReminderRules.Status(r, now));
        r.Time = new TimeOnly(11, 0);
        Assert.Equal(ReminderStatus.Upcoming, ReminderRules.Status(r, now));
        r.Time = null; // all day: due from midnight
        Assert.Equal(ReminderStatus.Due, ReminderRules.Status(r, now));
        r.SnoozedUntil = now.AddHours(1);
        Assert.Equal(ReminderStatus.Snoozed, ReminderRules.Status(r, now));
        Assert.Equal(ReminderStatus.Due, ReminderRules.Status(r, now.AddHours(2)));
        r.DoneAt = DateTime.UtcNow;
        Assert.Equal(ReminderStatus.Done, ReminderRules.Status(r, now));
    }

    [Fact]
    public void Occurrences_cover_a_range()
    {
        var weekly = new Reminder { Date = D(2026, 11, 2), Repeat = ReminderRepeat.Weekly }; // Mondays
        Assert.Equal([D(2026, 12, 7), D(2026, 12, 14)], ReminderRules.Occurrences(weekly, D(2026, 12, 3), D(2026, 12, 16)));
        var once = new Reminder { Date = D(2026, 12, 10) };
        Assert.Single(ReminderRules.Occurrences(once, D(2026, 12, 1), D(2026, 12, 31)));
        Assert.Empty(ReminderRules.Occurrences(once, D(2026, 12, 11), D(2026, 12, 31)));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("/finance/recurring", true)]
    [InlineData("https://example.com/pay", true)]
    [InlineData("http://example.com", false)]
    [InlineData("//evil.example", false)]
    [InlineData("/\\evil.example", false)]
    [InlineData("javascript:alert(1)", false)]
    public void Links_are_a_lifehub_page_or_https(string? link, bool ok) => Assert.Equal(ok, ReminderRules.IsSafeLink(link));

    [Theory]
    [InlineData(1, "1st")] [InlineData(2, "2nd")] [InlineData(3, "3rd")] [InlineData(11, "11th")] [InlineData(22, "22nd")] [InlineData(31, "31st")]
    public void Ordinals(int n, string s) => Assert.Equal(s, ReminderRules.Ordinal(n));
}
