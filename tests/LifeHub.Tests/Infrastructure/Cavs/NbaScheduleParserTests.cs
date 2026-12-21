using LifeHub.Infrastructure.Cavs;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Infrastructure.Cavs;

public class NbaScheduleParserTests
{
    private static readonly IReadOnlyList<LifeHub.Core.Cavs.ScheduledGame> Games = NbaScheduleParser.CavsHomeGames(StubHttp.Fixture("nba-schedule.json"));

    [Fact]
    public void Only_home_games_at_Rocket_Arena_are_kept_once_each() =>
        Assert.Equal(["0012600004", "0022600441", "0022600530", "0022600610"], Games.Select(g => g.NbaGameId));

    [Fact]
    public void A_game_carries_its_opponent_tip_off_and_label()
    {
        var knicks = Games.Single(g => g.Opponent == "Knicks");
        Assert.Equal(new DateTime(2026, 12, 22, 0, 0, 0, DateTimeKind.Utc), knicks.TipOffUtc);
        Assert.Equal("NYK", knicks.OpponentCode);
        Assert.Null(knicks.Label);
        Assert.False(knicks.TimeTbd);
        Assert.Equal("Preseason", Games.Single(g => g.Opponent == "Celtics").Label);
        Assert.Equal("Emirates NBA Cup", Games.Single(g => g.Opponent == "Raptors").Label);
    }

    [Fact]
    public void A_game_with_no_time_yet_sits_at_7_PM_Eastern_on_its_date()
    {
        var nuggets = Games.Single(g => g.Opponent == "Nuggets");
        Assert.True(nuggets.TimeTbd);
        Assert.Equal(new DateTime(2027, 1, 17, 0, 0, 0, DateTimeKind.Utc), nuggets.TipOffUtc); // 7 PM EST on Jan 16
    }

    [Fact]
    public void A_schedule_without_game_dates_is_refused() =>
        Assert.Throws<FormatException>(() => NbaScheduleParser.CavsHomeGames("""{"meta":{}}"""));

    [Fact]
    public async Task The_client_reads_the_schedule_address_it_is_given()
    {
        var stub = new StubHttp().Json("scheduleLeagueV2", "nba-schedule.json");
        var client = new NbaScheduleClient(new OneClient(stub), Microsoft.Extensions.Options.Options.Create(new CavsOptions()));
        var games = await client.CavsHomeGamesAsync(CancellationToken.None);
        Assert.Equal(4, games.Count);
        Assert.Equal("cdn.nba.com", stub.Requests.Single().RequestUri!.Host);
    }

    private sealed class OneClient(StubHttp stub) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(stub, disposeHandler: false);
    }
}
