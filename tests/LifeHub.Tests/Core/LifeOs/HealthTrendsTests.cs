using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.LifeOs;

public class HealthTrendsTests
{
    private static readonly DateOnly Today = new(2026, 12, 31);

    [Fact]
    public void Missing_days_are_not_zeroes_and_zero_movement_is_a_logged_day()
    {
        var view = HealthTrends.Build([
            new() { Date = Today, SleepHours = 8, MovementMinutes = 0 },
            new() { Date = Today.AddDays(-1), MovementMinutes = 20 },
            new() { Date = Today.AddDays(-2), Mood = 4 },
        ], Today);
        var sleep = view.Metrics.Single(m => m.Label == "Sleep");
        Assert.Equal(8, sleep.Current);
        Assert.Equal(1, sleep.CurrentDays);
        var movement = view.Metrics.Single(m => m.Label == "Movement");
        Assert.Equal(10, movement.Current);
        Assert.Equal(2, movement.CurrentDays);
        Assert.Equal(20, view.Weeks[^1].Movement);
        Assert.Null(sleep.Change);
    }

    [Fact]
    public void Changes_compare_logged_readings_in_two_separate_seven_day_windows()
    {
        var rows = Enumerable.Range(0, 14).Select(i => new CheckIn { Date = Today.AddDays(-i), SleepHours = i < 7 ? 8 : 6 }).ToList();
        rows.Add(new() { Date = Today.AddDays(1), SleepHours = 24 });
        rows.Add(new() { Date = Today.AddDays(-28), SleepHours = 24 });
        var view = HealthTrends.Build(rows, Today);
        Assert.Equal(14, view.Days.Count);
        Assert.Equal(2, view.Metrics.Single(m => m.Label == "Sleep").Change);
        Assert.Null(view.Metrics.Single(m => m.Label == "Mood").Current);
    }

    [Fact]
    public void Empty_health_data_has_four_empty_weeks_and_no_import_time()
    {
        var view = HealthTrends.Build([], Today);
        Assert.Equal(4, view.Weeks.Count);
        Assert.All(view.Metrics, m => Assert.Null(m.Current));
        Assert.Null(view.LastImportUtc);
    }
}
