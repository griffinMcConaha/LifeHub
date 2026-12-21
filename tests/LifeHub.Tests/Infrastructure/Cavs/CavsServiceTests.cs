using LifeHub.Core.Cavs;
using LifeHub.Infrastructure.Cavs;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.Cavs;

public sealed class CavsServiceTests : IDisposable
{
    private static readonly TimeZoneInfo Eastern = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
    private readonly TestDb _db = new();
    private readonly Clock _clock = new(new DateTime(2026, 12, 21, 17, 0, 0, DateTimeKind.Utc), Eastern); // noon ET
    private readonly Feed _feed = new();
    private readonly ReminderService _reminders;
    private readonly CavsService _cavs;

    public CavsServiceTests()
    {
        _reminders = new ReminderService(_db, _clock);
        _cavs = new CavsService(_db, _feed, new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock), _reminders, _clock, NullLogger<CavsService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private static ScheduledGame Sched(string id, DateTime utc, string opp = "Knicks") => new(id, utc, false, opp, "NYK", null);

    [Fact]
    public async Task A_sync_adds_games_and_later_moves_them_without_touching_the_owners_choices()
    {
        _feed.Games = [Sched("a", new DateTime(2027, 1, 6, 0, 0, 0, DateTimeKind.Utc)), Sched("b", new DateTime(2027, 1, 10, 0, 0, 0, DateTimeKind.Utc), "Heat")];
        var first = await _cavs.SyncAsync();
        Assert.Equal((true, 2, 0), (first.Ok, first.Added, first.Updated));

        var game = (await _cavs.HubAsync()).Upcoming.SelectMany(m => m.Games).First().Game;
        await _cavs.SetPlanAsync(game.Id, GamePlan.CantMake);
        await _cavs.SetNoteAsync(game.Id, "Work trip");

        _feed.Games = [Sched("a", new DateTime(2027, 1, 7, 0, 30, 0, DateTimeKind.Utc)), Sched("b", new DateTime(2027, 1, 10, 0, 0, 0, DateTimeKind.Utc), "Heat")];
        var second = await _cavs.SyncAsync();
        Assert.Equal((0, 1), (second.Added, second.Updated));

        var moved = (await _cavs.HubAsync()).Upcoming.SelectMany(m => m.Games).Single(v => v.Game.Id == game.Id).Game;
        Assert.Equal(new DateTime(2027, 1, 7, 0, 30, 0), moved.TipOffUtc);
        Assert.True(moved.InPlan);
        Assert.Equal(GamePlan.CantMake, moved.Plan);
        Assert.Equal("Work trip", moved.Note);
    }

    [Fact]
    public async Task A_future_game_that_leaves_the_schedule_is_marked_gone_and_comes_back_if_it_returns()
    {
        _feed.Games = [Sched("a", new DateTime(2027, 1, 6, 0, 0, 0, DateTimeKind.Utc)), Sched("b", new DateTime(2027, 1, 10, 0, 0, 0, DateTimeKind.Utc), "Heat")];
        await _cavs.SyncAsync();
        _feed.Games = [Sched("a", new DateTime(2027, 1, 6, 0, 0, 0, DateTimeKind.Utc))];
        Assert.Equal(1, (await _cavs.SyncAsync()).Gone);
        Assert.Single((await _cavs.HubAsync()).Upcoming.SelectMany(m => m.Games));

        _feed.Games = [Sched("a", new DateTime(2027, 1, 6, 0, 0, 0, DateTimeKind.Utc)), Sched("b", new DateTime(2027, 1, 10, 0, 0, 0, DateTimeKind.Utc), "Heat")];
        await _cavs.SyncAsync();
        Assert.Equal(2, (await _cavs.HubAsync()).Upcoming.SelectMany(m => m.Games).Count());
    }

    [Fact]
    public async Task A_failed_or_empty_read_changes_nothing_and_says_so()
    {
        _feed.Games = [Sched("a", new DateTime(2027, 1, 6, 0, 0, 0, DateTimeKind.Utc))];
        await _cavs.SyncAsync();

        _feed.Fail = true;
        var failed = await _cavs.SyncAsync();
        Assert.False(failed.Ok);
        Assert.Contains("couldn't be read", (await _cavs.LastSyncAsync()).Status, StringComparison.Ordinal);

        _feed.Fail = false;
        _feed.Games = [];
        Assert.False((await _cavs.SyncAsync()).Ok);
        Assert.Single((await _cavs.HubAsync()).Upcoming.SelectMany(m => m.Games));
    }

    [Fact]
    public async Task Remind_me_sets_a_reminder_the_day_before_the_exchange_closes()
    {
        // Tue Jan 5 7 PM ET tip; exchange closes Fri Jan 1 7 PM; reminder Thu Dec 31 at 9 AM.
        _feed.Games = [Sched("a", new DateTime(2027, 1, 6, 0, 0, 0, DateTimeKind.Utc), "Raptors")];
        await _cavs.SyncAsync();
        var game = (await _cavs.HubAsync()).Upcoming.Single().Games.Single().Game;
        await _cavs.SetInPlanAsync(game.Id, true);

        var r = await _cavs.RemindAsync(game.Id);
        Assert.NotNull(r);
        Assert.Equal(new DateOnly(2026, 12, 31), r.Date);
        Assert.Equal(new TimeOnly(9, 0), r.Time);
        Assert.Equal("/cavs", r.Link);
        Assert.Contains("Raptors", r.Title, StringComparison.Ordinal);
        Assert.Single(await _reminders.OpenAsync());
    }

    [Fact]
    public async Task Hand_added_games_join_the_plan_and_only_they_can_be_removed()
    {
        _feed.Games = [Sched("a", new DateTime(2027, 1, 6, 0, 0, 0, DateTimeKind.Utc))];
        await _cavs.SyncAsync();
        var added = await _cavs.AddGameAsync(new DateTime(2027, 2, 1, 19, 0, 0), "Magic");
        Assert.True(added.InPlan);
        Assert.Equal(new DateTime(2027, 2, 2, 0, 0, 0), added.TipOffUtc);

        var synced = (await _cavs.HubAsync()).Upcoming.SelectMany(m => m.Games).Single(v => v.Game.NbaGameId == "a").Game;
        await _cavs.DeleteGameAsync(synced.Id);
        await _cavs.DeleteGameAsync(added.Id);
        Assert.Equal(["a"], (await _cavs.HubAsync()).Upcoming.SelectMany(m => m.Games).Select(v => v.Game.NbaGameId));
    }

    [Fact]
    public async Task Events_are_stored_in_UTC_from_local_times()
    {
        var ev = await _cavs.AddEventAsync(new CavsEventInput("  Chalk Talk ", new DateTime(2026, 12, 28, 17, 45, 0), new DateTime(2026, 12, 28, 19, 0, 0), "Club level", null));
        Assert.Equal("Chalk Talk", ev.Title);
        Assert.Equal(new DateTime(2026, 12, 28, 22, 45, 0), ev.StartsUtc);
        await _cavs.SetEventGoingAsync(ev.Id, false);
        Assert.False((await _cavs.HubAsync()).Events.Single().Event.Going);
    }

    [Fact]
    public async Task The_fake_schedule_gives_the_demo_games_around_today()
    {
        var games = await new FakeNbaSchedule(_clock).CavsHomeGamesAsync(CancellationToken.None);
        Assert.True(games.Count > 30);
        Assert.Contains(games, g => g.TipOffUtc > _clock.GetUtcNow().UtcDateTime);
        Assert.Equal(games.Count, games.Select(g => g.NbaGameId).Distinct().Count());
    }

    [Fact]
    public void The_schedule_is_read_every_12_hours() =>
        Assert.Equal(TimeSpan.FromHours(2), CavsService.DelayUntilNext(new DateTime(2026, 12, 21, 7, 0, 0), new DateTime(2026, 12, 21, 17, 0, 0)));

    private sealed class Feed : INbaSchedule
    {
        public IReadOnlyList<ScheduledGame> Games { get; set; } = [];
        public bool Fail { get; set; }

        public Task<IReadOnlyList<ScheduledGame>> CavsHomeGamesAsync(CancellationToken cancellationToken) =>
            Fail ? throw new HttpRequestException("down") : Task.FromResult(Games);
    }

    private sealed class Clock(DateTime utcNow, TimeZoneInfo zone) : TimeProvider
    {
        public DateTime Now { get; set; } = utcNow;
        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => zone;
    }
}
