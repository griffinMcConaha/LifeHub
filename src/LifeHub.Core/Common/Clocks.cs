using System.Globalization;

namespace LifeHub.Core.Common;

/// <summary>
/// How LifeHub writes a time of day for people: the 12-hour clock ("7:30 PM"), the same on every page
/// (decision 065). Machine formats (the Shortcuts API, calendar feeds) keep their own.
/// </summary>
public static class Clocks
{
    private const string Format = "h:mm tt";

    public static string Time(TimeOnly time) => time.ToString(Format, CultureInfo.InvariantCulture);

    public static string Time(DateTime time) => time.ToString(Format, CultureInfo.InvariantCulture);

    public static string Time(DateTimeOffset time) => time.ToString(Format, CultureInfo.InvariantCulture);

    /// <summary>"4:00 PM to 5:30 PM"; a single time when both ends are the same.</summary>
    public static string Range(TimeOnly start, TimeOnly end) => start == end ? Time(start) : $"{Time(start)} to {Time(end)}";
}
