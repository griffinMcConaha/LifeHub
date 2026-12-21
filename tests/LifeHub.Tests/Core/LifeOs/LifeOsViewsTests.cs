using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.LifeOs;

public sealed class LifeOsViewsTests
{
    private static readonly DateOnly Today = new(2026, 12, 9); // a Wednesday
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    private static LifeTask T(int id, string title, TaskState state = TaskState.Next, DateOnly? planned = null, DateOnly? due = null, TaskPriority priority = TaskPriority.Normal, int? minutes = null, DateTime? completed = null) =>
        new() { Id = id, Title = title, State = state, PlannedFor = planned, DueDate = due, Priority = priority, EstimateMinutes = minutes, CompletedAt = completed };

    [Fact]
    public void Today_holds_planned_carried_over_due_and_finished_today()
    {
        var tasks = new[]
        {
            T(1, "planned today", planned: Today),
            T(2, "carried over", planned: Today.AddDays(-2)),
            T(3, "due today", due: Today, priority: TaskPriority.Top3),
            T(4, "tomorrow", planned: Today.AddDays(1)),
            T(5, "done today", TaskState.Done, planned: Today, completed: new DateTime(2026, 12, 9, 9, 0, 0, DateTimeKind.Utc)),
            T(6, "done yesterday", TaskState.Done, planned: Today.AddDays(-1), completed: new DateTime(2026, 12, 8, 9, 0, 0, DateTimeKind.Utc)),
            T(7, "someday", TaskState.Someday, planned: Today),
            T(8, "no date"),
        };
        Assert.Equal(["due today", "planned today", "carried over", "done today"], LifeOsViews.Today(tasks, Today, Utc).Select(t => t.Title));
    }

    [Theory]
    [InlineData(null, 360, "Your usual day")]
    [InlineData(2, 240, "lighter day")]
    [InlineData(3, 360, "Energy 3 of 5")]
    [InlineData(5, 420, "Energy 5 of 5")]
    public void Capacity_follows_the_morning_check_in(int? energy, int capacity, string basis)
    {
        var tasks = new[] { T(1, "a", minutes: 90), T(2, "b"), T(3, "c", TaskState.Done, minutes: 600) };
        var view = LifeOsViews.Capacity(tasks, 360, energy is null ? null : new CheckIn { Energy = energy });
        Assert.Equal(120, view.PlannedMinutes); // 90 + the 30-minute default; done tasks don't count
        Assert.Equal(capacity, view.CapacityMinutes);
        Assert.Contains(basis, view.Basis, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, 5.5, 240, "5.5 hours of sleep last night, so a lighter day")]
    [InlineData(null, 7.2, 360, "Your usual day")]
    [InlineData(null, 6.0, 360, "Your usual day")]
    [InlineData(4, 5.0, 360, "Energy 4 of 5")]    // a rating wins over the night
    [InlineData(5, 4.0, 420, "Energy 5 of 5")]
    public void Without_an_energy_rating_a_short_night_makes_a_lighter_day(int? energy, double sleep, int capacity, string basis)
    {
        var view = LifeOsViews.Capacity([T(1, "a", minutes: 90)], 360, new CheckIn { Energy = energy, SleepHours = (decimal)sleep, SleepFromHealth = true });
        Assert.Equal(capacity, view.CapacityMinutes);
        Assert.Contains(basis, view.Basis, StringComparison.Ordinal);
    }

    [Fact]
    public void Habit_rates_roll_and_nothing_resets()
    {
        var habit = new Habit { Name = "Walk", Logs = [.. Enumerable.Range(0, 30).Where(i => i % 2 == 0).Select(i => new HabitLog { Date = Today.AddDays(-i) })] };
        var v = LifeOsViews.Habit(habit, Today);
        Assert.True(v.DoneToday);
        Assert.Equal(4, v.DoneLast7);
        Assert.Equal(50, v.Rate30);
        Assert.Equal(84, v.Last84.Count);
        Assert.True(v.Last7[^1]);
    }

    [Fact]
    public void Goal_progress_counts_entries_in_the_current_period()
    {
        var weekly = new Goal { Name = "Review", Cadence = GoalCadence.Weekly, Target = 1, Unit = "review", Entries = [new() { Date = Today.AddDays(-1) }, new() { Date = Today.AddDays(-7) }] };
        var p = LifeOsViews.Progress(weekly, Today);
        Assert.Equal((1m, 1m), (p.Current, p.Target));
        Assert.Equal("1 of 1 review this week", p.Summary);

        var project = new Project { Steps = [new() { State = StepState.Done }, new() { State = StepState.Doing }, new() { State = StepState.Backlog }, new() { State = StepState.Done }] };
        var byProject = LifeOsViews.Progress(new Goal { Name = "Ship", Project = project }, Today);
        Assert.Equal("2 of 4 steps", byProject.Summary);
        Assert.Equal(0.5, byProject.Ratio);

        Assert.Equal("From Finance", LifeOsViews.Progress(new Goal { Name = "House" }, Today, (6800m, 20000m)).Summary);
    }

    [Fact]
    public void Next_steps_prefer_in_progress_then_next_then_sequence()
    {
        var project = new Project
        {
            Steps =
            [
                new() { Id = 1, Title = "later", Sequence = 1 },
                new() { Id = 2, Title = "next", Sequence = 5, State = StepState.Next },
                new() { Id = 3, Title = "doing", Sequence = 9, State = StepState.Doing },
                new() { Id = 4, Title = "done", Sequence = 0, State = StepState.Done },
            ],
        };
        Assert.Equal(["doing", "next", "later"], LifeOsViews.NextSteps(project).Select(s => s.Title));
    }

    [Fact]
    public void Weekly_review_finds_done_and_slipped_and_suggests_top_three()
    {
        var monday = LifeOsViews.WeekStart(Today);
        Assert.Equal(new DateOnly(2026, 12, 7), monday);
        var tasks = new[]
        {
            T(1, "finished", TaskState.Done, completed: new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc)),
            T(2, "slipped", planned: monday),
            T(3, "important", priority: TaskPriority.High),
            T(4, "later this week", planned: Today.AddDays(2)),
        };
        Assert.Equal(["finished"], LifeOsViews.DoneInWeek(tasks, monday, Utc).Select(t => t.Title));
        Assert.Equal(["slipped"], LifeOsViews.Slipped(tasks, monday, Today).Select(t => t.Title));
        var project = new Project { State = ProjectState.Active, Steps = [new() { Title = "project step", State = StepState.Next }] };
        Assert.Equal(["slipped", "important", "project step"], LifeOsViews.TopThreeIdeas(tasks, [project], monday, Today));
    }

    [Fact]
    public void Timeline_shows_the_days_blocks_in_local_time()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var blocks = new[]
        {
            new ScheduleBlock { Id = 1, Title = "Lunch", StartUtc = new DateTime(2026, 12, 9, 17, 0, 0), EndUtc = new DateTime(2026, 12, 9, 17, 30, 0), Kind = BlockKind.Recovery },
            new ScheduleBlock { Id = 2, Title = "Breakfast", StartUtc = new DateTime(2026, 12, 9, 13, 0, 0), EndUtc = new DateTime(2026, 12, 9, 13, 30, 0) },
            new ScheduleBlock { Id = 3, Title = "Late (next day UTC)", StartUtc = new DateTime(2026, 12, 10, 2, 0, 0), EndUtc = new DateTime(2026, 12, 10, 3, 0, 0), Kind = BlockKind.DeepWork },
            new ScheduleBlock { Id = 4, Title = "Skipped", StartUtc = new DateTime(2026, 12, 9, 15, 0, 0), EndUtc = new DateTime(2026, 12, 9, 16, 0, 0), Skipped = true },
        };
        var items = LifeOsViews.Timeline(blocks, Today, zone, new DateTime(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc));
        Assert.Equal(["Breakfast", "Lunch", "Late (next day UTC)"], items.Select(i => i.Title));
        Assert.Equal(8, items[0].StartLocal.Hour);
        Assert.True(items[0].Past);
        Assert.False(items[1].Past);
        Assert.Equal("Deep work", items[2].Kind);
    }

    [Theory]
    [InlineData("Call mom 15m", "Call mom", 15)]
    [InlineData("Write case study 1h 30m", "Write case study", 90)]
    [InlineData("Taxes 90 min", "Taxes", 90)]
    [InlineData("Gym 1h", "Gym", 60)]
    [InlineData("Read chapter 12", "Read chapter 12", null)]
    [InlineData("15m", "15m", null)]
    public void Quick_add_reads_a_trailing_duration(string text, string title, int? minutes)
    {
        var q = LifeOsViews.ParseQuick(text);
        Assert.Equal((title, minutes), (q.Title, q.Minutes));
    }

    [Theory]
    [InlineData("2026-12-09", "2026-11-30")] // Wednesday: last week
    [InlineData("2026-12-07", "2026-11-30")] // Monday: last week
    [InlineData("2026-12-12", "2026-12-07")] // Saturday: this week
    [InlineData("2026-12-13", "2026-12-07")] // Sunday: this week
    public void The_review_looks_back_on_the_right_week(string today, string monday) =>
        Assert.Equal(DateOnly.Parse(monday, System.Globalization.CultureInfo.InvariantCulture), LifeOsViews.ReviewWeek(DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture)));
}
