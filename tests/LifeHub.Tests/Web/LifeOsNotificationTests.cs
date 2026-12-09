using LifeHub.Core.LifeOs;
using LifeHub.Web.LifeOs;

namespace LifeHub.Tests.Web;

public sealed class LifeOsNotificationTests
{
    private static readonly DateOnly Wednesday = new(2026, 12, 9);

    private static LifeTask Task(string title, DateOnly? due, TaskState state = TaskState.Next) =>
        new() { Title = title, DueDate = due, State = state };

    [Fact]
    public void Overdue_tasks_lead_and_due_today_is_mentioned()
    {
        var tasks = new[]
        {
            Task("Late", Wednesday.AddDays(-2)),
            Task("Also late", Wednesday.AddDays(-1)),
            Task("Today", Wednesday),
            Task("Done late", Wednesday.AddDays(-3), TaskState.Done),
            Task("Later", Wednesday.AddDays(4)),
        };
        var n = Assert.Single(LifeOsNotificationSource.Build(tasks, null, Wednesday));
        Assert.Equal("2 tasks overdue", n.Title);
        Assert.StartsWith("And 1 due today", n.Detail, StringComparison.Ordinal);
        Assert.Equal("/lifeos/board", n.Href);
    }

    [Fact]
    public void Due_today_alone_is_its_own_nudge()
    {
        var n = Assert.Single(LifeOsNotificationSource.Build([Task("Today", Wednesday)], null, Wednesday));
        Assert.Equal("1 task due today", n.Title);
    }

    [Theory]
    [InlineData(12, true)]   // Saturday
    [InlineData(13, true)]   // Sunday
    [InlineData(14, true)]   // Monday
    [InlineData(15, false)]  // Tuesday
    [InlineData(11, false)]  // Friday
    public void Weekly_review_nudges_from_saturday_to_monday(int day, bool expected)
    {
        var today = new DateOnly(2026, 12, day);
        var list = LifeOsNotificationSource.Build([Task("Someday", null)], null, today);
        Assert.Equal(expected, list.Any(n => n.Href == "/lifeos/review"));
    }

    [Fact]
    public void A_finished_or_skipped_review_or_an_empty_install_stays_quiet()
    {
        var saturday = new DateOnly(2026, 12, 12);
        var review = new WeeklyReview { WeekOf = LifeOsViews.ReviewWeek(saturday), Skipped = true };
        Assert.Empty(LifeOsNotificationSource.Build([Task("Someday", null)], review, saturday));
        Assert.Empty(LifeOsNotificationSource.Build([], null, saturday));
    }
}
