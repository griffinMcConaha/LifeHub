using LifeHub.Core.Calendar;
using LifeHub.Core.Cavs;
using LifeHub.Core.Closet;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Calendar;
using LifeHub.Infrastructure.Cavs;
using LifeHub.Infrastructure.Closet;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.Closet;

public sealed class OutfitPlannerTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 12, 22); // a Tuesday

    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc));
    private readonly LifeOsService _life;
    private readonly OutfitPlanner _planner;

    private sealed class NoSchedule : INbaSchedule
    {
        public Task<IReadOnlyList<ScheduledGame>> CavsHomeGamesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<ScheduledGame>>([]);
    }

    private sealed class NoHttp : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("Nothing here goes online.");
    }

    public OutfitPlannerTests()
    {
        var options = Options.Create(new LifeHubOptions());
        var settings = new PlatformSettings(_db, options, _clock);
        _life = new LifeOsService(_db, settings, _clock);
        var insights = new InsightService(_db, _life, new FinanceStore(new SampleFinanceSource(_clock), new FinanceOptions(), _clock), new LibraryQueries(_db), options, _clock);
        var cavs = new CavsService(_db, new NoSchedule(), settings, new ReminderService(_db, _clock), _clock, NullLogger<CavsService>.Instance);
        var calendars = new LinkedCalendarService(_db, new NoHttp(), new EphemeralDataProtectionProvider(), options, _clock, NullLogger<LinkedCalendarService>.Instance);
        _planner = new OutfitPlanner(_db, _life, calendars, cavs, insights);
    }

    public void Dispose() => _db.Dispose();

    private async Task<int[]> PiecesAsync(int count, ClothingKind kind = ClothingKind.Tee)
    {
        await using var db = _db.CreateDbContext();
        var items = Enumerable.Range(0, count).Select(_ => new ClothingItem { Kind = kind, Checked = true }).ToList();
        db.ClothingItems.AddRange(items);
        await db.SaveChangesAsync();
        return [.. items.Select(i => i.Id)];
    }

    private async Task<IReadOnlyList<ClothingItem>> AllAsync()
    {
        await using var db = _db.CreateDbContext();
        return await db.ClothingItems.AsNoTracking().ToListAsync();
    }

    [Fact]
    public async Task Wearing_something_else_replaces_the_days_outfit()
    {
        var ids = await PiecesAsync(3);
        await _planner.WearAsync([ids[0], ids[1]], Day);
        await _planner.WearAsync([ids[1], ids[2], 9999], Day);
        Assert.Equal([ids[1], ids[2]], (await _planner.WornOnAsync(Day)).Order());
        await _planner.WearAsync([], Day);
        Assert.Empty(await _planner.WornOnAsync(Day));
    }

    [Fact]
    public async Task Last_worn_counts_only_the_days_before()
    {
        var ids = await PiecesAsync(2);
        await _planner.WearAsync([ids[0]], Day.AddDays(-9));
        await _planner.WearAsync([ids[0]], Day.AddDays(-2));
        await _planner.WearAsync([ids[1]], Day);
        var last = await _planner.LastWornAsync(Day);
        Assert.Equal((ids[0], Day.AddDays(-2)), (Assert.Single(last).Key, Assert.Single(last).Value));
    }

    [Fact]
    public async Task Deleting_a_piece_takes_its_wears_along()
    {
        var ids = await PiecesAsync(1);
        await _planner.WearAsync(ids, Day);
        await using var db = _db.CreateDbContext();
        db.ClothingItems.Remove(await db.ClothingItems.SingleAsync());
        await db.SaveChangesAsync();
        Assert.Empty(await _planner.WornOnAsync(Day));
    }

    [Fact]
    public async Task The_day_comes_from_the_schedule_the_routine_the_calendars_and_the_cavs_plan()
    {
        Assert.Equal(new DayToDress(Occasion.Everyday, null, false), await _planner.DayAsync(Day));

        await _life.SaveRoutineAsync(new RoutineBlock { Title = "Lab time", Area = "Work", Days = RoutineDays.Tuesday, Start = new(13, 0), End = new(15, 0) });
        Assert.Equal(new DayToDress(Occasion.Work, "Lab time, 1:00 PM", false), await _planner.DayAsync(Day));
        Assert.Equal(Occasion.Everyday, (await _planner.DayAsync(Day.AddDays(1))).Occasion);

        await _life.AddBlockAsync("Work", Day, new(8, 30), new(12, 0), BlockKind.Event);
        Assert.Equal("Work, 8:30 AM", (await _planner.DayAsync(Day)).Because);

        await using var db = _db.CreateDbContext();
        var calendar = new LinkedCalendar { Name = "Family", Host = "example.test", ProtectedUrl = "x", CreatedAt = _clock.Now };
        db.Add(new LinkedEvent { Calendar = calendar, Uid = "a", Title = "Cousin's wedding", AllDay = true, StartDate = Day, EndDate = Day.AddDays(1), StartUtc = Day.ToDateTime(default, DateTimeKind.Utc), EndUtc = Day.AddDays(1).ToDateTime(default, DateTimeKind.Utc) });
        db.CavsGames.Add(new CavsGame { Opponent = "Knicks", InPlan = true, Plan = GamePlan.Going, TipOffUtc = Day.ToDateTime(new(19, 0), DateTimeKind.Utc) });
        db.CavsGames.Add(new CavsGame { Opponent = "Bulls", InPlan = true, Plan = GamePlan.PassedOn, TipOffUtc = Day.AddDays(1).ToDateTime(new(19, 0), DateTimeKind.Utc) });
        await db.SaveChangesAsync();
        Assert.Equal(new DayToDress(Occasion.DressedUp, "Cousin's wedding, all day", true), await _planner.DayAsync(Day));
        Assert.False((await _planner.DayAsync(Day.AddDays(1))).CavsGame);
    }

    [Fact]
    public async Task Gaps_become_tasks_or_go_away_and_only_gaps_come_back()
    {
        await PiecesAsync(ClosetGaps.MinPieces);
        await using (var db = _db.CreateDbContext())
        {
            db.DismissedInsights.Add(new() { Key = "something-else", DismissedAt = _clock.Now });
            await db.SaveChangesAsync();
        }
        var closet = await AllAsync();
        var (gaps, _) = await _planner.GapsAsync(closet);
        var before = gaps.Count;

        await _planner.AddTaskAsync(gaps[0]);
        await _planner.PutAwayAsync(gaps[1]);
        (gaps, var away) = await _planner.GapsAsync(closet);
        Assert.Equal((before - 2, 2), (gaps.Count, away));
        await using (var db = _db.CreateDbContext()) Assert.StartsWith("Decide whether to get", (await db.LifeTasks.SingleAsync()).Title, StringComparison.Ordinal);

        await _planner.BringBackAsync(closet);
        (gaps, away) = await _planner.GapsAsync(closet);
        Assert.Equal((before, 0), (gaps.Count, away));
        await using (var db = _db.CreateDbContext()) Assert.Equal("something-else", (await db.DismissedInsights.SingleAsync()).Key);
    }
}
