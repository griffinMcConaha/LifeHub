using System.Text.RegularExpressions;

namespace LifeHub.Core.Closet;

/// <summary>Something on the day's calendar, as far as getting dressed goes.</summary>
public sealed record DayPlan(string Title, string When, bool Work = false);

/// <summary>Works out what kind of day it is.</summary>
public static partial class WearDays
{
    /// <summary>
    /// Dressed up when something on the calendar sounds like it, otherwise work when there's work, otherwise everyday.
    /// The owner can always pick another.
    /// </summary>
    public static (Occasion Occasion, string? Because) OccasionFor(IEnumerable<DayPlan> plans)
    {
        ArgumentNullException.ThrowIfNull(plans);
        var list = plans.ToList();
        if (list.FirstOrDefault(p => DressyWords().IsMatch(p.Title)) is { } dressy) return (Occasion.DressedUp, $"{dressy.Title}, {dressy.When}");
        if (list.FirstOrDefault(p => p.Work || WorkWords().IsMatch(p.Title)) is { } work) return (Occasion.Work, $"{work.Title}, {work.When}");
        return (Occasion.Everyday, null);
    }

    /// <summary>The usual weather for the month in the northern half of the US, until the owner or a forecast says otherwise.</summary>
    public static WeatherBand UsualFor(DateOnly date) => date.Month switch
    {
        12 or 1 or 2 => WeatherBand.Cold,
        3 or 11 => WeatherBand.Cool,
        4 or 10 => WeatherBand.Mild,
        5 or 9 => WeatherBand.Warm,
        _ => WeatherBand.Hot,
    };

    /// <summary>The band for a temperature in °F.</summary>
    public static WeatherBand ForTemperature(double fahrenheit) => fahrenheit switch
    {
        >= 80 => WeatherBand.Hot,
        >= 68 => WeatherBand.Warm,
        >= 55 => WeatherBand.Mild,
        >= 40 => WeatherBand.Cool,
        _ => WeatherBand.Cold,
    };

    /// <summary>The temperatures a band stands for.</summary>
    public static string Label(WeatherBand band) => band switch
    {
        WeatherBand.Hot => "80° and up",
        WeatherBand.Warm => "68° to 79°",
        WeatherBand.Mild => "55° to 67°",
        WeatherBand.Cool => "40° to 54°",
        _ => "below 40°",
    };

    public static string Label(Occasion occasion) => occasion == Occasion.DressedUp ? "Dressed up" : occasion.ToString();

    public static string Label(OutfitPart part) => part switch
    {
        OutfitPart.Bottom => "pants or shorts",
        OutfitPart.Layer => "sweater or other layer",
        OutfitPart.Outerwear => "coat or jacket",
        OutfitPart.Shoes => "shoes",
        _ => "top",
    };

    [GeneratedRegex(@"\b(wedding|rehearsal dinner|interview|funeral|graduation|gala|banquet|formal|church|recital|christening|baptism)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DressyWords();

    [GeneratedRegex(@"^\s*work\b(?!\s*out)", RegexOptions.IgnoreCase)]
    private static partial Regex WorkWords();
}
