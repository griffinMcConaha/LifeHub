using System.Text;

namespace LifeHub.Core.MediaVault.Services;

public enum RunoutMatchLevel
{
    NoMatch,
    /// <summary>One string contains the other (4+ characters): check the etching.</summary>
    Close,
    Matches,
}

/// <summary>A pressing candidate's runout identifiers, as listed on Discogs.</summary>
public sealed record RunoutCandidate(string CandidateId, IReadOnlyList<RunoutIdentifier> Runouts);

public sealed record RunoutIdentifier(int? IdentifierId, string Value, string? Description);

/// <summary>What was typed from the dead wax for one side.</summary>
public sealed record RunoutReading(string Side, string Text);

public sealed record RunoutPairing(RunoutReading Reading, RunoutIdentifier Identifier, RunoutMatchLevel Level)
{
    /// <summary>How much of the longer text the shorter one covers (0 to 1): breaks ties between close pairings.</summary>
    public double Overlap { get; init; }
}

public sealed record RunoutCandidateResult(string CandidateId, RunoutMatchLevel Level, int MatchingReadings, int CloseReadings, IReadOnlyList<RunoutPairing> Pairings)
{
    public bool HasRunoutsOnFile { get; init; } = true;

    public string Label => Level switch
    {
        RunoutMatchLevel.Matches => "Matches",
        RunoutMatchLevel.Close => "Close, check the etching",
        _ => HasRunoutsOnFile ? "No match" : "No runout on file",
    };
}

public sealed record RunoutRanking(IReadOnlyList<RunoutCandidateResult> Results, string? Advice);

/// <summary>
/// Compares what Griffin reads in the dead wax with each candidate pressing's matrix/runout.
/// It only ranks and labels candidates; it never picks one.
/// </summary>
public static class RunoutMatcher
{
    public const int MinimumContainedLength = 4;

    /// <summary>Uppercase; drop spaces, hyphens, slashes, dots and middle dots.</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (char.IsWhiteSpace(ch)) continue;
            switch (ch)
            {
                case '-' or '‐' or '‑' or '‒' or '–' or '—' or '−':
                case '/' or '\\':
                case '.' or '·' or '•' or '∙' or '⋅':
                    continue;
            }
            sb.Append(char.ToUpperInvariant(ch));
        }
        return sb.ToString();
    }

    public static RunoutMatchLevel Compare(string reading, string identifier)
    {
        var a = Normalize(reading);
        var b = Normalize(identifier);
        if (a.Length == 0 || b.Length == 0) return RunoutMatchLevel.NoMatch;
        if (a == b) return RunoutMatchLevel.Matches;
        var shorter = a.Length <= b.Length ? a : b;
        var longer = ReferenceEquals(shorter, a) ? b : a;
        return shorter.Length >= MinimumContainedLength && longer.Contains(shorter, StringComparison.Ordinal)
            ? RunoutMatchLevel.Close
            : RunoutMatchLevel.NoMatch;
    }

    /// <summary>
    /// For a close pairing, how much of the longer text the shorter covers. "SVBB-1-11307 G24 K MASTERED BY"
    /// against "SVBB-1-11307 G24 -K- MASTERED BY CAPITOL" is 0.77; against a bare "SVBB1-11307" only 0.42,
    /// though both are close.
    /// </summary>
    public static double Overlap(string reading, string identifier)
    {
        var a = Normalize(reading);
        var b = Normalize(identifier);
        if (Compare(reading, identifier) == RunoutMatchLevel.NoMatch) return 0;
        return (double)Math.Min(a.Length, b.Length) / Math.Max(a.Length, b.Length);
    }

    /// <summary>
    /// Best first: exact matches, then close, then the rest; more matching sides rank higher, then
    /// pressings whose etching overlaps more of what was read.
    /// </summary>
    public static RunoutRanking Rank(IReadOnlyList<RunoutReading> readings, IReadOnlyList<RunoutCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(readings);
        ArgumentNullException.ThrowIfNull(candidates);
        var usable = readings.Where(r => Normalize(r.Text).Length > 0).ToList();

        var results = candidates.Select((c, index) =>
        {
            var pairings = new List<RunoutPairing>();
            foreach (var reading in usable)
            {
                // For each reading keep its best identifier on this candidate.
                var best = c.Runouts
                    .Select(id => new RunoutPairing(reading, id, Compare(reading.Text, id.Value)) { Overlap = Overlap(reading.Text, id.Value) })
                    .OrderByDescending(p => p.Level)
                    .ThenByDescending(p => p.Overlap)
                    .ThenByDescending(p => SideHint(p.Reading.Side, p.Identifier))
                    .FirstOrDefault();
                if (best is not null && best.Level != RunoutMatchLevel.NoMatch) pairings.Add(best);
            }
            var matching = pairings.Count(p => p.Level == RunoutMatchLevel.Matches);
            var close = pairings.Count(p => p.Level == RunoutMatchLevel.Close);
            var level = matching > 0 ? RunoutMatchLevel.Matches : close > 0 ? RunoutMatchLevel.Close : RunoutMatchLevel.NoMatch;
            return (Index: index, Result: new RunoutCandidateResult(c.CandidateId, level, matching, close, pairings) { HasRunoutsOnFile = c.Runouts.Count > 0 });
        })
        .OrderByDescending(x => x.Result.Level)
        .ThenByDescending(x => x.Result.MatchingReadings)
        .ThenByDescending(x => x.Result.CloseReadings)
        .ThenByDescending(x => Math.Round(x.Result.Pairings.Sum(p => p.Overlap), 3))
        .ThenBy(x => x.Index) // stable: keep the source's order among equals
        .Select(x => x.Result)
        .ToList();

        return new RunoutRanking(results, Advise(results, usable.Count));
    }

    private static string? Advise(IReadOnlyList<RunoutCandidateResult> results, int readingCount)
    {
        if (readingCount == 0) return null;
        var exact = results.Count(r => r.Level == RunoutMatchLevel.Matches);
        var close = results.Count(r => r.Level == RunoutMatchLevel.Close);
        if (exact > 1)
        {
            return $"{exact} pressings match what you typed. Look for extra marks (initials, a plant logo, \"STERLING\", \"RE1\") and type them too.";
        }
        if (exact == 0 && close > 1)
        {
            return $"{close} pressings are close. Look for extra marks in the dead wax (initials, a plant logo, \"STERLING\", \"RE1\") and add them to narrow it down.";
        }
        if (exact == 0 && close == 0)
        {
            return "Nothing on file matches. Check the other side, or pick the closest pressing by label and year.";
        }
        return null;
    }

    private static int SideHint(string side, RunoutIdentifier id) =>
        id.Description is not null && id.Description.Contains(side, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
}
