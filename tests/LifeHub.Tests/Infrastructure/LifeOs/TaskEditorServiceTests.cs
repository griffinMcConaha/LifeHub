using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.LifeOs;

/// <summary>The task editor, repeating tasks and the weekly routine (decision 061).</summary>
public sealed class TaskEditorServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly ZonedClock _clock = new(new DateTime(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc), TimeZoneInfo.Utc);
    private readonly LifeOsService _life;

    public TaskEditorServiceTests() =>
        _life = new LifeOsService(_db, new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock), _clock);

    public void Dispose() => _db.Dispose();

    private DateOnly Today => _life.Today;

    private async Task<List<LifeTask>> AllAsync()
    {
        await using var db = _db.CreateDbContext();
        return await db.LifeTasks.AsNoTracking().OrderBy(t => t.Id).ToListAsync();
    }

    [Fact]
    public async Task Adds_a_task_with_every_field_and_reads_it_back()
    {
        await using (var db = _db.CreateDbContext())
        {
            db.Projects.Add(new Project { Name = "LifeHub", CreatedAt = _clock.Now });
            db.Goals.Add(new Goal { Name = "Ship LifeOS", CreatedAt = _clock.Now });
            await db.SaveChangesAsync();
        }
        var saved = await _life.SaveTaskAsync(new TaskEdit
        {
            Title = "  Write the week page  ",
            Notes = "Columns on desktop",
            Area = "Work",
            Priority = TaskPriority.High,
            EstimateMinutes = 90,
            DueDate = Today.AddDays(2),
            PlannedFor = Today.AddDays(1),
            ProjectId = 1,
            GoalId = 1,
        });
        var t = await _life.TaskAsync(saved.Id);
        Assert.NotNull(t);
        Assert.Equal("Write the week page", t.Title);
        Assert.Equal(("Columns on desktop", "Work", TaskPriority.High, 90), (t.Notes, t.Area, t.Priority, t.EstimateMinutes));
        Assert.Equal((Today.AddDays(2), Today.AddDays(1)), (t.DueDate, t.PlannedFor));
        Assert.Equal(("LifeHub", "Ship LifeOS"), (t.Project?.Name, t.Goal?.Name));
        Assert.Equal(TaskState.Next, t.State); // it has a day, so it isn't in the inbox
    }

    [Fact]
    public async Task Editing_changes_only_what_was_changed_and_blank_text_clears()
    {
        var t = await _life.AddTaskAsync("Call the bank", 15, Today, "Money", TaskPriority.Top3);
        var edit = TaskEdit.From((await _life.TaskAsync(t.Id))!) with { Title = "Call the bank about the card", Area = "  ", DueDate = Today.AddDays(3) };
        await _life.SaveTaskAsync(edit);
        var after = (await _life.TaskAsync(t.Id))!;
        Assert.Equal("Call the bank about the card", after.Title);
        Assert.Null(after.Area);
        Assert.Equal((15, TaskPriority.Top3, Today, Today.AddDays(3)), (after.EstimateMinutes, after.Priority, after.PlannedFor, after.DueDate));
        Assert.Equal(TaskState.Next, after.State);
    }

    [Fact]
    public async Task Saving_refuses_a_task_with_no_name()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _life.SaveTaskAsync(new TaskEdit { Title = " " }));
        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task Delete_removes_the_task_and_a_copy_forgets_its_source()
    {
        var rent = await _life.SaveTaskAsync(new TaskEdit { Title = "Pay rent", DueDate = Today, RepeatUnit = RepeatUnit.Month });
        await _life.SetTaskStateAsync(rent.Id, TaskState.Done);
        await _life.DeleteTaskAsync(rent.Id);
        var left = Assert.Single(await AllAsync());
        Assert.Null(left.RepeatedFromId);
        Assert.Equal(Today.AddMonths(1), left.DueDate);
    }

    [Fact]
    public async Task Finishing_a_repeat_makes_one_next_copy_and_reopening_takes_it_back()
    {
        var filter = await _life.SaveTaskAsync(new TaskEdit { Title = "Change the furnace filter", DueDate = Today, RepeatUnit = RepeatUnit.Month, RepeatEvery = 3 });
        await _life.SetTaskStateAsync(filter.Id, TaskState.Done);
        var all = await AllAsync();
        Assert.Equal(2, all.Count);
        var next = all.Single(t => t.Id != filter.Id);
        Assert.Equal((Today.AddMonths(3), filter.Id, TaskState.Next), (next.DueDate, next.RepeatedFromId, next.State));

        await _life.SetTaskStateAsync(filter.Id, TaskState.Next); // a mis-tap
        Assert.Single(await AllAsync());

        await _life.SetTaskStateAsync(filter.Id, TaskState.Done);
        await _life.SetTaskStateAsync(filter.Id, TaskState.Done); // a second save of the same state
        Assert.Equal(2, (await AllAsync()).Count);
    }

    [Fact]
    public async Task Reopening_keeps_a_copy_that_was_already_finished()
    {
        var t = await _life.SaveTaskAsync(new TaskEdit { Title = "Water plants", DueDate = Today, RepeatUnit = RepeatUnit.Week });
        await _life.SetTaskStateAsync(t.Id, TaskState.Done);
        var copy = (await AllAsync()).Single(x => x.Id != t.Id);
        await _life.SetTaskStateAsync(copy.Id, TaskState.Done);
        await _life.SetTaskStateAsync(t.Id, TaskState.Next);
        Assert.Contains(await AllAsync(), x => x.Id == copy.Id && x.State == TaskState.Done);
    }

    [Fact]
    public async Task A_missed_monthly_task_makes_one_copy_after_today()
    {
        var rent = await _life.SaveTaskAsync(new TaskEdit { Title = "Pay rent", DueDate = new DateOnly(2026, 10, 1), RepeatUnit = RepeatUnit.Month });
        // Two months late: still one task, on the Today list as overdue.
        Assert.Contains(LifeOsViews.Today(await _life.TasksAsync(), Today, _life.Zone), t => t.Id == rent.Id);
        await _life.SetTaskStateAsync(rent.Id, TaskState.Done);
        var open = (await AllAsync()).Where(t => t.IsOpen).ToList();
        Assert.Equal(new DateOnly(2027, 1, 1), Assert.Single(open).DueDate);
    }

    [Fact]
    public async Task Skip_drops_this_time_and_makes_the_next()
    {
        var t = await _life.SaveTaskAsync(new TaskEdit { Title = "Book club reading", DueDate = Today, RepeatUnit = RepeatUnit.Week });
        await _life.SkipTaskAsync(t.Id);
        var all = await AllAsync();
        Assert.Equal(TaskState.Dropped, all.Single(x => x.Id == t.Id).State);
        Assert.Equal(Today.AddDays(7), all.Single(x => x.Id != t.Id).DueDate);
    }

    [Fact]
    public async Task Dropping_a_slipped_repeat_in_the_review_still_brings_the_next_one()
    {
        var t = await _life.SaveTaskAsync(new TaskEdit { Title = "Clean the bathroom", DueDate = Today.AddDays(-2), RepeatUnit = RepeatUnit.Week });
        await _life.DecideSlippedAsync(t.Id, SlipDecision.Drop);
        Assert.Equal(Today.AddDays(5), Assert.Single(await AllAsync(), x => x.IsOpen).DueDate);
    }

    [Fact]
    public async Task A_repeat_with_no_date_starts_today_and_the_anchor_follows_due_date_changes()
    {
        var t = await _life.SaveTaskAsync(new TaskEdit { Title = "Back up the phone", RepeatUnit = RepeatUnit.Month });
        var saved = (await _life.TaskAsync(t.Id))!;
        Assert.Equal((Today, Today), (saved.DueDate, saved.RepeatAnchor));

        await _life.SaveTaskAsync(TaskEdit.From(saved) with { DueDate = new DateOnly(2026, 12, 31) });
        Assert.Equal(new DateOnly(2026, 12, 31), (await _life.TaskAsync(t.Id))!.RepeatAnchor);

        // Saving again without touching the date keeps the anchor (a Feb 28 copy still knows it's the 31st).
        await using (var db = _db.CreateDbContext())
        {
            var row = await db.LifeTasks.SingleAsync();
            row.DueDate = new DateOnly(2027, 2, 28);
            await db.SaveChangesAsync();
        }
        await _life.SaveTaskAsync(TaskEdit.From((await _life.TaskAsync(t.Id))!) with { Notes = "iCloud" });
        Assert.Equal(new DateOnly(2026, 12, 31), (await _life.TaskAsync(t.Id))!.RepeatAnchor);

        await _life.SaveTaskAsync(TaskEdit.From((await _life.TaskAsync(t.Id))!) with { RepeatUnit = RepeatUnit.None });
        var stopped = (await _life.TaskAsync(t.Id))!;
        Assert.False(stopped.Repeats);
        Assert.Null(stopped.RepeatAnchor);
    }

    [Fact]
    public async Task Routine_blocks_are_added_changed_and_removed()
    {
        var gym = await _life.SaveRoutineAsync(new RoutineBlock { Title = "Gym", Days = RoutineDays.Monday | RoutineDays.Wednesday | RoutineDays.Friday, Start = new(16, 0), End = new(17, 0) });
        await _life.SaveRoutineAsync(new RoutineBlock { Title = "Breakfast", Days = RoutineDays.Every, Start = new(9, 15), End = new(9, 45) });
        Assert.Equal(["Breakfast", "Gym"], (await _life.RoutineAsync()).Select(r => r.Title));

        gym.Days |= RoutineDays.Saturday;
        gym.Title = "Gym and stretch";
        await _life.SaveRoutineAsync(gym);
        var changed = (await _life.RoutineAsync()).Single(r => r.Id == gym.Id);
        Assert.Equal(("Gym and stretch", "Mon, Wed, Fri, Sat"), (changed.Title, changed.Days.Label()));

        await _life.RemoveRoutineAsync(gym.Id);
        Assert.Equal(["Breakfast"], (await _life.RoutineAsync()).Select(r => r.Title));

        await Assert.ThrowsAsync<ArgumentException>(() => _life.SaveRoutineAsync(new RoutineBlock { Title = "No days", Start = new(8, 0), End = new(9, 0) }));
        await Assert.ThrowsAsync<ArgumentException>(() => _life.SaveRoutineAsync(new RoutineBlock { Title = "", Days = RoutineDays.Every, Start = new(8, 0), End = new(9, 0) }));
    }

    [Fact]
    public async Task A_block_in_the_hour_the_clocks_skip_is_saved_an_hour_later()
    {
        var clock = new ZonedClock(new DateTime(2027, 3, 1, 15, 0, 0, DateTimeKind.Utc), TimeZoneInfo.FindSystemTimeZoneById("America/New_York"));
        var life = new LifeOsService(_db, new PlatformSettings(_db, Options.Create(new LifeHubOptions()), clock), clock);
        // US clocks go forward at 2 AM on Mar 14 2027; 2:30 AM doesn't exist that night.
        var block = await life.AddBlockAsync("Night feed", new DateOnly(2027, 3, 14), new TimeOnly(2, 30), new TimeOnly(4, 0), BlockKind.Routine);
        Assert.Equal(new DateTime(2027, 3, 14, 7, 30, 0), block.StartUtc); // 3:30 AM EDT
    }

    private sealed class ZonedClock(DateTime utcNow, TimeZoneInfo zone) : TimeProvider
    {
        public DateTime Now { get; } = utcNow;
        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => zone;
    }
}
