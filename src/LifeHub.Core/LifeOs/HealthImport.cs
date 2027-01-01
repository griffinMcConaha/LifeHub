using System.Globalization;

namespace LifeHub.Core.LifeOs;

/// <summary>One sleep sample as Apple Health records it: when it started and ended, and its stage ("Core", "In Bed", "Awake"…).</summary>
public sealed record SleepSample(DateTimeOffset Start, DateTimeOffset End, string? Stage);

/// <summary>What a Health send changed on the day's check-in, and what it left alone because you typed it.</summary>
public sealed record HealthApplied(bool SleepSet, bool MovementSet, bool SleepKept, bool MovementKept,
    bool QualitySet = false, bool EnergySet = false, bool QualityKept = false, bool EnergyKept = false);

/// <summary>Everything one Health send carries for a day, worked out. Each is null when Health didn't send it.</summary>
public sealed record HealthNumbers(decimal? SleepHours, int? ExerciseMinutes, int? SleepQuality = null, int? Energy = null, int? RestingHeartRate = null, int? HeartRateVariability = null);

/// <summary>
/// Apple Health numbers for the daily check-in (decisions 070 and 082). Health fills sleep hours and
/// movement minutes, works out sleep quality from the night's stages and estimates energy from heart
/// rate variability, resting heart rate and sleep. Mood stays yours. The raw samples are worked out
/// here and never stored; only the day's resting heart rate and heart rate variability are kept, so
/// energy can compare a morning with your usual.
/// </summary>
public static class HealthImport
{
    /// <summary>The most samples one send may carry: a night is a few dozen, so this is generous.</summary>
    public const int MaxSamples = 500;

    /// <summary>How far back a send may fill a check-in.</summary>
    public const int MaxDaysBack = 7;

    public const int MaxExerciseMinutes = 1440;

    /// <summary>
    /// The night that belongs to <paramref name="day"/>: sleep between noon the day before and noon that day,
    /// in LifeHub's time zone. Overlapping samples (an Apple Watch and the iPhone both recording) count once.
    /// Only asleep stages count; time "In Bed" is used only when there's no asleep time at all (an iPhone
    /// without a watch records just that). Null when the samples hold no sleep for that night.
    /// </summary>
    public static decimal? SleepHours(IEnumerable<SleepSample> samples, DateOnly day, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(zone);
        var from = Utc(day.AddDays(-1).ToDateTime(new TimeOnly(12, 0)), zone);
        var to = Utc(day.ToDateTime(new TimeOnly(12, 0)), zone);

        // Decide whether asleep stages exist inside this night's window. A stage from another
        // night must not suppress the in-bed fallback for an iPhone-only night.
        var list = samples.Where(s => s.End > s.Start && s.End > from && s.Start < to).ToList();
        var asleep = list.Where(s => Kind(s.Stage) == StageKind.Asleep).ToList();
        var counted = asleep.Count > 0 ? asleep : list.Where(s => Kind(s.Stage) == StageKind.InBed).ToList();

        var minutes = MergedMinutes(counted.Select(s => (Start: Max(s.Start, from), End: Min(s.End, to))).Where(s => s.End > s.Start));
        if (minutes <= 0) return null;
        return Math.Round((decimal)minutes / 60m, 1, MidpointRounding.AwayFromZero);
    }

    public const int MinRestingHeartRate = 25;
    public const int MaxRestingHeartRate = 200;
    public const int MaxHeartRateVariability = 300;

    /// <summary>Mornings with a reading needed in the last <see cref="BaselineDays"/> days before energy is estimated.</summary>
    public const int MinBaselineDays = 7;
    public const int BaselineDays = 30;

    /// <summary>
    /// Sleep quality, 1 to 5, for the night that belongs to <paramref name="day"/>, from how long you were
    /// asleep and how long you lay awake in between. Apple's own Sleep Score isn't open to Shortcuts, so this
    /// follows two of its parts: duration and interruptions. 7.5 hours or more is 5, 7 is 4, 6 is 3, 5 is 2,
    /// less is 1; then 30 minutes awake between falling asleep and waking takes one off, an hour takes two.
    /// Null without asleep stages (an iPhone without a watch records only "In Bed").
    /// </summary>
    public static int? SleepQuality(IEnumerable<SleepSample> samples, DateOnly day, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(zone);
        var from = Utc(day.AddDays(-1).ToDateTime(new TimeOnly(12, 0)), zone);
        var to = Utc(day.ToDateTime(new TimeOnly(12, 0)), zone);
        var list = samples.Where(s => s.End > s.Start)
            .Select(s => s with { Start = Max(s.Start, from), End = Min(s.End, to) })
            .Where(s => s.End > s.Start).ToList();
        var asleep = list.Where(s => Kind(s.Stage) == StageKind.Asleep).ToList();
        if (asleep.Count == 0) return null;

        var hours = MergedMinutes(asleep.Select(s => (s.Start, s.End))) / 60;
        var first = asleep.Min(s => s.Start);
        var last = asleep.Max(s => s.End);
        var awake = MergedMinutes(list.Where(s => Kind(s.Stage) == StageKind.Awake)
            .Select(s => (Start: Max(s.Start, first), End: Min(s.End, last))).Where(s => s.End > s.Start));

        var score = hours >= 7.5 ? 5 : hours >= 7 ? 4 : hours >= 6 ? 3 : hours >= 5 ? 2 : 1;
        if (awake >= 60) score -= 2;
        else if (awake >= 30) score -= 1;
        return Math.Clamp(score, 1, 5);
    }

    /// <summary>
    /// Energy, 1 to 5, estimated the way readiness scores are: this morning against your own usual. Apple's
    /// Readiness score isn't open to Shortcuts, so this uses what is. It starts at 3. Heart rate variability
    /// 10% or more above your usual adds one, 15% or more below takes one off. Resting heart rate 5 or more
    /// beats above your usual takes one off, 3 or more below adds one. Under 6 hours of sleep takes one off.
    /// "Usual" is the median of the last <see cref="BaselineDays"/> mornings before this one, and needs
    /// <see cref="MinBaselineDays"/> of them; until then there's no estimate.
    /// </summary>
    public static int? EstimateEnergy(int? hrv, int? restingHeartRate, decimal? sleepHours, IReadOnlyCollection<int> usualHrv, IReadOnlyCollection<int> usualResting)
    {
        ArgumentNullException.ThrowIfNull(usualHrv);
        ArgumentNullException.ThrowIfNull(usualResting);
        var hrvKnown = hrv is not null && usualHrv.Count >= MinBaselineDays;
        var restingKnown = restingHeartRate is not null && usualResting.Count >= MinBaselineDays;
        if (!hrvKnown && !restingKnown) return null;

        var score = 3;
        if (hrvKnown)
        {
            var ratio = hrv!.Value / Median(usualHrv);
            if (ratio >= 1.10) score++;
            else if (ratio <= 0.85) score--;
        }
        if (restingKnown)
        {
            var delta = restingHeartRate!.Value - Median(usualResting);
            if (delta >= 5) score--;
            else if (delta <= -3) score++;
        }
        if (sleepHours is { } h and > 0 && h < 6m) score--;
        return Math.Clamp(score, 1, 5);
    }

    private static double Median(IReadOnlyCollection<int> values)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0;
    }

    /// <summary>
    /// Reads samples sent as text, one per line: <c>start|end|stage</c> with ISO 8601 times that carry their
    /// offset, as Shortcuts' Format Date writes them. Lines that don't parse are skipped and counted.
    /// </summary>
    public static (List<SleepSample> Samples, int Skipped) ParseLines(string? text)
    {
        var samples = new List<SleepSample>();
        var skipped = 0;
        if (string.IsNullOrWhiteSpace(text)) return (samples, 0);
        foreach (var raw in text.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = raw.Split('|', StringSplitOptions.TrimEntries);
            if (parts.Length >= 2 && TryTime(parts[0], out var start) && TryTime(parts[1], out var end) && end > start)
            {
                samples.Add(new SleepSample(start, end, parts.Length >= 3 ? parts[2] : null));
            }
            else
            {
                skipped++;
            }
        }
        return (samples, skipped);
    }

    /// <summary>An ISO 8601 time with its offset. A time without one is refused, since its zone would be a guess.</summary>
    public static bool TryTime(string? text, out DateTimeOffset time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        // Without "Z" or "+hh:mm"/"-hh:mm" after the time, the zone is unknown.
        var tAt = t.IndexOf('T', StringComparison.Ordinal);
        if (tAt < 0) return false;
        var tail = t[(tAt + 1)..];
        if (!tail.EndsWith('Z') && !tail.Contains('+', StringComparison.Ordinal) && !tail.Contains('-', StringComparison.Ordinal)) return false;
        return DateTimeOffset.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }

    /// <summary>
    /// Puts Health's numbers on a check-in. A number you typed yourself is kept: Health fills a field only
    /// when it's empty or Health filled it before. A number Health didn't send leaves the field as it is.
    /// </summary>
    public static HealthApplied Apply(CheckIn row, decimal? sleepHours, int? exerciseMinutes, DateTime nowUtc) =>
        Apply(row, new HealthNumbers(sleepHours, exerciseMinutes), nowUtc);

    /// <inheritdoc cref="Apply(CheckIn, decimal?, int?, DateTime)"/>
    public static HealthApplied Apply(CheckIn row, HealthNumbers health, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(health);
        var (sleepSet, sleepKept) = Fill(health.SleepHours, row.SleepHours, row.SleepFromHealth, v => { row.SleepHours = v; row.SleepFromHealth = true; });
        var (movementSet, movementKept) = Fill(health.ExerciseMinutes, row.MovementMinutes, row.MovementFromHealth, v => { row.MovementMinutes = v; row.MovementFromHealth = true; });
        var (qualitySet, qualityKept) = Fill(health.SleepQuality, row.SleepQuality, row.SleepQualityFromHealth, v => { row.SleepQuality = v; row.SleepQualityFromHealth = true; });
        var (energySet, energyKept) = Fill(health.Energy, row.Energy, row.EnergyFromHealth, v => { row.Energy = v; row.EnergyFromHealth = true; });
        // The readings themselves are Health's alone, never typed, so a new one always replaces the last.
        var readings = false;
        if (health.RestingHeartRate is { } resting) { row.RestingHeartRate = resting; readings = true; }
        if (health.HeartRateVariability is { } hrv) { row.HeartRateVariability = hrv; readings = true; }
        if (sleepSet || movementSet || qualitySet || energySet || readings) row.HealthUpdatedAt = nowUtc;
        return new HealthApplied(sleepSet, movementSet, sleepKept, movementKept, qualitySet, energySet, qualityKept, energyKept);
    }

    private static (bool Set, bool Kept) Fill<T>(T? sent, T? current, bool fromHealth, Action<T> set) where T : struct
    {
        if (sent is not { } value) return (false, false);
        if (current is null || fromHealth)
        {
            set(value);
            return (true, false);
        }
        return (false, true);
    }

    /// <summary>
    /// Takes Health's numbers off a check-in, leaving what you typed. True when nothing at all is left on it,
    /// so the row can go.
    /// </summary>
    public static bool Clear(CheckIn row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.SleepFromHealth) { row.SleepHours = null; row.SleepFromHealth = false; }
        if (row.MovementFromHealth) { row.MovementMinutes = null; row.MovementFromHealth = false; }
        if (row.SleepQualityFromHealth) { row.SleepQuality = null; row.SleepQualityFromHealth = false; }
        if (row.EnergyFromHealth) { row.Energy = null; row.EnergyFromHealth = false; }
        row.RestingHeartRate = null;
        row.HeartRateVariability = null;
        row.HealthUpdatedAt = null;
        return row.SleepHours is null && row.MovementMinutes is null && row.SleepQuality is null
            && row.Energy is null && row.Mood is null && string.IsNullOrWhiteSpace(row.Notes) && row.ImportKey is null;
    }

    private enum StageKind { Asleep, InBed, Awake }

    // Shortcuts shows stages as "In Bed", "Asleep", "Awake", "Core", "Deep", "REM" (wording varies by iOS
    // version and language), so anything that isn't in bed or awake counts as asleep.
    private static StageKind Kind(string? stage)
    {
        var s = (stage ?? "").Trim().ToLowerInvariant().Replace(" ", "", StringComparison.Ordinal);
        if (s.Contains("inbed", StringComparison.Ordinal) || s == "bed") return StageKind.InBed;
        if (s.Contains("awake", StringComparison.Ordinal)) return StageKind.Awake;
        return StageKind.Asleep;
    }

    private static double MergedMinutes(IEnumerable<(DateTimeOffset Start, DateTimeOffset End)> spans)
    {
        double total = 0;
        DateTimeOffset? curStart = null, curEnd = null;
        foreach (var (start, end) in spans.OrderBy(s => s.Start))
        {
            if (curEnd is null || start > curEnd)
            {
                if (curEnd is { } e) total += (e - curStart!.Value).TotalMinutes;
                curStart = start;
                curEnd = end;
            }
            else if (end > curEnd)
            {
                curEnd = end;
            }
        }
        if (curEnd is { } last) total += (last - curStart!.Value).TotalMinutes;
        return total;
    }

    private static DateTimeOffset Utc(DateTime local, TimeZoneInfo zone)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        // Noon is never in a daylight-saving gap, so the conversion is unambiguous.
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(unspecified, zone), TimeSpan.Zero);
    }

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
}
