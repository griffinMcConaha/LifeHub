namespace LifeHub.Core.Common;

/// <summary>Between the UTC times LifeHub stores and the owner's clock.</summary>
public static class LocalTime
{
    /// <summary>A stored UTC time on the owner's clock.</summary>
    public static DateTime From(DateTime utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);

    /// <summary>The day a stored UTC time falls on for the owner.</summary>
    public static DateOnly DateOf(DateTime utc, TimeZoneInfo zone) => DateOnly.FromDateTime(From(utc, zone));

    /// <summary>
    /// A wall-clock time as UTC. A time the clocks skip (2:30 AM on the spring change) doesn't exist,
    /// so it's read as the same time an hour later rather than refused.
    /// </summary>
    public static DateTime ToUtc(DateTime local, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var wall = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(wall)) wall = wall.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(wall, zone);
    }
}
