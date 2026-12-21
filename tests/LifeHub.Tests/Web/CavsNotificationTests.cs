using LifeHub.Core.Cavs;
using LifeHub.Web.Cavs;

namespace LifeHub.Tests.Web;

public class CavsNotificationTests
{
    private static GameView View(int id, GamePlan plan, ExchangeState state, int closesInDays) =>
        new(new CavsGame { Id = id, Opponent = "Team" + id, InPlan = true, Plan = plan },
            new DateTime(2027, 1, 10, 19, 0, 0), new DateTime(2027, 1, 1, 19, 0, 0).AddDays(closesInDays), state);

    [Fact]
    public void Only_games_closing_this_week_ring_the_bell_with_the_right_ask()
    {
        var list = CavsNotificationSource.Build(
        [
            View(1, GamePlan.CantMake, ExchangeState.ClosingSoon, 2),
            View(2, GamePlan.NotSure, ExchangeState.ClosingSoon, 1),
            View(3, GamePlan.NotSure, ExchangeState.Open, 20),
            View(4, GamePlan.CantMake, ExchangeState.Closed, -1),
        ]);
        Assert.Equal(["Going to Cavs vs Team2?", "Swap Cavs vs Team1 on the ticket exchange"], list.Select(n => n.Title));
        Assert.All(list, n => Assert.Equal("/cavs", n.Href));
        Assert.Contains("can't make it", list[1].Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Past_three_games_the_rest_fold_into_one_line()
    {
        var list = CavsNotificationSource.Build([.. Enumerable.Range(1, 5).Select(i => View(i, GamePlan.NotSure, ExchangeState.ClosingSoon, i))]);
        Assert.Equal(4, list.Count);
        Assert.Equal("2 more Cavs games to decide", list[^1].Title);
    }
}
