using LifeHub.Core.Finance;

namespace LifeHub.Infrastructure.Finance;

/// <summary>
/// The current read of the finance source, shared by every page and reused for a few minutes so
/// opening Finance doesn't call Google each time. Held in memory only. After a write the next
/// read is fresh, so the page shows what the sheet now says (its formulas included).
/// </summary>
public sealed class FinanceStore(IFinanceSource source, FinanceOptions options, TimeProvider clock)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private FinanceSnapshot? _current;

    public IFinanceSource Source => source;

    public async Task<FinanceSnapshot> GetAsync(CancellationToken cancellationToken, bool refresh = false)
    {
        var cached = _current;
        if (!refresh && cached is not null && clock.GetUtcNow() - cached.ReadAt < options.CacheFor) return cached;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            // Another caller may have refreshed while this one waited.
            if (!refresh && _current is not null && clock.GetUtcNow() - _current.ReadAt < options.CacheFor) return _current;
            var snapshot = await source.ReadAsync(cancellationToken);
            // A failed read (no numbers, only a problem) is not kept, so the next visit tries again.
            var failed = snapshot.Transactions.Count == 0 && snapshot.Accounts.Count == 0 && snapshot.Problems.Count > 0;
            _current = failed ? null : snapshot;
            return snapshot;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The owner's own figures, for answers and summaries outside Finance: null when no budget sheet
    /// is connected (sample figures outside the demo are someone else's money) or the read failed.
    /// </summary>
    public async Task<FinanceSnapshot?> OwnAsync(bool demo, CancellationToken cancellationToken)
    {
        if (source.IsSample && !demo) return null;
        var money = await GetAsync(cancellationToken);
        return money is { Problems.Count: > 0 } && money.Transactions.Count == 0 ? null : money;
    }

    public async Task<WriteResult> CategorizeAsync(FinanceTransaction transaction, string category, string? needWant, CancellationToken cancellationToken)
    {
        var result = await source.CategorizeAsync(transaction, category, needWant, cancellationToken);
        _current = null;
        return result;
    }

    public async Task<WriteResult> MarkBillPaidAsync(UpcomingBill bill, CancellationToken cancellationToken)
    {
        var result = await source.MarkBillPaidAsync(bill, cancellationToken);
        _current = null;
        return result;
    }
}
