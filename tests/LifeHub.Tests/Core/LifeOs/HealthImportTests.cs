using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.LifeOs;

public class HealthImportTests
{
    private static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
    private static readonly DateOnly Day = new(2026, 12, 17);

    private static List<SleepSample> Lines(string text) => HealthImport.ParseLines(text).Samples;

    [Fact]
    public void A_stage_from_another_night_does_not_suppress_tonights_in_bed_fallback()
    {
        var samples = Lines("""
            2026-12-15T23:00:00-05:00|2026-12-16T07:00:00-05:00|Core
            2026-12-16T23:00:00-05:00|2026-12-17T07:00:00-05:00|In Bed
            """);
        Assert.Equal(8m, HealthImport.SleepHours(samples, Day, NewYork));
    }

    [Fact]
    public void Watch_and_phone_samples_that_overlap_count_once()
    {
        var samples = Lines("""
            2026-12-16T23:00:00-05:00|2026-12-17T02:00:00-05:00|Core
            2026-12-17T01:30:00-05:00|2026-12-17T03:00:00-05:00|Deep
            2026-12-17T03:20:00-05:00|2026-12-17T06:30:00-05:00|REM
            2026-12-17T03:00:00-05:00|2026-12-17T03:20:00-05:00|Awake
            """);

        // 23:00 to 3:00 (4 h) and 3:20 to 6:30 (3 h 10): the awake gap and the overlap don't count.
        Assert.Equal(7.2m, HealthImport.SleepHours(samples, Day, NewYork));
    }

    [Fact]
    public void Time_in_bed_counts_only_when_there_is_no_asleep_time()
    {
        var bedOnly = Lines("2026-12-16T22:40:00-05:00|2026-12-17T06:52:00-05:00|In Bed");
        Assert.Equal(8.2m, HealthImport.SleepHours(bedOnly, Day, NewYork));

        var both = Lines("""
            2026-12-16T22:00:00-05:00|2026-12-17T07:00:00-05:00|In Bed
            2026-12-16T23:00:00-05:00|2026-12-17T05:00:00-05:00|Asleep
            """);
        Assert.Equal(6m, HealthImport.SleepHours(both, Day, NewYork));
    }

    [Fact]
    public void The_night_runs_from_noon_to_noon_so_an_earlier_night_and_this_afternoons_nap_stay_out()
    {
        var samples = Lines("""
            2026-12-15T23:00:00-05:00|2026-12-16T07:00:00-05:00|Core
            2026-12-17T00:00:00-05:00|2026-12-17T06:00:00-05:00|Core
            2026-12-17T14:00:00-05:00|2026-12-17T14:45:00-05:00|Core
            """);

        Assert.Equal(6m, HealthImport.SleepHours(samples, Day, NewYork));
        Assert.Equal(8m, HealthImport.SleepHours(samples, Day.AddDays(-1), NewYork));
    }

    [Fact]
    public void Times_in_another_offset_are_placed_by_the_instant()
    {
        // The same night sent in UTC.
        var samples = Lines("2026-12-17T04:00:00Z|2026-12-17T11:30:00Z|Core");
        Assert.Equal(7.5m, HealthImport.SleepHours(samples, Day, NewYork));
    }

    [Fact]
    public void A_night_across_the_spring_clock_change_counts_real_hours()
    {
        var samples = Lines("2026-03-07T23:00:00-05:00|2026-03-08T07:00:00-04:00|Core");
        Assert.Equal(7m, HealthImport.SleepHours(samples, new DateOnly(2026, 3, 8), NewYork));
    }

    [Fact]
    public void No_sleep_gives_null_not_zero()
    {
        Assert.Null(HealthImport.SleepHours([], Day, NewYork));
        Assert.Null(HealthImport.SleepHours(Lines("2026-12-17T01:00:00-05:00|2026-12-17T07:00:00-05:00|Awake"), Day, NewYork));
    }

    [Fact]
    public void Lines_without_an_offset_or_out_of_order_are_skipped_and_counted()
    {
        var (samples, skipped) = HealthImport.ParseLines("""
            2026-12-17T00:00:00-05:00|2026-12-17T06:00:00-05:00|Core
            2026-12-17T00:00:00|2026-12-17T06:00:00|Core
            2026-12-17T06:00:00-05:00|2026-12-17T00:00:00-05:00|Core
            not a sample
            """);
        Assert.Single(samples);
        Assert.Equal(3, skipped);
    }

    [Fact]
    public void Health_fills_empty_numbers_and_keeps_ones_you_typed()
    {
        var now = new DateTime(2026, 12, 17, 2, 0, 0, DateTimeKind.Utc);
        var row = new CheckIn { Date = Day, SleepHours = 6m, Energy = 4 };

        var first = HealthImport.Apply(row, 7.2m, 30, now);
        Assert.Equal(new HealthApplied(SleepSet: false, MovementSet: true, SleepKept: true, MovementKept: false), first);
        Assert.Equal(6m, row.SleepHours);
        Assert.False(row.SleepFromHealth);
        Assert.Equal(30, row.MovementMinutes);
        Assert.True(row.MovementFromHealth);
        Assert.Equal(now, row.HealthUpdatedAt);

        // A later send updates what Health filled before.
        HealthImport.Apply(row, null, 55, now);
        Assert.Equal(55, row.MovementMinutes);
        Assert.Equal(6m, row.SleepHours);
    }

    [Fact]
    public void Clearing_takes_off_only_Healths_numbers_and_says_when_nothing_is_left()
    {
        var mixed = new CheckIn { Date = Day, Energy = 3 };
        HealthImport.Apply(mixed, 7m, 20, DateTime.UtcNow);
        Assert.False(HealthImport.Clear(mixed));
        Assert.Null(mixed.SleepHours);
        Assert.Null(mixed.MovementMinutes);
        Assert.Equal(3, mixed.Energy);
        Assert.False(mixed.AnyFromHealth);
        Assert.Null(mixed.HealthUpdatedAt);

        var healthOnly = new CheckIn { Date = Day };
        HealthImport.Apply(healthOnly, 7m, null, DateTime.UtcNow);
        Assert.True(HealthImport.Clear(healthOnly));
    }

    [Fact]
    public void Sleep_quality_follows_how_long_you_slept_and_how_long_you_lay_awake()
    {
        // 7 h 10 asleep with a 20-minute wake: 4.
        var steady = Lines("""
            2026-12-16T23:00:00-05:00|2026-12-17T03:00:00-05:00|Core
            2026-12-17T03:00:00-05:00|2026-12-17T03:20:00-05:00|Awake
            2026-12-17T03:20:00-05:00|2026-12-17T06:30:00-05:00|REM
            """);
        Assert.Equal(4, HealthImport.SleepQuality(steady, Day, NewYork));

        // 8 hours with nothing awake: 5. The awake minutes after you got up don't count.
        var long_ = Lines("""
            2026-12-16T22:30:00-05:00|2026-12-17T06:30:00-05:00|Core
            2026-12-17T06:30:00-05:00|2026-12-17T07:30:00-05:00|Awake
            """);
        Assert.Equal(5, HealthImport.SleepQuality(long_, Day, NewYork));

        // 7 h 30 asleep but 70 minutes awake in the middle: 5 less 2.
        var broken = Lines("""
            2026-12-16T22:00:00-05:00|2026-12-17T02:00:00-05:00|Core
            2026-12-17T02:00:00-05:00|2026-12-17T03:10:00-05:00|Awake
            2026-12-17T03:10:00-05:00|2026-12-17T06:40:00-05:00|Deep
            """);
        Assert.Equal(3, HealthImport.SleepQuality(broken, Day, NewYork));

        // Four hours: 1, never below.
        Assert.Equal(1, HealthImport.SleepQuality(Lines("2026-12-17T02:00:00-05:00|2026-12-17T06:00:00-05:00|Core"), Day, NewYork));
    }

    [Fact]
    public void Sleep_quality_needs_asleep_stages()
    {
        Assert.Null(HealthImport.SleepQuality(Lines("2026-12-16T22:40:00-05:00|2026-12-17T06:52:00-05:00|In Bed"), Day, NewYork));
        Assert.Null(HealthImport.SleepQuality([], Day, NewYork));
    }

    [Theory]
    [InlineData(67, 52, 7.5, 5)]    // HRV 12% up, resting 3 down
    [InlineData(60, 55, 7.5, 3)]    // a usual morning
    [InlineData(50, 61, 5.5, 1)]    // HRV 17% down, resting 6 up, short night: 3 - 3, held at 1
    [InlineData(60, 55, 5.5, 2)]    // only the short night
    public void Energy_compares_this_morning_with_your_usual(int hrv, int resting, double sleep, int expected)
    {
        int[] usualHrv = [58, 60, 62, 59, 61, 60, 60];
        int[] usualResting = [55, 55, 56, 54, 55, 55, 55];
        Assert.Equal(expected, HealthImport.EstimateEnergy(hrv, resting, (decimal)sleep, usualHrv, usualResting));
    }

    [Fact]
    public void Energy_waits_for_a_week_of_mornings()
    {
        Assert.Null(HealthImport.EstimateEnergy(70, 50, 8m, [60, 60, 60], [55, 55, 55]));
        Assert.Null(HealthImport.EstimateEnergy(null, null, 8m, [60, 60, 60, 60, 60, 60, 60], [55, 55, 55, 55, 55, 55, 55]));
        // Resting heart rate alone is enough once it has a week.
        Assert.Equal(2, HealthImport.EstimateEnergy(null, 61, 8m, [], [55, 55, 55, 55, 55, 55, 55]));
    }

    [Fact]
    public void Health_ratings_fill_like_the_numbers_and_clearing_takes_them_and_the_readings_off()
    {
        var row = new CheckIn { Date = Day, Mood = 4, Energy = 2 };
        var applied = HealthImport.Apply(row, new HealthNumbers(7m, 30, SleepQuality: 4, Energy: 5, RestingHeartRate: 54, HeartRateVariability: 61), DateTime.UtcNow);

        Assert.True(applied.QualitySet);
        Assert.True(applied.EnergyKept);           // you rated energy 2: it stays
        Assert.Equal((4, 2), (row.SleepQuality!.Value, row.Energy!.Value));
        Assert.True(row.SleepQualityFromHealth);
        Assert.False(row.EnergyFromHealth);
        Assert.Equal((54, 61), (row.RestingHeartRate!.Value, row.HeartRateVariability!.Value));

        Assert.False(HealthImport.Clear(row));     // mood and energy are yours, so the row stays
        Assert.Null(row.SleepQuality);
        Assert.Null(row.RestingHeartRate);
        Assert.Null(row.HeartRateVariability);
        Assert.Equal(2, row.Energy);
    }
}
