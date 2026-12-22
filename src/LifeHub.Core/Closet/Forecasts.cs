using System.Globalization;
using System.Text.RegularExpressions;

namespace LifeHub.Core.Closet;

/// <summary>One hour of a forecast, on the clock of the place it's for.</summary>
public sealed record ForecastHour(DateTime Local, double Fahrenheit, int? RainChance);

/// <summary>What a day's waking hours look like.</summary>
public sealed record DayForecast(int Low, int High, bool Wet)
{
    /// <summary>Dressing goes by the middle of the range.</summary>
    public WeatherBand Band => WearDays.ForTemperature((Low + High) / 2.0);

    /// <summary>"38° to 44°, rain or snow likely".</summary>
    public string Text => (Low == High ? $"{High}°" : $"{Low}° to {High}°") + (Wet ? ", rain or snow likely" : "");
}

/// <summary>
/// Where the forecast is for. Kept to a tenth of a degree (about 6 miles) from the moment it's typed, so the exact spot
/// is neither saved nor sent.
/// </summary>
public sealed partial record ForecastArea(decimal Latitude, decimal Longitude)
{
    /// <summary>Two numbers as map apps show them, "40.712, -74.006" or "40.712° N, 74.006° W"; null for anything else.</summary>
    public static ForecastArea? Parse(string? typed)
    {
        if (Pair().Match(typed ?? "") is not { Success: true } m) return null;
        if (!decimal.TryParse(m.Groups["lat"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)) return null;
        if (!decimal.TryParse(m.Groups["lon"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var lon)) return null;
        if (m.Groups["ns"].Value is "S" or "s") lat = -lat;
        if (m.Groups["ew"].Value is "W" or "w") lon = -lon;
        return Math.Abs(lat) > 90 || Math.Abs(lon) > 180 ? null : new(Math.Round(lat, 1), Math.Round(lon, 1));
    }

    /// <summary>"40.7,-74", without trailing zeros, which the Weather Service answers with a redirect.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Latitude:0.#},{Longitude:0.#}");

    [GeneratedRegex(@"^\s*\(?\s*(?<lat>-?\d{1,2}(\.\d{1,20})?)\s*°?\s*(?<ns>[NS])?\s*[,\s]\s*(?<lon>-?\d{1,3}(\.\d{1,20})?)\s*°?\s*(?<ew>[EW])?\s*\)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pair();
}

public static class Forecasts
{
    /// <summary>The hours that decide what to wear: 7 AM up to 9 PM.</summary>
    public const int FirstHour = 7, LastHour = 20;

    /// <summary>An hour counts as wet from this chance of rain or snow, in percent.</summary>
    public const int LikelyWet = 50;

    /// <summary>The day's waking hours still ahead, or null when the forecast has none of them.</summary>
    public static DayForecast? ForDay(IEnumerable<ForecastHour> hours, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(hours);
        var list = hours.Where(h => DateOnly.FromDateTime(h.Local) == day && h.Local.Hour is >= FirstHour and <= LastHour).ToList();
        return list.Count == 0
            ? null
            : new((int)Math.Round(list.Min(h => h.Fahrenheit)), (int)Math.Round(list.Max(h => h.Fahrenheit)), list.Any(h => h.RainChance >= LikelyWet));
    }
}
