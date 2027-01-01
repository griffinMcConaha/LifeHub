using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.LifeOs;

public sealed class TaskRoutinesServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc));
    private readonly LifeOsService _life;
    private readonly HomeCareService _home;
    private readonly TaskRoutinesService _routines;
    private readonly PlatformSettings _settings;
    public TaskRoutinesServiceTests()
    {
        _settings = new(_db, Options.Create(new LifeHubOptions()), _clock);
        _life = new(_db, _settings, _clock); _home = new(_db, _life); _routines = new(_db, _life, _home);
    }
    public void Dispose() => _db.Dispose();
    private RoutineSelection Selection(string key) => new(key, TaskRoutines.Find(key).Draft(_life.Today), []);

    [Fact]
    public async Task Preview_creates_nothing_and_selected_routines_are_filed_with_future_dates_and_activity_links()
    {
        await _routines.PreviewAsync(); Assert.Empty(await _life.TasksAsync());
        var result = await _routines.AddAsync([Selection("admin-bills"), Selection("health-meals")]);
        Assert.Equal(2, result.Added);
        var tasks = await _life.TasksAsync(); Assert.Equal(2, tasks.Count);
        Assert.All(tasks, t => { Assert.Equal(TaskState.Next, t.State); Assert.True(t.DueDate > _life.Today); Assert.NotNull(t.Link); Assert.Null(t.PlannedFor); });
        Assert.Contains(tasks, t => t.Area == "Money"); Assert.Contains(tasks, t => t.Area == "Health");
    }
    [Fact]
    public async Task Repeated_setup_preserves_renamed_and_stopped_series_and_completed_markers()
    {
        await _routines.AddAsync([Selection("admin-bills")]);
        var original = Assert.Single(await _life.TasksAsync());
        await _life.SaveTaskAsync(TaskEdit.From(original) with { Title = "My billing check" });
        await _life.SetTaskStateAsync(original.Id, TaskState.Done);
        var next = Assert.Single(await _life.TasksAsync(), t => t.Id != original.Id);
        Assert.Equal(original.ImportKey, next.ImportKey);
        await _life.DeleteTaskAsync(next.Id);
        Assert.Equal(1, (await _routines.AddAsync([Selection("admin-bills")])).AlreadyAdded);
        await _life.StopRepeatingTaskAsync(original.Id);
        Assert.Equal(0, (await _routines.AddAsync([Selection("admin-bills")])).Added);
        Assert.NotNull((await _life.TaskAsync(original.Id))!.RepeatStoppedAt);
    }
    [Fact]
    public async Task Home_pack_and_routine_setup_share_the_same_identity()
    {
        await _home.AddPackAsync([new("org-closet", HomeTaskPacks.Find("org-closet").Draft(_life.Today), [])]);
        Assert.Equal(1, (await _routines.AddAsync([Selection("org-closet")])).AlreadyAdded);
        await _routines.AddAsync([Selection("org-pantry")]);
        Assert.Equal(1, (await _home.AddPackAsync([new("org-pantry", HomeTaskPacks.Find("org-pantry").Draft(_life.Today), [])])).AlreadyAdded);
    }
    [Fact]
    public async Task An_existing_study_schedule_and_habit_need_review_before_any_batch_is_created()
    {
        await _settings.SetAsync(StudySessionPlanner.PrefsKey, "{\"enabled\":true}");
        await using (var db = _db.CreateDbContext()) { db.Habits.Add(new() { Name = "Study", TargetPerWeek = 2 }); await db.SaveChangesAsync(); }
        var selection = Selection("learn-practice");
        var result = await _routines.AddAsync([Selection("admin-bills"), selection]);
        Assert.NotNull(result.Review); Assert.Empty(await _life.TasksAsync());
        var matches = TaskRoutines.Matches(TaskRoutines.Find(selection.Key), selection.Edit, result.Review);
        Assert.Equal(2, matches.Count);
        result = await _routines.AddAsync([selection with { AcknowledgedMatches = matches.Select(m => m.Key).ToList() }]);
        Assert.Equal(1, result.Added);
        Assert.Equal("{\"enabled\":true}", await _settings.GetAsync(StudySessionPlanner.PrefsKey));
    }
    [Fact]
    public async Task Newly_added_internal_schedule_blocks_invalidate_a_preview_without_modifying_the_schedule()
    {
        var selection = Selection("admin-bills");
        Assert.Empty((await _routines.PreviewAsync()).Existing.Events);
        await using (var db = _db.CreateDbContext()) { db.ScheduleBlocks.Add(new() { Title = selection.Edit.Title, StartUtc = _clock.Now.AddDays(3), EndUtc = _clock.Now.AddDays(3).AddMinutes(15) }); await db.SaveChangesAsync(); }
        var result = await _routines.AddAsync([Selection("health-meals"), selection]);
        Assert.NotNull(result.Review); Assert.Empty(await _life.TasksAsync());
        Assert.Contains(result.Review.Existing.Events, e => e.Calendar == "LifeOS schedule");
        await using var after = _db.CreateDbContext(); Assert.Single(after.ScheduleBlocks);
    }
    [Fact]
    public async Task An_invalid_selection_rolls_back_the_batch_and_concurrent_setups_add_one_series()
    {
        var invalid = Selection("health-meals") with { Edit = Selection("health-meals").Edit with { Title = "" } };
        await Assert.ThrowsAsync<ArgumentException>(() => _routines.AddAsync([Selection("admin-bills"), invalid]));
        Assert.Empty(await _life.TasksAsync());
        var results = await Task.WhenAll(_routines.AddAsync([Selection("admin-bills")]), _routines.AddAsync([Selection("admin-bills")]));
        Assert.Equal(1, results.Sum(r => r.Added)); Assert.Single(await _life.TasksAsync());
    }
}
