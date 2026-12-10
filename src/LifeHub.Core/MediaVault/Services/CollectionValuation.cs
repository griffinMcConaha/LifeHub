using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Services;

public enum NotValuedReason
{
    NeedsGrading,
    NoPrice,
}

public sealed record CopyValue(Copy Copy, decimal Low, decimal High, string Currency, string Source, DateTime CheckedAt);

public sealed record NotValuedCopy(Copy Copy, NotValuedReason Reason);

/// <summary>
/// An estimate, never a quote: a range per copy (lowest listing to the suggested price for its
/// grade) summed over the copies that have both a grade and a price. The rest are counted and
/// listed as "not valued", never guessed.
/// </summary>
public sealed record ValuationResult(
    decimal Low,
    decimal High,
    string? Currency,
    IReadOnlyList<CopyValue> Valued,
    IReadOnlyList<NotValuedCopy> NotValued,
    IReadOnlyList<string> Sources,
    DateTime? OldestCheck,
    DateTime? NewestCheck)
{
    /// <summary>
    /// Ungraded copies whose release has a lowest-listing price. Not part of the estimate (that
    /// needs a grade); shown separately so an ungraded collection still has a market reference.
    /// </summary>
    public UngradedListings Ungraded { get; init; } = UngradedListings.None;

    public IReadOnlyList<CopyValue> TopValuable(int count) =>
        Valued.OrderByDescending(v => v.High).ThenByDescending(v => v.Low).Take(count).ToList();

    public bool HasAny => Valued.Count > 0;
}

/// <summary>Sum of the latest lowest-listing price over ungraded copies, in the majority currency.</summary>
public sealed record UngradedListings(decimal Total, int Count, string? Currency, DateTime? NewestCheck)
{
    public static readonly UngradedListings None = new(0m, 0, null, null);
    public bool HasAny => Count > 0;
}

public static class CollectionValuation
{
    public static ValuationResult Estimate(IEnumerable<Copy> copies)
    {
        ArgumentNullException.ThrowIfNull(copies);
        var valued = new List<CopyValue>();
        var notValued = new List<NotValuedCopy>();

        // Prices come from Discogs, so only music is valued; books, games and films are left out entirely.
        foreach (var copy in copies.Where(c => (c.Release?.MediaType ?? MediaType.Music) == MediaType.Music))
        {
            var value = ValueOf(copy);
            if (value.Value is not null) valued.Add(value.Value);
            else notValued.Add(new NotValuedCopy(copy, value.Reason!.Value));
        }

        // One currency per estimate: Discogs reports in the account currency. If snapshots ever
        // disagree, only the majority currency is summed and the rest are reported as not valued.
        var currency = valued.GroupBy(v => v.Currency).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        var mixed = valued.Where(v => v.Currency != currency).ToList();
        valued.RemoveAll(v => v.Currency != currency);
        notValued.AddRange(mixed.Select(m => new NotValuedCopy(m.Copy, NotValuedReason.NoPrice)));

        return new ValuationResult(
            valued.Sum(v => v.Low),
            valued.Sum(v => v.High),
            currency,
            valued,
            notValued,
            valued.Select(v => v.Source).Distinct().Order().ToList(),
            valued.Count > 0 ? valued.Min(v => v.CheckedAt) : null,
            valued.Count > 0 ? valued.Max(v => v.CheckedAt) : null)
        {
            Ungraded = UngradedListingsOf(notValued.Where(n => n.Reason == NotValuedReason.NeedsGrading).Select(n => n.Copy)),
        };
    }

    private static UngradedListings UngradedListingsOf(IEnumerable<Copy> ungraded)
    {
        var lows = ungraded
            .Select(c => (c.Release?.PriceSnapshots ?? []).Where(s => s.Low is not null).OrderByDescending(s => s.CheckedAt).FirstOrDefault())
            .OfType<PriceSnapshot>()
            .ToList();
        if (lows.Count == 0) return UngradedListings.None;
        var currency = lows.GroupBy(s => s.Currency).OrderByDescending(g => g.Count()).First().Key;
        var same = lows.Where(s => s.Currency == currency).ToList();
        return new UngradedListings(same.Sum(s => s.Low!.Value), same.Count, currency, same.Max(s => s.CheckedAt));
    }

    public static (CopyValue? Value, NotValuedReason? Reason) ValueOf(Copy copy)
    {
        ArgumentNullException.ThrowIfNull(copy);
        if (copy.MediaCondition is null) return (null, NotValuedReason.NeedsGrading);
        var snapshots = copy.Release?.PriceSnapshots ?? [];
        if (snapshots.Count == 0) return (null, NotValuedReason.NoPrice);

        var latestLow = snapshots.Where(s => s.Low is not null).OrderByDescending(s => s.CheckedAt).FirstOrDefault();
        var latestSuggested = snapshots
            .Where(s => s.Suggested is not null && s.Condition == copy.MediaCondition)
            .OrderByDescending(s => s.CheckedAt)
            .FirstOrDefault();

        if (latestLow is null && latestSuggested is null) return (null, NotValuedReason.NoPrice);

        var a = latestLow?.Low ?? latestSuggested!.Suggested!.Value;
        var b = latestSuggested?.Suggested ?? latestLow!.Low!.Value;
        var newest = new[] { latestLow, latestSuggested }.OfType<PriceSnapshot>().OrderByDescending(s => s.CheckedAt).First();
        return (new CopyValue(copy, Math.Min(a, b), Math.Max(a, b), newest.Currency, newest.Source, newest.CheckedAt), null);
    }
}
