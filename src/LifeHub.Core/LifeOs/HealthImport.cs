using System.Globalization;

namespace LifeHub.Core.LifeOs;

/// <summary>One sleep sample as Apple Health records it: when it started and ended, and its stage ("Core", "In Bed", "Awake"…).</summary>
public sealed record SleepSample(DateTimeOffset Start, DateTimeOffset End, string? Stage);

/// <summary>What Health sent for one day, already worked out: the night's sleep and the day's exercise.</summary>
public sealed record HealthDay(DateOnly Date, decimal? SleepHours, int? ExerciseMinutes);

/// <summary>What a Health send changed on the day's check-in, and what it left alone because you typed it.</summary>
public sealed record HealthApplied(bool SleepSet, bool MovementSet, bool SleepKept, bool MovementKept);

/// <summary>
/// Apple Health numbers for the daily check-in (decision 070). Health fills only the two numbers the
/// check-in already asks for, sleep hours and movement minutes. The 1 to 5 ratings stay yours, and
/// the raw samples are worked out here and never stored.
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

        var list = samples.Where(s => s.End > s.Start).ToList();
        var asleep = list.Where(s => Kind(s.Stage) == StageKind.Asleep).ToList();
        var counted = asleep.Count > 0 ? asleep : list.Where(s => Kind(s.Stage) == StageKind.InBed).ToList();

        var minutes = MergedMinutes(counted.Select(s => (Start: Max(s.Start, from), End: Min(s.End, to))).Where(s => s.End > s.Start));
        if (minutes <= 0) return null;
        return Math.Round((decimal)minutes / 60m, 1, MidpointRounding.AwayFromZero);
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
    public static HealthApplied Apply(CheckIn row, decimal? sleepHours, int? exerciseMinutes, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(row);
        bool sleepSet = false, sleepKept = false, movementSet = false, movementKept = false;
        if (sleepHours is { } h)
        {
            if (row.SleepHours is null || row.SleepFromHealth)
            {
                row.SleepHours = h;
                row.SleepFromHealth = true;
                sleepSet = true;
            }
            else
            {
                sleepKept = true;
            }
        }
        if (exerciseMinutes is { } m)
        {
            if (row.MovementMinutes is null || row.MovementFromHealth)
            {
                row.MovementMinutes = m;
                row.MovementFromHealth = true;
                movementSet = true;
            }
            else
            {
                movementKept = true;
            }
        }
        if (sleepSet || movementSet) row.HealthUpdatedAt = nowUtc;
        return new HealthApplied(sleepSet, movementSet, sleepKept, movementKept);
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
