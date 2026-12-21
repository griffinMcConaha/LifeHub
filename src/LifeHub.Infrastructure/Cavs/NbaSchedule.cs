using LifeHub.Core.Cavs;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Cavs;

/// <summary>Where the Cavs' home schedule comes from.</summary>
public interface INbaSchedule
{
    Task<IReadOnlyList<ScheduledGame>> CavsHomeGamesAsync(CancellationToken cancellationToken);
}

public sealed class CavsOptions
{
    public const string SectionName = "Cavs";

    /// <summary>The NBA's public season schedule. No key or sign-in.</summary>
    public string ScheduleUrl { get; set; } = "https://cdn.nba.com/static/json/staticData/scheduleLeagueV2.json";

    /// <summary>Where the "Open the ticket exchange" button goes. The exchange is under Offers once signed in.</summary>
    public string ExchangeUrl { get; set; } = "https://seatgeek.com";
}

/// <summary>Reads the public schedule over HTTPS.</summary>
public sealed class NbaScheduleClient(IHttpClientFactory http, IOptions<CavsOptions> options) : INbaSchedule
{
    public const string ClientName = "nba-schedule";

    public async Task<IReadOnlyList<ScheduledGame>> CavsHomeGamesAsync(CancellationToken cancellationToken)
    {
        using var client = http.CreateClient(ClientName);
        using var response = await client.GetAsync(new Uri(options.Value.ScheduleUrl), cancellationToken);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        return NbaScheduleParser.CavsHomeGames(json);
    }
}

/// <summary>
/// An offline season for development, the tests' defaults and the public demo: a made-up home game every few
/// days from two weeks ago to four months on, against real team names, so the page always has games to show.
/// </summary>
public sealed class FakeNbaSchedule(TimeProvider clock) : INbaSchedule
{
    private static readonly (string Name, string Code)[] Teams =
    [
        ("Knicks", "NYK"), ("Celtics", "BOS"), ("Bucks", "MIL"), ("Pacers", "IND"), ("Magic", "ORL"),
        ("Raptors", "TOR"), ("Nuggets", "DEN"), ("Warriors", "GSW"), ("Heat", "MIA"), ("Bulls", "CHI"),
        ("Pistons", "DET"), ("Hawks", "ATL"), ("76ers", "PHI"), ("Nets", "BKN"), ("Thunder", "OKC"),
    ];

    public Task<IReadOnlyList<ScheduledGame>> CavsHomeGamesAsync(CancellationToken cancellationToken)
    {
        var zone = clock.LocalTimeZone;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, zone));
        var games = new List<ScheduledGame>();
        var day = today.AddDays(-14);
        for (var i = 0; day <= today.AddDays(120); i++)
        {
            var (name, code) = Teams[i % Teams.Length];
            var hour = day.DayOfWeek == DayOfWeek.Sunday ? 18 : 19;
            var local = day.ToDateTime(new TimeOnly(hour, i % 4 == 3 ? 30 : 0));
            var utc = TimeZoneInfo.ConvertTimeToUtc(local, zone);
            // Stable ids, so the nightly demo reset and every sync match the same games.
            var id = "fake-" + day.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
            games.Add(new ScheduledGame(id, utc, TimeTbd: false, name, code, i % 9 == 4 ? "Emirates NBA Cup" : null));
            day = day.AddDays(i % 3 == 0 ? 2 : 3);
        }
        return Task.FromResult<IReadOnlyList<ScheduledGame>>(games);
    }
}
