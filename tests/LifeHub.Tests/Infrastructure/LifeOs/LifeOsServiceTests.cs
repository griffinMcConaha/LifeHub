using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.LifeOs;

public sealed class LifeOsServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc));
    private readonly LifeOsService _life;

    public LifeOsServiceTests() =>
        _life = new LifeOsService(_db, new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock), _clock);

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Tasks_move_through_their_states_and_completion_is_stamped_once()
    {
        var t = await _life.AddTaskAsync("Call mom", 15, _life.Today);
        Assert.Equal(TaskState.Next, t.State);
        await _life.SetTaskStateAsync(t.Id, TaskState.Done);
        var done = (await _life.TasksAsync()).Single();
        Assert.Equal(_clock.Now, done.CompletedAt);
        await _life.SetTaskStateAsync(t.Id, TaskState.Next);
        Assert.Null((await _life.TasksAsync()).Single().CompletedAt);

        var inbox = await _life.AddTaskAsync("Someday maybe", null, null);
        Assert.Equal(TaskState.Inbox, inbox.State);
    }

    [Fact]
    public async Task Slipped_decisions_move_drop_or_shelve_the_task()
    {
        var a = await _life.AddTaskAsync("a", null, _life.Today.AddDays(-2));
        var b = await _life.AddTaskAsync("b", null, _life.Today.AddDays(-2));
        var c = await _life.AddTaskAsync("c", null, _life.Today.AddDays(-2));
        await _life.DecideSlippedAsync(a.Id, SlipDecision.NextWeek);
        await _life.DecideSlippedAsync(b.Id, SlipDecision.Someday);
        await _life.DecideSlippedAsync(c.Id, SlipDecision.Drop);
        var tasks = await _life.TasksAsync();
        Assert.Equal(new DateOnly(2026, 12, 14), tasks.Single(t => t.Id == a.Id).PlannedFor);
        Assert.Equal(TaskState.Someday, tasks.Single(t => t.Id == b.Id).State);
        Assert.DoesNotContain(tasks, t => t.Id == c.Id); // dropped tasks leave the lists
    }

    [Fact]
    public async Task Habits_toggle_one_mark_per_day()
    {
        var h = await _life.AddHabitAsync("Walk", 7);
        Assert.True(await _life.ToggleHabitAsync(h.Id, _life.Today));
        Assert.False(await _life.ToggleHabitAsync(h.Id, _life.Today));
        Assert.True(await _life.ToggleHabitAsync(h.Id, _life.Today));
        Assert.Single((await _life.HabitsAsync()).Single().Logs);
    }

    [Fact]
    public async Task One_check_in_a_day_and_ratings_stay_between_1_and_5()
    {
        await _life.SaveCheckInAsync(new CheckIn { Date = _life.Today, Energy = 9, Mood = 3 });
        await _life.SaveCheckInAsync(new CheckIn { Date = _life.Today, Energy = 2, Mood = 0 });
        var c = await _life.CheckInAsync(_life.Today);
        Assert.Equal((2, 1), (c!.Energy!.Value, c.Mood!.Value));
        Assert.Single(await _life.RecentCheckInsAsync(7));
    }

    [Fact]
    public async Task Health_fills_a_check_in_and_a_number_you_change_is_yours_from_then_on()
    {
        // Health first: the day gets a check-in with only its numbers.
        var (row, applied) = await _life.SaveHealthAsync(_life.Today, 7.2m, 30);
        Assert.True(applied.SleepSet && applied.MovementSet);
        var c = (await _life.CheckInAsync(_life.Today))!;
        Assert.Equal((7.2m, 30), (c.SleepHours!.Value, c.MovementMinutes!.Value));
        Assert.True(c.SleepFromHealth && c.MovementFromHealth);
        Assert.Equal(_clock.Now, c.HealthUpdatedAt);

        // Rating the day keeps Health's numbers as Health's.
        await _life.SaveCheckInAsync(new CheckIn { Date = _life.Today, Energy = 4, SleepHours = 7.2m, MovementMinutes = 45 });
        c = (await _life.CheckInAsync(_life.Today))!;
        Assert.True(c.SleepFromHealth);
        Assert.False(c.MovementFromHealth);

        // The next send updates sleep and leaves the movement you typed.
        (_, applied) = await _life.SaveHealthAsync(_life.Today, 6.5m, 60);
        Assert.True(applied.SleepSet);
        Assert.True(applied.MovementKept);
        c = (await _life.CheckInAsync(_life.Today))!;
        Assert.Equal((6.5m, 45, 4), (c.SleepHours!.Value, c.MovementMinutes!.Value, c.Energy!.Value));
        Assert.Equal(row.Date, c.Date);
    }

    [Fact]
    public async Task Energy_is_estimated_from_a_week_of_heart_readings_and_yours_wins()
    {
        // A week of usual mornings: HRV 60, resting 55.
        for (var i = 1; i <= 7; i++)
        {
            await _life.SaveHealthAsync(_life.Today.AddDays(-i), new HealthNumbers(7.5m, null, RestingHeartRate: 55, HeartRateVariability: 60));
        }
        Assert.Null((await _life.CheckInAsync(_life.Today.AddDays(-1)))!.Energy);   // no week behind it yet

        // This morning HRV is down and resting heart rate up: a low-energy day.
        var (row, applied) = await _life.SaveHealthAsync(_life.Today, new HealthNumbers(7.5m, null, RestingHeartRate: 61, HeartRateVariability: 48));
        Assert.True(applied.EnergySet);
        Assert.Equal(1, row.Energy);
        Assert.True(row.EnergyFromHealth);

        // Rate it yourself and the next send leaves it alone.
        await _life.SaveCheckInAsync(new CheckIn { Date = _life.Today, Energy = 3, SleepHours = 7.5m });
        var c = (await _life.CheckInAsync(_life.Today))!;
        Assert.False(c.EnergyFromHealth);
        (_, applied) = await _life.SaveHealthAsync(_life.Today, new HealthNumbers(null, null, RestingHeartRate: 62, HeartRateVariability: 47));
        Assert.True(applied.EnergyKept);
        Assert.Equal(3, (await _life.CheckInAsync(_life.Today))!.Energy);
    }

    [Fact]
    public async Task Removing_Health_numbers_keeps_what_you_typed_and_drops_days_left_empty()
    {
        await _life.SaveHealthAsync(_life.Today.AddDays(-1), 8m, 20);
        await _life.SaveCheckInAsync(new CheckIn { Date = _life.Today, Mood = 3 });
        await _life.SaveHealthAsync(_life.Today, 7m, null);
        Assert.Equal(2, (await _life.HealthSummaryAsync()).Days);

        Assert.Equal(2, await _life.ClearHealthDataAsync());

        var left = await _life.RecentCheckInsAsync(7);
        var today = Assert.Single(left);
        Assert.Equal(3, today.Mood);
        Assert.Null(today.SleepHours);
        Assert.Equal((0, (DateTime?)null), await _life.HealthSummaryAsync());
    }

    [Fact]
    public async Task Capacity_setting_has_a_default_and_limits()
    {
        Assert.Equal(LifeOsService.DefaultCapacity, await _life.CapacityMinutesAsync());
        await _life.SetCapacityMinutesAsync(5000);
        Assert.Equal(16 * 60, await _life.CapacityMinutesAsync());
    }

    [Fact]
    public async Task Blocks_are_stored_in_utc_and_found_by_local_day()
    {
        await _life.AddBlockAsync("Gym", _life.Today, new TimeOnly(18, 0), new TimeOnly(19, 0), BlockKind.Routine);
        await _life.AddBlockAsync("Tomorrow", _life.Today.AddDays(1), new TimeOnly(9, 0), new TimeOnly(10, 0), BlockKind.Anchor);
        Assert.Equal(["Gym"], (await _life.BlocksAsync(_life.Today, _life.Today)).Select(b => b.Title));
        await Assert.ThrowsAsync<ArgumentException>(() => _life.AddBlockAsync("Backwards", _life.Today, new TimeOnly(10, 0), new TimeOnly(9, 0), BlockKind.Routine));
    }

    [Fact]
    public async Task Weekly_review_is_saved_once_per_week()
    {
        var week = LifeOsViews.WeekStart(_life.Today);
        await _life.SaveReviewAsync(week, false, ["One", "Two"], null);
        await _life.SaveReviewAsync(week, false, ["One", "Two", "Three"], "Good week");
        var r = await _life.ReviewAsync(week);
        Assert.Equal(("Three", "Good week"), (r!.Priority3, r.Notes));
    }

    [Fact]
    public async Task Import_adds_the_plan_once_and_joins_steps_to_projects()
    {
        var importer = new PccImporter(_db, Options.Create(new LifeOsOptions()), _clock, NullLogger<PccImporter>.Instance);
        Assert.False(importer.Available);
        var plan = PccImport.Plan(SamplePccBackup.Tabs, new HashSet<string>(), _clock.Now);
        var first = await importer.ImportAsync(plan);
        Assert.Equal(plan.Total, first.Added);

        // The same plan again (a double click) adds nothing.
        var again = await importer.ImportAsync(PccImport.Plan(SamplePccBackup.Tabs, new HashSet<string>(), _clock.Now));
        Assert.Equal(0, again.Added);

        await using var db = _db.CreateDbContext();
        var lab = await db.Projects.Include(p => p.Steps).SingleAsync(p => p.Name == "Practice Lab");
        Assert.Equal(3, lab.Steps.Count);
        Assert.Equal(6, await db.LifeTasks.CountAsync()); // 4 actions and 2 waiting-on items
        Assert.Equal(2, await db.Decisions.CountAsync());
    }

    [Fact]
    public async Task Demo_samples_cover_every_page()
    {
        await new LifeOsSampleData(_db, _clock).SeedAsync();
        var today = _life.Today;
        Assert.NotEmpty(LifeOsViews.Today(await _life.TasksAsync(), today, _life.Zone));
        Assert.Equal(4, (await _life.HabitsAsync()).Count);
        Assert.Equal(4, (await _life.GoalsAsync()).Count);
        Assert.NotEmpty(await _life.BlocksAsync(today, today));
        Assert.NotEmpty(LifeOsViews.Slipped(await _life.TasksAsync(), LifeOsViews.WeekStart(today), today));
        // The Week page has a routine and at least one repeating task to show.
        var routine = await _life.RoutineAsync();
        Assert.Contains(routine, r => r.Title == "Gym");
        Assert.Contains(await _life.TasksAsync(), t => t.Repeats);
        var week = LifeOsViews.Week(await _life.TasksAsync(), await _life.BlocksAsync(today.AddDays(-7), today.AddDays(7)), routine,
            LifeOsViews.WeekStart(today), today, _life.Zone, _life.NowUtc);
        Assert.All(week.Days, d => Assert.NotEmpty(d.Schedule));
    }
}
