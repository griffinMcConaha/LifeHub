using System.Net;
using System.Text;
using LifeHub.Core.Closet;
using LifeHub.Core.Platform;
using LifeHub.Infrastructure.Closet;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.Closet;

public sealed class WeatherForecastTests : IDisposable
{
    // Made-up coordinates and grid, in the shape the service documents.
    private const string Point = """{"properties":{"gridId":"XXX","forecastHourly":"https://api.weather.gov/gridpoints/XXX/1,2/forecast/hourly"}}""";
    private const string Hours = """
        {"properties":{"periods":[
          {"startTime":"2026-12-22T08:00:00-06:00","temperature":33,"temperatureUnit":"F","probabilityOfPrecipitation":{"unitCode":"wmoUnit:percent","value":70}},
          {"startTime":"2026-12-22T20:00:00-06:00","temperature":5,"temperatureUnit":"C","probabilityOfPrecipitation":{"value":null}},
          {"startTime":"2026-12-22T23:00:00-06:00","temperature":3,"temperatureUnit":"F"},
          {"startTime":"soon","temperature":99}
        ]}}
        """;

    private static readonly DateOnly Day = new(2026, 12, 22);

    private readonly TestDb _db = new();
    private readonly StubHttp _http = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc));
    private readonly PlatformSettings _settings;
    private string _point = Point;
    private HttpStatusCode _status = HttpStatusCode.OK;

    public WeatherForecastTests()
    {
        _settings = new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock);
        _http.Respond(u => u.AbsolutePath.StartsWith("/points/", StringComparison.Ordinal), () => Json(_point));
        _http.Respond(u => u.AbsolutePath.StartsWith("/gridpoints/", StringComparison.Ordinal), () => Json(Hours));
    }

    public void Dispose()
    {
        _db.Dispose();
        _http.Dispose();
    }

    private HttpResponseMessage Json(string body) => new(_status) { Content = new StringContent(body, Encoding.UTF8, "application/geo+json") };

    private sealed class Factory(StubHttp http) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(http, disposeHandler: false) { BaseAddress = new Uri(WeatherForecast.BaseUrl) };
    }

    private WeatherForecast Service(bool fake = false) => new(new Factory(_http), _settings, Options.Create(new LifeHubOptions { ExternalClients = fake ? "Fake" : "Real" }), _clock, NullLogger<WeatherForecast>.Instance);

    [Fact]
    public async Task Only_the_rounded_area_is_kept_and_sent()
    {
        using var weather = Service();
        Assert.True(await weather.SetAreaAsync("40.12345, -99.98765"));
        Assert.Equal("40.1,-100", await _settings.GetAsync(SettingKeys.WeatherArea));

        Assert.Equal(new DayForecast(33, 41, true), await weather.ForDayAsync(Day));
        Assert.Equal(["https://api.weather.gov/points/40.1,-100", "https://api.weather.gov/gridpoints/XXX/1,2/forecast/hourly"],
            _http.Requests.Select(r => Uri.UnescapeDataString(r.RequestUri!.AbsoluteUri)));
    }

    [Fact]
    public async Task Without_an_area_nobody_is_asked()
    {
        using var weather = Service();
        Assert.False(await weather.SetAreaAsync("my town"));
        Assert.Null(await weather.ForDayAsync(Day));
        Assert.Empty(_http.Requests);

        await weather.SetAreaAsync("40,-100");
        await weather.RemoveAreaAsync();
        Assert.Null(await weather.ForDayAsync(Day));
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task The_demo_makes_up_a_forecast_and_asks_nobody()
    {
        using var weather = Service(fake: true);
        Assert.NotNull(await weather.ForDayAsync(Day));
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task A_forecast_is_read_at_most_once_an_hour()
    {
        using var weather = Service();
        await weather.SetAreaAsync("40,-100");
        await weather.ForDayAsync(Day);
        await weather.ForDayAsync(Day.AddDays(1));
        Assert.Equal(2, _http.Requests.Count);
        _clock.Now = _clock.Now.AddMinutes(61);
        await weather.ForDayAsync(Day);
        Assert.Equal(4, _http.Requests.Count);
        // Another area is another forecast.
        await weather.SetAreaAsync("41,-100");
        await weather.ForDayAsync(Day);
        Assert.Equal(6, _http.Requests.Count);
    }

    [Fact]
    public async Task When_the_service_is_down_the_last_forecast_does_for_a_while_and_it_gets_a_break()
    {
        using var weather = Service();
        await weather.SetAreaAsync("40,-100");
        Assert.NotNull(await weather.ForDayAsync(Day));
        _status = HttpStatusCode.InternalServerError;
        _clock.Now = _clock.Now.AddHours(2);
        Assert.NotNull(await weather.ForDayAsync(Day));
        Assert.NotNull(await weather.ForDayAsync(Day));
        Assert.Equal(3, _http.Requests.Count); // the second look came within the break
        _clock.Now = _clock.Now.AddHours(12);
        Assert.Null(await weather.ForDayAsync(Day));
        _status = HttpStatusCode.OK;
        _clock.Now = _clock.Now.AddMinutes(11);
        Assert.NotNull(await weather.ForDayAsync(Day));
    }

    [Theory]
    [InlineData("https://example.test/gridpoints/x")]
    [InlineData("http://api.weather.gov/gridpoints/x")]
    [InlineData("https://api.weather.gov:8443/gridpoints/x")]
    [InlineData("https://api.weather.gov.example.test/gridpoints/x")]
    [InlineData("/gridpoints/x")]
    public async Task An_answer_pointing_anywhere_else_isnt_followed(string url)
    {
        _point = "{\"properties\":{\"forecastHourly\":\"" + url + "\"}}";
        using var weather = Service();
        await weather.SetAreaAsync("40,-100");
        Assert.Null(await weather.ForDayAsync(Day));
        Assert.Single(_http.Requests);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"properties":{}}""")]
    [InlineData("""{"properties":{"forecastHourly":5}}""")]
    public async Task A_strange_answer_means_no_forecast(string answer)
    {
        _point = answer;
        using var weather = Service();
        await weather.SetAreaAsync("40,-100");
        Assert.Null(await weather.ForDayAsync(Day));
    }
}
