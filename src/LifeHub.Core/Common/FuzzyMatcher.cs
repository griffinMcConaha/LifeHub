namespace LifeHub.Core.Common;

/// <summary>A fuzzy match: the score (higher is better) and which characters of the candidate matched.</summary>
public sealed record FuzzyMatch(int Score, IReadOnlyList<int> MatchedIndices);

/// <summary>
/// Subsequence fuzzy matching for the command palette. Every query character must appear in
/// order in the candidate (case- and accent-insensitive). Consecutive runs and word starts score
/// higher, so "mv lib" ranks "MediaVault › Library" above "Move library shelf".
/// </summary>
public static class FuzzyMatcher
{
    private const int MatchPoint = 1;
    private const int ConsecutiveBonus = 6;
    private const int WordStartBonus = 9;
    private const int FirstCharBonus = 12;
    private const int GapPenalty = 1;

    public static FuzzyMatch? Match(string query, string candidate)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(candidate);

        var q = TextNormalizer.Fold(query).Replace(" ", "", StringComparison.Ordinal);
        if (q.Length == 0) return new FuzzyMatch(0, []);
        var c = TextNormalizer.Fold(candidate);
        if (c.Length != candidate.Length) c = candidate.ToUpperInvariant(); // keep indices aligned

        // An exact substring that starts a word is what people expect to win ("wish" → "Wishlist").
        // A mid-word substring still has to compete with word-start initials ("ba" → "Bulk add").
        FuzzyMatch? exactMatch = null;
        var exact = c.IndexOf(q, StringComparison.Ordinal);
        if (exact >= 0)
        {
            var score = (IsWordStart(c, exact) ? 100 : 0) + q.Length * ConsecutiveBonus - Math.Min(exact, 10);
            exactMatch = new FuzzyMatch(score, Enumerable.Range(exact, q.Length).ToArray());
        }

        var matched = new List<int>(q.Length);
        var total = 0;
        var ci = 0;
        var previous = -2;
        foreach (var ch in q)
        {
            // Prefer the next word-start occurrence of ch; fall back to the next occurrence.
            var next = -1;
            for (var i = ci; i < c.Length; i++)
            {
                if (c[i] != ch) continue;
                if (next < 0) next = i;
                if (IsWordStart(c, i) && i != previous + 1) { next = i; break; }
                if (i == previous + 1) { next = i; break; }
            }
            if (next < 0) return exactMatch;

            total += MatchPoint;
            if (next == 0) total += FirstCharBonus;
            if (next == previous + 1) total += ConsecutiveBonus;
            else if (IsWordStart(c, next)) total += WordStartBonus;
            else total -= Math.Min(next - ci, 5) * GapPenalty;

            matched.Add(next);
            previous = next;
            ci = next + 1;
        }
        return exactMatch is not null && exactMatch.Score >= total ? exactMatch : new FuzzyMatch(total, matched);
    }

    private static bool IsWordStart(string s, int i) => i == 0 || !char.IsLetterOrDigit(s[i - 1]);
}
