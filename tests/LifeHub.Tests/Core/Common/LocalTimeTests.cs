using LifeHub.Core.Common;

namespace LifeHub.Tests.Core.Common;

public class LocalTimeTests
{
    private static readonly TimeZoneInfo Eastern = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)] // how SQLite hands a stored time back
    public void Reads_a_stored_time_on_the_owners_clock(DateTimeKind kind)
    {
        var utc = DateTime.SpecifyKind(new DateTime(2026, 12, 22, 3, 30, 0), kind);
        Assert.Equal(new DateTime(2026, 12, 21, 22, 30, 0), LocalTime.From(utc, Eastern));
        Assert.Equal(new DateOnly(2026, 12, 21), LocalTime.DateOf(utc, Eastern));
    }

    [Fact]
    public void Round_trips_a_wall_clock_time()
    {
        var local = new DateTime(2026, 7, 4, 21, 0, 0);
        var utc = LocalTime.ToUtc(local, Eastern);
        Assert.Equal(new DateTime(2026, 7, 5, 1, 0, 0), utc);
        Assert.Equal(DateTimeKind.Utc, utc.Kind);
        Assert.Equal(local, LocalTime.From(utc, Eastern));
    }

    [Fact]
    public void A_time_the_clocks_skip_moves_an_hour_on() =>
        Assert.Equal(new DateTime(2026, 3, 8, 7, 30, 0), LocalTime.ToUtc(new DateTime(2026, 3, 8, 2, 30, 0), Eastern));
}
