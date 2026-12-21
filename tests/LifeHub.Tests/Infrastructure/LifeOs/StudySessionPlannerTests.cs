using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Calendar;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.Insights.Delivery;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.LifeOs;

public sealed class StudySessionPlannerTests : IDisposable
{
    private readonly TestDb _db = new();
    // Monday 21 December 2026, 3 PM.
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 21, 15, 0, 0, DateTimeKind.Utc));
    private readonly LifeOsService _life;
    private readonly LearningService _learn;
    private readonly StudySessionPlanner _planner;

    private static readonly IReadOnlyList<SkillLesson> ShortTrack =
    [
        new("one", "Area A", "Lesson one", "S1", "T1", [new("Front one", "Back one")]),
        new("two", "Area A", "Lesson two", "S2", "T2", [new("Front two", "Back two")]),
    ];

    public StudySessionPlannerTests()
    {
        var settings = new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock);
        _life = new LifeOsService(_db, settings, _clock);
        _learn = new LearningService(_db, _clock) { Track = ShortTrack };
        var feed = new CalendarFeedService(_life, new ReminderService(_db, _clock), new FinanceStore(new SampleFinanceSource(_clock), new FinanceOptions(), _clock), _clock);
        var google = new GoogleCalendarWriter(feed, Options.Create(new GoogleCalendarOptions()), Options.Create(new ReminderDeliveryOptions()), _clock, NullLogger<GoogleCalendarWriter>.Instance);
        _planner = new StudySessionPlanner(_db, _life, _learn, settings, google, _clock);
    }

    public void Dispose() => _db.Dispose();

    private Task<StudySessionPrefs> TurnOnAsync(RoutineDays days) =>
        _planner.SaveAsync(new StudySessionPrefs { Enabled = true, Days = days, Start = new TimeOnly(19, 0), Minutes = 30 });

    private List<ScheduleBlock> Blocks()
    {
        using var db = _db.CreateDbContext();
        return [.. db.ScheduleBlocks.AsNoTracking().OrderBy(b => b.StartUtc)];
    }

    [Fact]
    public async Task Does_nothing_until_turned_on()
    {
        Assert.Equal(0, await _planner.RunAsync());
        Assert.Empty(Blocks());
        Assert.False((await _planner.PrefsAsync()).Enabled);
    }

    [Fact]
    public async Task Turning_on_places_the_week_and_names_today_for_its_lesson()
    {
        await TurnOnAsync(RoutineDays.Monday | RoutineDays.Thursday);

        var blocks = Blocks();
        Assert.Equal(["study:2026-12-21", "study:2026-12-24"], blocks.Select(b => b.ImportKey));
        Assert.Equal(["Study: Lesson one", StudySessions.PlainTitle], blocks.Select(b => b.Title));
        Assert.All(blocks, b => Assert.Equal((BlockKind.DeepWork, "Learning", TimeSpan.FromMinutes(30)), (b.Kind, b.Area, b.EndUtc - b.StartUtc)));
        Assert.Equal(2, (await _planner.UpcomingAsync()).Count);
        // Running again changes nothing.
        Assert.Equal(0, await _planner.RunAsync());
    }

    [Fact]
    public async Task A_deleted_session_is_not_put_back()
    {
        await TurnOnAsync(RoutineDays.Monday);
        var block = Assert.Single(Blocks());
        await _life.RemoveBlockAsync(block.Id);

        Assert.Equal(0, await _planner.RunAsync());
        Assert.Empty(Blocks());
    }

    [Fact]
    public async Task Moves_around_what_is_already_on_the_day()
    {
        await _life.AddBlockAsync("Gym", _life.Today, new TimeOnly(18, 30), new TimeOnly(19, 40), BlockKind.Routine);
        await TurnOnAsync(RoutineDays.Monday);

        var study = Assert.Single(Blocks(), b => b.ImportKey is not null);
        Assert.Equal(new DateTime(2026, 12, 21, 19, 40, 0), TimeZoneInfo.ConvertTimeFromUtc(study.StartUtc, _life.Zone));
    }

    [Fact]
    public async Task Today_follows_the_lesson_but_leaves_a_title_you_changed()
    {
        await TurnOnAsync(RoutineDays.Monday);
        var today = await _learn.TodayAsync();
        await _learn.LearnedAsync(today.Current!.Id, 20, "I explained lesson one in my own words.");

        Assert.Equal(1, await _planner.RunAsync());
        Assert.Equal("Study: Lesson two", Assert.Single(Blocks()).Title);

        await using (var db = _db.CreateDbContext())
        {
            var b = db.ScheduleBlocks.Single();
            b.Title = "Revise with Sam";
            await db.SaveChangesAsync();
        }
        Assert.Equal(0, await _planner.RunAsync());
        Assert.Equal("Revise with Sam", Assert.Single(Blocks()).Title);
    }

    [Fact]
    public async Task Changing_the_time_moves_upcoming_sessions_and_turning_off_removes_them()
    {
        await TurnOnAsync(RoutineDays.Monday | RoutineDays.Tuesday);
        await _life.AddBlockAsync("Dinner", _life.Today, new TimeOnly(20, 0), new TimeOnly(21, 0), BlockKind.Event);

        await _planner.SaveAsync(new StudySessionPrefs { Enabled = true, Days = RoutineDays.Tuesday, Start = new TimeOnly(18, 0), Minutes = 45 });
        var study = Assert.Single(Blocks(), b => b.ImportKey is not null);
        Assert.Equal(("study:2026-12-22", new DateTime(2026, 12, 22, 18, 0, 0)), (study.ImportKey, TimeZoneInfo.ConvertTimeFromUtc(study.StartUtc, _life.Zone)));

        Assert.Equal(1, await _planner.TurnOffAsync());
        Assert.Equal(["Dinner"], Blocks().Select(b => b.Title));
        Assert.False((await _planner.PrefsAsync()).Enabled);
        Assert.Empty(await _planner.UpcomingAsync());
    }
}
