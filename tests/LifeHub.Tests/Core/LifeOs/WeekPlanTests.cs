using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.LifeOs;

public class WeekPlanTests
{
    private static readonly DateOnly Monday = new(2026, 12, 14);
    private static readonly DateOnly Today = new(2026, 12, 16); // Wednesday
    private static readonly DateTime NowUtc = new(2026, 12, 16, 15, 0, 0, DateTimeKind.Utc);
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.Utc;

    private static int _id;
    private static LifeTask T(string title, DateOnly? planned = null, DateOnly? due = null, TaskState state = TaskState.Next) =>
        new() { Id = ++_id, Title = title, PlannedFor = planned, DueDate = due, State = state };

    private static WeekPlan Plan(IEnumerable<LifeTask> tasks, IEnumerable<RoutineBlock>? routine = null, DateOnly? weekStart = null) =>
        LifeOsViews.Week(tasks, [], routine ?? [], weekStart ?? Monday, Today, Zone, NowUtc);

    private static IEnumerable<string> On(WeekPlan p, DateOnly day) => p.Days.Single(d => d.Date == day).Tasks.Select(t => t.Title);

    [Fact]
    public void Tasks_sit_on_their_planned_day_or_else_their_due_day()
    {
        var plan = Plan([
            T("Planned Fri", planned: Monday.AddDays(4)),
            T("Due Sat", due: Monday.AddDays(5)),
            T("Planned Thu, due Sun", planned: Monday.AddDays(3), due: Monday.AddDays(6)),
        ]);
        Assert.Equal(["Planned Fri"], On(plan, Monday.AddDays(4)));
        Assert.Equal(["Due Sat"], On(plan, Monday.AddDays(5)));
        Assert.Equal(["Planned Thu, due Sun"], On(plan, Monday.AddDays(3)));
        Assert.Empty(On(plan, Monday.AddDays(6)));
    }

    [Fact]
    public void Carried_over_and_overdue_tasks_land_on_today_in_this_week_only()
    {
        var tasks = new[] { T("From last week", planned: Monday.AddDays(-3)), T("Overdue", due: Monday) };
        Assert.Equal(["From last week", "Overdue"], On(Plan(tasks), Today).Order());
        Assert.All(Plan(tasks, weekStart: Monday.AddDays(7)).Days, d => Assert.Empty(d.Tasks));
    }

    [Fact]
    public void Undated_tasks_go_in_the_tray_and_someday_ones_stay_out()
    {
        var plan = Plan([T("No day"), T("Someday", state: TaskState.Someday), T("Waiting", due: Today, state: TaskState.Waiting)]);
        Assert.Equal(["No day"], plan.Unplanned.Select(t => t.Title));
        Assert.All(plan.Days, d => Assert.Empty(d.Tasks));
    }

    [Fact]
    public void Done_tasks_show_on_the_day_they_were_finished()
    {
        var done = T("Done Tuesday", planned: Monday, state: TaskState.Done);
        done.CompletedAt = new DateTime(2026, 12, 15, 18, 0, 0, DateTimeKind.Utc);
        Assert.Equal(["Done Tuesday"], On(Plan([done]), Monday.AddDays(1)));
    }

    [Fact]
    public void A_repeat_shows_its_later_copies_from_today_on()
    {
        var gymBag = T("Wash gym bag", due: Monday);
        gymBag.RepeatUnit = RepeatUnit.Day;
        gymBag.RepeatEvery = 2;
        gymBag.RepeatAnchor = Monday;
        var plan = Plan([gymBag]);
        // Every 2 days from Monday. It's overdue, so the real one sits on today; finishing it today makes
        // Friday's copy (Wednesday's date has been reached), then Sunday's.
        Assert.Equal(["Wash gym bag"], On(plan, Today));
        Assert.Equal([Monday.AddDays(4), Monday.AddDays(6)], plan.Days.Where(d => d.Repeats.Count > 0).Select(d => d.Date));
    }

    [Fact]
    public void Planned_minutes_count_open_tasks_with_a_guess_for_no_estimate()
    {
        var a = T("a", planned: Today); a.EstimateMinutes = 45;
        var b = T("b", planned: Today);
        Assert.Equal(75, Plan([a, b]).Days.Single(d => d.Date == Today).PlannedMinutes);
    }

    [Fact]
    public void Routine_blocks_show_on_their_weekdays_at_wall_clock_time()
    {
        var gym = new RoutineBlock { Id = 1, Title = "Gym", Days = RoutineDays.Monday | RoutineDays.Wednesday | RoutineDays.Friday, Start = new(16, 0), End = new(17, 0) };
        var fun = new RoutineBlock { Id = 2, Title = "Something fun", Days = RoutineDays.Every, Start = new(19, 0), End = new(20, 30) };
        var plan = Plan([], [gym, fun]);
        Assert.Equal(["Gym", "Something fun"], plan.Days.Single(d => d.Date == Today).Schedule.Select(i => i.Title));
        Assert.Equal(["Something fun"], plan.Days.Single(d => d.Date == Monday.AddDays(1)).Schedule.Select(i => i.Title));
        var item = plan.Days.Single(d => d.Date == Today).Schedule[0];
        Assert.Equal(Today.ToDateTime(new TimeOnly(16, 0)), item.StartLocal);
        Assert.False(item.Past); // it's 3 PM
        Assert.True(plan.Days.Single(d => d.Date == Monday).Schedule[0].Past);
    }

    [Fact]
    public void Routine_stays_at_its_clock_time_across_a_daylight_saving_change()
    {
        var ny = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var gym = new RoutineBlock { Id = 1, Title = "Gym", Days = RoutineDays.Every, Start = new(16, 0), End = new(17, 0) };
        // US clocks go back on Nov 1 2026.
        foreach (var day in new[] { new DateOnly(2026, 10, 31), new DateOnly(2026, 11, 2) })
        {
            var item = LifeOsViews.Timeline([], [gym], day, ny, NowUtc).Single();
            Assert.Equal(new TimeOnly(16, 0), TimeOnly.FromDateTime(item.StartLocal));
        }
    }

    [Fact]
    public void Archived_routine_blocks_and_ones_past_midnight()
    {
        var old = new RoutineBlock { Id = 1, Title = "Old", Days = RoutineDays.Every, Start = new(8, 0), End = new(9, 0), Archived = true };
        var late = new RoutineBlock { Id = 2, Title = "Late show", Days = RoutineDays.Every, Start = new(23, 0), End = new(0, 30) };
        var item = LifeOsViews.Timeline([], [old, late], Today, Zone, NowUtc).Single();
        Assert.Equal("Late show", item.Title);
        Assert.Equal(Today.AddDays(1).ToDateTime(new TimeOnly(0, 30)), item.EndLocal);
    }

    [Theory]
    [InlineData(RoutineDays.Every, "Every day")]
    [InlineData(RoutineDays.Weekdays, "Weekdays")]
    [InlineData(RoutineDays.Weekend, "Weekends")]
    [InlineData(RoutineDays.Monday | RoutineDays.Wednesday | RoutineDays.Friday, "Mon, Wed, Fri")]
    public void Routine_days_in_words(RoutineDays days, string expected) => Assert.Equal(expected, days.Label());

    [Fact]
    public void Task_edit_checks_what_it_can_save()
    {
        Assert.Empty(new TaskEdit { Title = "Call mom" }.Validate());
        Assert.NotEmpty(new TaskEdit { Title = "  " }.Validate());
        Assert.NotEmpty(new TaskEdit { Title = "x", EstimateMinutes = 0 }.Validate());
        Assert.NotEmpty(new TaskEdit { Title = "x", RepeatUnit = RepeatUnit.Month, RepeatEvery = 0 }.Validate());
        Assert.Empty(new TaskEdit { Title = "x", RepeatUnit = RepeatUnit.None, RepeatEvery = 0 }.Validate());
    }
}
