namespace LifeHub.Core.LifeOs;

/// <summary>Averages include only logged days; missing readings are never zeroes.</summary>
public sealed record HealthMetric(string Label, string Unit, decimal? Current, int CurrentDays, decimal? Previous, int PreviousDays)
{
    public decimal? Change => CurrentDays >= 3 && PreviousDays >= 3 && Current is { } now && Previous is { } before ? now - before : null;
}

public sealed record HealthWeek(DateOnly From, DateOnly To, decimal? Sleep, int Nights, int Movement, int MovementDays);
public sealed record HealthTrendView(IReadOnlyList<HealthMetric> Metrics, IReadOnlyList<HealthWeek> Weeks,
    IReadOnlyList<CheckIn> Days, DateTime? LastImportUtc);

public static class HealthTrends
{
    public const int WindowDays = 28;

    public static HealthTrendView Build(IEnumerable<CheckIn> checkIns, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(checkIns);
        var from = today.AddDays(1 - WindowDays);
        var days = checkIns.Where(c => c.Date >= from && c.Date <= today).GroupBy(c => c.Date)
            .Select(g => g.OrderByDescending(c => c.HealthUpdatedAt).First()).OrderBy(c => c.Date).ToList();
        List<decimal> Values(Func<CheckIn, decimal?> read, DateOnly start, DateOnly end) =>
            days.Where(c => c.Date >= start && c.Date <= end).Select(read).OfType<decimal>().ToList();
        static decimal? Mean(List<decimal> v) => v.Count == 0 ? null : Math.Round(v.Average(), 1);
        HealthMetric Metric(string name, string unit, Func<CheckIn, decimal?> read)
        {
            var current = Values(read, today.AddDays(-6), today);
            var previous = Values(read, today.AddDays(-13), today.AddDays(-7));
            return new(name, unit, Mean(current), current.Count, Mean(previous), previous.Count);
        }
        var metrics = new[]
        {
            Metric("Sleep", "hours/night", c => c.SleepHours),
            Metric("Movement", "minutes/day", c => c.MovementMinutes),
            Metric("Resting heart rate", "bpm", c => c.RestingHeartRate),
            Metric("Heart rate variability", "ms", c => c.HeartRateVariability),
            Metric("Energy", "of 5", c => c.Energy),
            Metric("Mood", "of 5", c => c.Mood),
        };
        var weeks = Enumerable.Range(0, 4).Select(i =>
        {
            var start = from.AddDays(i * 7);
            var end = start.AddDays(6);
            var sleep = Values(c => c.SleepHours, start, end);
            var movement = Values(c => c.MovementMinutes, start, end);
            return new HealthWeek(start, end, Mean(sleep), sleep.Count, (int)movement.Sum(), movement.Count);
        }).ToList();
        return new(metrics, weeks, days, days.Select(c => c.HealthUpdatedAt).Max());
    }
}
