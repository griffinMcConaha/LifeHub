using LifeHub.Core.Finance;
using LifeHub.Core.Insights;
using LifeHub.Core.Insights.Ask;
using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.Insights;

public sealed class WeeklyDigestTests
{
    private static readonly DateOnly Today = new(2026, 12, 13);              // a Sunday
    private static readonly DateTime Now = new(2026, 12, 13, 18, 5, 0);
    private static readonly DigestSchedule SundayEvening = new(true, DayOfWeek.Sunday, 18);

    [Fact]
    public void The_slot_is_the_last_scheduled_time_at_or_before_now()
    {
        Assert.Equal(new DateTime(2026, 12, 13, 18, 0, 0), WeeklyDigest.LastSlot(SundayEvening, Now));
        Assert.Equal(new DateTime(2026, 12, 6, 18, 0, 0), WeeklyDigest.LastSlot(SundayEvening, new DateTime(2026, 12, 13, 17, 59, 0)));
        Assert.Equal(new DateTime(2026, 12, 13, 18, 0, 0), WeeklyDigest.LastSlot(SundayEvening, new DateTime(2026, 12, 16, 9, 0, 0)));
    }

    [Fact]
    public void Each_slot_goes_out_once_and_only_while_fresh()
    {
        var slot = new DateTime(2026, 12, 13, 18, 0, 0);
        Assert.Equal(slot, WeeklyDigest.Due(SundayEvening, Now, lastSent: slot.AddDays(-7)));
        Assert.Equal(slot, WeeklyDigest.Due(SundayEvening, Now, lastSent: null));
        Assert.Null(WeeklyDigest.Due(SundayEvening, Now, lastSent: slot));
        Assert.Null(WeeklyDigest.Due(SundayEvening, slot.AddHours(13), lastSent: null));   // too late: skip this week
        Assert.Null(WeeklyDigest.Due(SundayEvening with { On = false }, Now, lastSent: null));
    }

    private static AskData Data(FinanceSnapshot? money = null, IReadOnlyList<LifeTask>? tasks = null, IReadOnlyList<CheckIn>? checkIns = null) =>
        new(Today, Now, TimeZoneInfo.Utc, money, tasks ?? [], checkIns ?? [], []);

    [Fact]
    public void A_quiet_week_still_says_what_is_due()
    {
        var d = WeeklyDigest.Write(Data());
        Assert.Equal("Your week ahead", d.Title);
        Assert.Equal(["Nothing due or planned in the next 7 days."], d.Lines);
    }

    [Fact]
    public void The_digest_counts_the_week_and_leaves_out_amounts()
    {
        var tasks = new[]
        {
            new LifeTask { Title = "Taxes", DueDate = Today.AddDays(2), State = TaskState.Next },
            new LifeTask { Title = "Report", PlannedFor = Today.AddDays(1), State = TaskState.Next },
            new LifeTask { Title = "Shipped", State = TaskState.Done, CompletedAt = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc) },
            new LifeTask { Title = "Long ago", State = TaskState.Done, CompletedAt = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc) },
        };
        var money = FinanceSnapshot.Empty("Test", DateTimeOffset.UnixEpoch) with
        {
            Bills = [new(2, "Rent", 1450m, Today.AddDays(1), null, null, false, null), new(3, "Phone", 65.12m, Today.AddDays(4), null, null, false, null),
                new(4, "Gym", 30m, Today.AddDays(-2), null, null, false, null), new(5, "Paid one", 10m, Today.AddDays(2), null, null, true, null)],
        };
        var nights = new[] { 7m, 8m, 6m }.Select((h, i) => new CheckIn { Date = Today.AddDays(-1 - i), SleepHours = h }).ToList();
        var card = new InsightCard("k", "Finance", InsightTone.Watch, "Dining out is running ahead of usual", "", "", "/finance", "Open Finance");

        var d = WeeklyDigest.Write(Data(money, tasks, nights), card);

        Assert.Equal(
        [
            "1 task due and 1 planned in the next 7 days.",
            "You finished 1 task in the last 7 days.",
            "2 bills due: Rent (Mon) and Phone (Thu).",
            "1 bill is past due.",
            "You averaged 7 hours of sleep over 3 nights logged.",
            "Worth a look: Dining out is running ahead of usual",
        ], d.Lines);
        Assert.DoesNotContain("$", d.Body);
        Assert.DoesNotContain("1450", d.Body);
    }

    [Fact]
    public void Sleep_needs_three_nights()
    {
        var two = new[] { new CheckIn { Date = Today.AddDays(-1), SleepHours = 7m }, new CheckIn { Date = Today.AddDays(-2), SleepHours = 6m } };
        Assert.DoesNotContain(WeeklyDigest.Write(Data(checkIns: two)).Lines, l => l.Contains("sleep", StringComparison.Ordinal));
    }
}
