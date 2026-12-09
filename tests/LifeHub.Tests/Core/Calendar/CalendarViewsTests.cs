using LifeHub.Core.Calendar;
using LifeHub.Core.Finance;
using LifeHub.Core.Insights;
using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.Calendar;

public sealed class CalendarViewsTests
{
    private static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2026, 12, 31);

    private static IReadOnlyList<CalendarEntry> Build(
        IEnumerable<ScheduleBlock>? blocks = null, IEnumerable<LifeTask>? tasks = null,
        IEnumerable<Goal>? goals = null, IEnumerable<UpcomingBill>? bills = null) =>
        CalendarViews.Build(blocks ?? [], tasks ?? [], goals ?? [], bills ?? [], NewYork, From, To);

    [Fact]
    public void Month_grid_is_whole_monday_weeks()
    {
        var days = CalendarViews.MonthGrid(new DateOnly(2026, 12, 9));
        Assert.Equal(new DateOnly(2026, 11, 30), days[0]);           // Monday
        Assert.Equal(new DateOnly(2027, 1, 3), days[^1]);            // Sunday
        Assert.Equal(0, days.Count % 7);
        Assert.Equal(DayOfWeek.Monday, CalendarViews.WeekGrid(new DateOnly(2026, 12, 13))[0].DayOfWeek);
    }

    [Fact]
    public void Blocks_land_on_their_local_day_with_local_times()
    {
        // 03:30 UTC on the 10th is 22:30 on the 9th in New York.
        var block = new ScheduleBlock { Title = "Wind down", StartUtc = new DateTime(2026, 12, 10, 3, 30, 0, DateTimeKind.Utc), EndUtc = new DateTime(2026, 12, 10, 4, 0, 0, DateTimeKind.Utc), Kind = BlockKind.Recovery };
        var skipped = new ScheduleBlock { Title = "Gym", StartUtc = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc), EndUtc = new DateTime(2026, 12, 9, 13, 0, 0, DateTimeKind.Utc), Skipped = true };
        var e = Assert.Single(Build(blocks: [block, skipped]));
        Assert.Equal(new DateOnly(2026, 12, 9), e.Date);
        Assert.Equal(new TimeOnly(22, 30), e.Start);
        Assert.Equal(EntryKind.Block, e.Kind);
        Assert.Equal("Recovery", e.Detail);
    }

    [Fact]
    public void Tasks_show_when_planned_and_when_due_but_once_if_the_same_day()
    {
        var tasks = new[]
        {
            new LifeTask { Title = "Both", PlannedFor = new(2026, 12, 7), DueDate = new(2026, 12, 10), State = TaskState.Next, EstimateMinutes = 30 },
            new LifeTask { Title = "Same day", PlannedFor = new(2026, 12, 8), DueDate = new(2026, 12, 8), State = TaskState.Next },
            new LifeTask { Title = "Dropped", DueDate = new(2026, 12, 8), State = TaskState.Dropped },
            new LifeTask { Title = "Done", DueDate = new(2026, 12, 3), State = TaskState.Done },
            new LifeTask { Title = "Next year", DueDate = new(2027, 1, 5), State = TaskState.Next },
        };
        var list = Build(tasks: tasks);
        Assert.Equal(["Done", "Both", "Same day", "Both"], list.Select(e => e.Title));
        Assert.Equal([EntryKind.TaskDue, EntryKind.Planned, EntryKind.TaskDue, EntryKind.TaskDue], list.Select(e => e.Kind));
        Assert.True(list[0].Done);
        Assert.Equal("30 min", list[1].Detail);
    }

    [Fact]
    public void Bills_and_goal_deadlines_join_in_and_inactive_or_archived_stay_out()
    {
        var bills = new[]
        {
            new UpcomingBill(5, "Rent", 1200m, new DateOnly(2026, 12, 1), "Housing", "Active", false, "F"),
            new UpcomingBill(6, "Old gym", 30m, new DateOnly(2026, 12, 2), null, "Inactive", false, "F"),
            new UpcomingBill(7, "Phone", 45m, new DateOnly(2026, 12, 2), null, null, true, "F"),
        };
        var goals = new[]
        {
            new Goal { Name = "Emergency fund", DueDate = new DateOnly(2026, 12, 31) },
            new Goal { Name = "Old goal", DueDate = new DateOnly(2026, 12, 15), Archived = true },
        };
        var list = Build(goals: goals, bills: bills);
        Assert.Equal(["Rent", "Phone", "Emergency fund"], list.Select(e => e.Title));
        Assert.Equal(1200m, list[0].Amount);
        Assert.Equal(CalendarViews.Finance, list[0].Module);
        Assert.True(list[1].Done);
        Assert.Equal(EntryKind.Goal, list[2].Kind);
    }

    [Fact]
    public void All_day_items_come_before_timed_ones_and_times_are_in_order()
    {
        DateTime Utc(int h) => new(2026, 12, 9, h, 0, 0, DateTimeKind.Utc);
        var blocks = new[]
        {
            new ScheduleBlock { Title = "Late", StartUtc = Utc(20), EndUtc = Utc(21) },
            new ScheduleBlock { Title = "Early", StartUtc = Utc(14), EndUtc = Utc(15) },
        };
        var tasks = new[] { new LifeTask { Title = "Due", DueDate = new(2026, 12, 9), State = TaskState.Next } };
        Assert.Equal(["Due", "Early", "Late"], Build(blocks: blocks, tasks: tasks).Select(e => e.Title));
    }

    [Fact]
    public void Reminders_show_on_each_date_they_fall_on()
    {
        var reminders = new[]
        {
            new Reminder { Title = "Recycling", Date = new DateOnly(2026, 11, 30), Time = new TimeOnly(7, 30), Repeat = ReminderRepeat.Weekly },
            new Reminder { Title = "Done one", Date = new DateOnly(2026, 12, 5), DoneAt = DateTime.UtcNow },
            new Reminder { Title = "Passport", Date = new DateOnly(2026, 12, 20), Link = "https://example.com" },
        };
        var list = CalendarViews.Build([], [], [], [], NewYork, From, To, reminders);
        Assert.Equal(4, list.Count(e => e.Title == "Recycling"));   // Mondays 7, 14, 21 and 28; Nov 30 is before the range
        Assert.DoesNotContain(list, e => e.Title == "Done one");
        var passport = Assert.Single(list, e => e.Title == "Passport");
        Assert.Equal("/insights/reminders", passport.Href);                          // outside links stay off the calendar
        Assert.Equal(EntryKind.Reminder, passport.Kind);
    }
}
