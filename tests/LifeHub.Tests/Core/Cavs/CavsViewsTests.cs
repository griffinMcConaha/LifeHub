using LifeHub.Core.Cavs;

namespace LifeHub.Tests.Core.Cavs;

public class CavsViewsTests
{
    private static readonly TimeZoneInfo Eastern = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    private static DateTime Utc(int y, int m, int d, int h, int min = 0) =>
        TimeZoneInfo.ConvertTimeToUtc(new DateTime(y, m, d, h, min, 0), Eastern);

    private static CavsGame Game(int id, DateTime tipUtc, bool inPlan = true, GamePlan plan = GamePlan.NotSure, string opp = "Knicks") =>
        new() { Id = id, NbaGameId = "g" + id, TipOffUtc = tipUtc, Opponent = opp, InPlan = inPlan, Plan = plan };

    [Theory]
    [InlineData("2026-12-21T19:00", "2026-12-17T19:00")] // Monday game closes the Thursday before
    [InlineData("2026-12-24T19:00", "2026-12-22T19:00")] // Thursday closes Tuesday
    [InlineData("2026-12-27T18:00", "2026-12-24T00:00")] // Sunday 6 PM: weekend hours don't count, so Thursday midnight
    [InlineData("2026-12-26T20:00", "2026-12-24T00:00")] // Saturday likewise
    public void The_exchange_closes_48_weekday_hours_before_tip_off(string tip, string closes) =>
        Assert.Equal(DateTime.Parse(closes, System.Globalization.CultureInfo.InvariantCulture),
            CavsViews.ExchangeCloses(DateTime.Parse(tip, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void Plan_games_still_open_are_to_decide_soonest_closing_first()
    {
        var now = Utc(2026, 12, 21, 12);
        var games = new[]
        {
            Game(1, Utc(2027, 1, 20, 19)),                          // closes in weeks
            Game(2, Utc(2026, 12, 29, 19), plan: GamePlan.CantMake), // closes Dec 25, within a week
            Game(3, Utc(2026, 12, 28, 19), plan: GamePlan.Going),    // settled
            Game(4, Utc(2026, 12, 30, 19), inPlan: false),           // not his
            Game(5, Utc(2026, 12, 22, 19)),                          // exchange closed Dec 18
        };
        var hub = CavsViews.Build(games, [], now, Eastern);
        Assert.Equal([2, 1, 5], hub.ToDecide.Select(v => v.Game.Id));
        Assert.Equal(ExchangeState.ClosingSoon, hub.ToDecide[0].Exchange);
        Assert.Equal(ExchangeState.Open, hub.ToDecide[1].Exchange);
        Assert.Equal(ExchangeState.Closed, hub.ToDecide[2].Exchange);
    }

    [Fact]
    public void Tonights_game_stays_until_three_hours_after_tip_off_and_leads_the_page()
    {
        var tip = Utc(2026, 12, 21, 19);
        var games = new[] { Game(1, tip, plan: GamePlan.Going), Game(2, Utc(2026, 12, 29, 19)) };
        Assert.Equal(1, CavsViews.Build(games, [], tip.AddHours(2), Eastern).NextPlanGame!.Game.Id);
        Assert.Equal(2, CavsViews.Build(games, [], tip.AddHours(4), Eastern).NextPlanGame!.Game.Id);
    }

    [Fact]
    public void A_swapped_game_isnt_the_next_game_and_a_gone_game_isnt_shown()
    {
        var games = new[]
        {
            Game(1, Utc(2026, 12, 23, 19), plan: GamePlan.Swapped),
            new CavsGame { Id = 2, TipOffUtc = Utc(2026, 12, 24, 19), Opponent = "Heat", InPlan = true, GoneFromScheduleAt = Utc(2026, 12, 20, 0) },
            Game(3, Utc(2026, 12, 26, 19)),
        };
        var hub = CavsViews.Build(games, [], Utc(2026, 12, 21, 12), Eastern);
        Assert.Equal(3, hub.NextPlanGame!.Game.Id);
        Assert.DoesNotContain(hub.Upcoming.SelectMany(m => m.Games), v => v.Game.Id == 2);
    }

    [Fact]
    public void The_season_counts_each_choice_and_games_group_by_month()
    {
        var now = Utc(2026, 12, 21, 12);
        var games = new[]
        {
            Game(1, Utc(2026, 11, 2, 19), plan: GamePlan.Going),
            Game(2, Utc(2026, 12, 28, 19), plan: GamePlan.Swapped),
            Game(3, Utc(2027, 1, 9, 19), plan: GamePlan.CantMake),
            Game(4, Utc(2027, 1, 20, 19)),
            Game(5, Utc(2027, 1, 22, 19), inPlan: false),
        };
        var hub = CavsViews.Build(games, [], now, Eastern);
        Assert.Equal(new CavsSeason(4, 1, 1, 0, 2, 3), hub.Season);
        Assert.Equal(["December 2026", "January 2027"], hub.Upcoming.Select(m => m.Title));
        Assert.True(hub.HasPlan);
    }

    [Fact]
    public void Events_show_until_they_end_in_local_time()
    {
        var ev = new CavsEvent { Id = 1, Title = "Chalk Talk", StartsUtc = Utc(2026, 12, 21, 17, 45), EndsUtc = Utc(2026, 12, 21, 19) };
        var during = CavsViews.Build([], [ev], Utc(2026, 12, 21, 18), Eastern);
        Assert.Equal(new DateTime(2026, 12, 21, 17, 45, 0), during.Events.Single().StartsLocal);
        Assert.Empty(CavsViews.Build([], [ev], Utc(2026, 12, 21, 19, 30), Eastern).Events);
    }

    [Fact]
    public void Words_for_a_game()
    {
        var g = Game(1, Utc(2026, 12, 21, 19));
        Assert.Equal("Cavs vs Knicks", CavsViews.Matchup(g));
        Assert.Equal("Mon Dec 21 at 7:00 PM", CavsViews.When(new DateTime(2026, 12, 21, 19, 0, 0), false));
        Assert.Equal("Sat Jan 16, time to be set", CavsViews.When(new DateTime(2027, 1, 16, 19, 0, 0), true));
        Assert.Equal("Can't make it", CavsViews.PlanLabel(GamePlan.CantMake));
        Assert.Equal("the end of Wed Dec 23", CavsViews.Closes(new DateTime(2026, 12, 24, 0, 0, 0)));
        Assert.Equal("Thu Dec 17 at 7:00 PM", CavsViews.Closes(new DateTime(2026, 12, 17, 19, 0, 0)));
    }
}
