using System.Globalization;
using System.Text.Json;
using LifeHub.Core.Closet;
using LifeHub.Core.Platform;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Closet;

/// <summary>
/// The National Weather Service's hourly forecast (free, US only, no account). It's sent the rounded area and nothing
/// else. Without an area, or when the service doesn't answer, there's no forecast and the owner picks the weather.
/// </summary>
public sealed partial class WeatherForecast(IHttpClientFactory http, PlatformSettings settings, IOptions<LifeHubOptions> options, TimeProvider clock, ILogger<WeatherForecast> logger) : IDisposable
{
    public const string ClientName = "weather-gov";
    public const string BaseUrl = "https://api.weather.gov/";

    private static readonly TimeSpan Fresh = TimeSpan.FromHours(1);
    /// <summary>After a failure the service gets a break, so a slow or broken one doesn't hold up every page.</summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(10);
    /// <summary>An hour-old forecast is still a good one when the service is down; a day-old one isn't.</summary>
    private static readonly TimeSpan StillUseful = TimeSpan.FromHours(12);

    private sealed record Read(ForecastArea Area, DateTimeOffset At, IReadOnlyList<ForecastHour> Hours);

    private readonly SemaphoreSlim _one = new(1, 1);
    private Read? _last;
    private (ForecastArea Area, DateTimeOffset At)? _failed;

    /// <summary>The demo and tests make a sample forecast instead of asking anyone.</summary>
    public bool IsSample => options.Value.UseFakeClients;

    public void Dispose() => _one.Dispose();

    public async Task<ForecastArea?> AreaAsync(CancellationToken ct = default) => ForecastArea.Parse(await settings.GetAsync(SettingKeys.WeatherArea, ct));

    /// <summary>Saves the area, rounded. False when it isn't a latitude and longitude.</summary>
    public async Task<bool> SetAreaAsync(string? typed, CancellationToken ct = default)
    {
        if (ForecastArea.Parse(typed) is not { } area) return false;
        await settings.SetAsync(SettingKeys.WeatherArea, area.ToString(), ct);
        return true;
    }

    public Task RemoveAreaAsync(CancellationToken ct = default) => settings.DeleteAsync(SettingKeys.WeatherArea, ct);

    /// <summary>The forecast for a day, or null when there's none to be had.</summary>
    public async Task<DayForecast?> ForDayAsync(DateOnly day, CancellationToken ct = default)
    {
        if (IsSample) return Sample(day);
        if (await AreaAsync(ct) is not { } area) return null;
        await _one.WaitAsync(ct);
        try
        {
            var now = clock.GetUtcNow();
            var usable = _last?.Area == area && now - _last.At < StillUseful;
            var resting = _failed is { } f && f.Area == area && now - f.At < RetryAfter;
            if (!(usable && now - _last!.At < Fresh) && !resting)
            {
                try
                {
                    _last = new(area, now, await FetchAsync(area, ct));
                    (_failed, usable) = (null, true);
                }
                catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException or IOException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
                {
                    _failed = (area, now);
                    LogNoForecast(ex.Message);
                }
            }
            return usable ? Forecasts.ForDay(_last!.Hours, day) : null;
        }
        finally
        {
            _one.Release();
        }
    }

    private async Task<IReadOnlyList<ForecastHour>> FetchAsync(ForecastArea area, CancellationToken ct)
    {
        using var client = http.CreateClient(ClientName);
        // The area's grid square moves now and then, so it's asked for each time rather than remembered.
        using var point = await GetAsync(client, new Uri("points/" + area, UriKind.Relative), ct);
        var hourly = Property(point.RootElement, "properties", "forecastHourly") is { ValueKind: JsonValueKind.String } h ? h.GetString() : null;
        // The address comes from the answer, so it's only followed back to the same service.
        if (!Uri.TryCreate(hourly, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps || url.Host != new Uri(BaseUrl).Host || !url.IsDefaultPort)
            throw new InvalidDataException("The answer had no usable forecast address.");
        using var forecast = await GetAsync(client, url, ct);
        return Parse(forecast.RootElement);
    }

    private static async Task<JsonDocument> GetAsync(HttpClient client, Uri url, CancellationToken ct)
    {
        using var response = await client.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(ct);
        return await JsonDocument.ParseAsync(body, cancellationToken: ct);
    }

    internal static IReadOnlyList<ForecastHour> Parse(JsonElement root)
    {
        var periods = Property(root, "properties", "periods");
        if (periods.ValueKind != JsonValueKind.Array) throw new InvalidDataException("The forecast had no hours.");
        var hours = new List<ForecastHour>();
        foreach (var p in periods.EnumerateArray())
        {
            if (p.ValueKind != JsonValueKind.Object || !p.TryGetProperty("temperature", out var t) || t.ValueKind != JsonValueKind.Number) continue;
            if (!p.TryGetProperty("startTime", out var s) || s.ValueKind != JsonValueKind.String
                || !DateTimeOffset.TryParse(s.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)) continue;
            var degrees = t.GetDouble();
            if (p.TryGetProperty("temperatureUnit", out var unit) && unit.ValueKind == JsonValueKind.String && unit.GetString() == "C") degrees = (degrees * 9 / 5) + 32;
            int? rain = p.TryGetProperty("probabilityOfPrecipitation", out var pop) && pop.ValueKind == JsonValueKind.Object
                && pop.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.Number ? (int)v.GetDouble() : null;
            // startTime carries the place's own offset, so its clock time is the local one.
            hours.Add(new(start.DateTime, degrees, rain));
        }
        return hours.Count > 0 ? hours : throw new InvalidDataException("The forecast had no hours.");
    }

    private static JsonElement Property(JsonElement element, params string[] path)
    {
        foreach (var name in path)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element)) throw new InvalidDataException($"The answer had no {name}.");
        }
        return element;
    }

    private static DayForecast Sample(DateOnly day) => WearDays.UsualFor(day) switch
    {
        WeatherBand.Hot => new(74, 88, false),
        WeatherBand.Warm => new(64, 78, false),
        WeatherBand.Mild => new(54, 66, true),
        WeatherBand.Cool => new(42, 51, false),
        _ => new(28, 37, true),
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "No weather forecast this time: {Reason}")]
    private partial void LogNoForecast(string reason);
}
