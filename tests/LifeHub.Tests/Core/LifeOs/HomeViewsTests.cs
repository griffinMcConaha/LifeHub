using LifeHub.Core.Finance;
using LifeHub.Core.Insights;
using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.LifeOs;

public class HomeViewsTests
{
    private static readonly DateOnly Today = new(2026, 12, 18);

    private static LifeTask Task(int id, string title, TaskState state = TaskState.Next, DateOnly? due = null,
        DateOnly? planned = null, TaskPriority priority = TaskPriority.Normal) =>
        new() { Id = id, Title = title, State = state, DueDate = due, PlannedFor = planned, Priority = priority, CreatedAt = new DateTime(2026, 12, 1) };

    [Fact]
    public void Pull_in_ideas_skip_todays_list_and_parked_tasks_and_put_due_soon_first()
    {
        var tasks = new[]
        {
            Task(1, "Already today", planned: Today),
            Task(2, "Overdue, so on today's list", due: Today.AddDays(-1)),
            Task(3, "Someday", TaskState.Someday),
            Task(4, "Waiting", TaskState.Waiting),
            Task(5, "Top 3, no date", priority: TaskPriority.Top3),
            Task(6, "Due in 3 days", due: Today.AddDays(3)),
            Task(7, "Done", TaskState.Done),
            Task(8, "Planned next week", planned: Today.AddDays(5)),
            Task(9, "Inbox, normal"),
        };

        var ideas = HomeViews.PullInIdeas(tasks, Today);

        Assert.Equal(["Due in 3 days", "Top 3, no date", "Planned next week"], ideas.Select(t => t.Title));
    }

    [Fact]
    public void Coming_up_merges_modules_by_day_and_keeps_past_due_bills_under_today()
    {
        var bills = new[]
        {
            new UpcomingBill(2, "Quicksilver", 209.32m, Today.AddDays(1), null, null, false, null),
            new UpcomingBill(3, "Paid already", 10m, Today.AddDays(1), null, null, true, null),
            new UpcomingBill(4, "Late one", 50m, Today.AddDays(-2), null, null, false, null),
            new UpcomingBill(5, "Too far", 5m, Today.AddDays(9), null, null, false, null),
        };
        var reminders = new[]
        {
            new Reminder { Id = 1, Title = "Today's, shown elsewhere", Date = Today },
            new Reminder { Id = 2, Title = "Call mom", Date = Today.AddDays(2), Time = new TimeOnly(18, 30) },
        };
        var tasks = new[]
        {
            Task(1, "File taxes", due: Today.AddDays(1)),
            Task(2, "On today's list", planned: Today),
            Task(3, "Someday, due soon", TaskState.Someday, due: Today.AddDays(1)),
        };

        var items = HomeViews.ComingUp(bills, reminders, tasks, Today);

        Assert.Equal(["Late one", "Quicksilver", "File taxes", "Call mom"], items.Select(i => i.Title));
        Assert.True(items[0].Late);
        Assert.Equal(Today, items[0].Day);
        Assert.Equal("$50.00, past due", items[0].Detail);
        Assert.Equal("6:30 PM", items[3].Detail);
    }
}
