using LifeHub.Core.Insights;
using LifeHub.Web.Insights;

namespace LifeHub.Tests.Web;

public sealed class ReminderNotificationTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 10, 0, 0);

    [Fact]
    public void Only_due_reminders_and_a_summary_past_five()
    {
        var list = Enumerable.Range(1, 7).Select(i => new Reminder { Id = i, Title = $"R{i}", Date = new DateOnly(2026, 12, 9), Time = new TimeOnly(8, i) })
            .Append(new Reminder { Title = "Later", Date = new DateOnly(2026, 12, 9), Time = new TimeOnly(15, 0) })
            .Append(new Reminder { Title = "Snoozed", Date = new DateOnly(2026, 12, 9), SnoozedUntil = Now.AddHours(1) })
            .ToList();
        var n = ReminderNotificationSource.Build(list, Now);
        Assert.Equal(6, n.Count);
        Assert.Equal("R1", n[0].Title);
        Assert.Equal("Due at 8:01 AM. Mark it done or snooze it on Reminders.", n[0].Detail);
        Assert.Equal("2 more reminders due", n[^1].Title);
    }

    [Fact]
    public void Links_inside_lifehub_are_kept_and_outside_ones_go_to_reminders()
    {
        var list = new[]
        {
            new Reminder { Title = "Bill", Date = new DateOnly(2026, 12, 8), Link = "/finance/recurring" },
            new Reminder { Title = "Site", Date = new DateOnly(2026, 12, 7), Link = "https://example.com" },
        };
        var n = ReminderNotificationSource.Build(list, Now);
        Assert.Equal("/insights/reminders", n[0].Href);
        Assert.Equal("Due 2 days ago. Mark it done or snooze it on Reminders.", n[0].Detail);
        Assert.Equal("/finance/recurring", n[1].Href);
        Assert.StartsWith("Due yesterday", n[1].Detail, StringComparison.Ordinal);
    }
}
