using LifeHub.Core.Calendar;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.LifeOs;

public sealed class HomePackServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc));
    private readonly LifeOsService _life;
    private readonly HomeCareService _home;
    public HomePackServiceTests()
    {
        _life = new(_db, new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock), _clock);
        _home = new(_db, _life);
    }
    public void Dispose() => _db.Dispose();
    private HomePackSelection Selection(string key) => new(key, HomeTaskPacks.Find(key).Draft(_life.Today), []);

    [Fact]
    public async Task Adds_only_selected_work_and_repeated_imports_do_not_revive_renamed_stopped_series()
    {
        Assert.Equal(1, (await _home.AddPackAsync([Selection("counter")])).Added);
        var original = Assert.Single(await _home.TasksAsync());
        await _life.SaveTaskAsync(TaskEdit.From(original) with { Title = "My counter reset" });
        _clock.Now = _clock.Now.AddMonths(3);
        await _life.SetTaskStateAsync(original.Id, TaskState.Done);
        var pending = Assert.Single(await _home.TasksAsync(), t => t.IsOpen);
        Assert.True(pending.DueDate > _life.Today); // missed days never make a backlog
        await _life.DeleteTaskAsync(original.Id);
        await _life.StopRepeatingTaskAsync(pending.Id);
        var result = await _home.AddPackAsync([Selection("counter")]);
        Assert.Equal(0, result.Added); Assert.Equal(1, result.AlreadyAdded);
        Assert.False(Assert.Single(await _home.TasksAsync()).IsOpen);
    }

    [Fact]
    public async Task Duplicate_clicks_are_serialized_and_add_exactly_one_task()
    {
        var results = await Task.WhenAll(_home.AddPackAsync([Selection("org-pantry")]), _home.AddPackAsync([Selection("org-pantry")]));
        Assert.Equal(1, results.Sum(r => r.Added)); Assert.Single(await _home.TasksAsync());
    }

    [Fact]
    public async Task One_invalid_selection_prevents_the_whole_batch()
    {
        var invalid = Selection("bath") with { Edit = Selection("bath").Edit with { Title = "" } };
        await Assert.ThrowsAsync<ArgumentException>(() => _home.AddPackAsync([Selection("counter"), invalid]));
        Assert.Empty(await _home.TasksAsync());
    }

    [Fact]
    public async Task A_new_calendar_conflict_requires_review_and_never_modifies_the_calendar()
    {
        var selection = Selection("bath");
        Assert.Empty((await _home.PackContextAsync()).Events);
        await CalendarAsync("Clean bathroom");
        var result = await _home.AddPackAsync([Selection("counter"), selection]);
        Assert.True(result.NeedsReview); Assert.Empty(await _home.TasksAsync());
        var context = result.ReviewContext!;
        var matches = HomeTaskPacks.Matches(HomeTaskPacks.Find("bath"), selection.Edit, context);
        Assert.Single(matches);
        result = await _home.AddPackAsync([selection with { AcknowledgedMatches = matches.Select(m => m.Key).ToList() }]);
        Assert.Equal(1, result.Added);
        await using var db = _db.CreateDbContext();
        Assert.Equal("Clean bathroom", (await db.LinkedEvents.SingleAsync()).Title);
        Assert.Equal("encrypted-placeholder", (await db.LinkedCalendars.SingleAsync()).ProtectedUrl);
    }

    [Fact]
    public async Task Changed_occurrences_invalidate_an_old_overlap_acknowledgement()
    {
        await CalendarAsync("Clean bathroom");
        var selection = Selection("bath");
        var context = await _home.PackContextAsync();
        var old = HomeTaskPacks.Matches(HomeTaskPacks.Find("bath"), selection.Edit, context).Select(m => m.Key).ToList();
        await using (var db = _db.CreateDbContext())
        {
            var source = await db.LinkedEvents.SingleAsync();
            source.StartDate = source.StartDate.AddDays(7); source.EndDate = source.EndDate.AddDays(7);
            await db.SaveChangesAsync();
        }
        var result = await _home.AddPackAsync([selection with { AcknowledgedMatches = old }]);
        Assert.True(result.NeedsReview); Assert.Empty(await _home.TasksAsync());
    }

    [Fact]
    public async Task Monthly_schedule_retains_its_anchor_after_a_short_month()
    {
        var selection = Selection("org-supplies");
        await _home.AddPackAsync([selection with { Edit = selection.Edit with { DueDate = new DateOnly(2027, 1, 31) } }]);
        var first = Assert.Single(await _home.TasksAsync());
        _clock.Now = new(2027, 1, 31, 12, 0, 0, DateTimeKind.Utc);
        await _life.SetTaskStateAsync(first.Id, TaskState.Done);
        var february = Assert.Single(await _home.TasksAsync(), t => t.IsOpen);
        Assert.Equal(new DateOnly(2027, 2, 28), february.DueDate);
        _clock.Now = new(2027, 2, 28, 12, 0, 0, DateTimeKind.Utc);
        await _life.SetTaskStateAsync(february.Id, TaskState.Done);
        Assert.Equal(new DateOnly(2027, 3, 31), Assert.Single(await _home.TasksAsync(), t => t.IsOpen).DueDate);
    }

    [Fact]
    public async Task Calendar_coverage_excludes_out_of_window_events_and_reports_stale_readings()
    {
        await CalendarAsync("Far future chore", _life.Today.AddDays(121));
        await using (var db = _db.CreateDbContext()) { (await db.LinkedCalendars.SingleAsync()).ReadAt = _clock.Now.AddDays(-2); await db.SaveChangesAsync(); }
        var context = await _home.PackContextAsync();
        Assert.Empty(context.Events); Assert.True(Assert.Single(context.Calendars).NeedsRefresh);
    }

    private async Task CalendarAsync(string title, DateOnly? date = null)
    {
        var day = date ?? _life.Today;
        await using var db = _db.CreateDbContext();
        db.LinkedCalendars.Add(new LinkedCalendar { Name = "Existing upkeep", Host = "calendar.example", ProtectedUrl = "encrypted-placeholder",
            CreatedAt = _clock.Now, ReadAt = _clock.Now,
            Events = [new LinkedEvent { Uid = "fixture-event", Title = title, StartDate = day, EndDate = day.AddDays(1),
                StartUtc = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), EndUtc = day.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), AllDay = true }] });
        await db.SaveChangesAsync();
    }
}
