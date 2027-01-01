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
    // The newest read, kept even when it failed, with a count of reads so a caller can tell
    // whether one finished while it waited.
    private FinanceSnapshot? _latest;
    private long _reads;

    public IFinanceSource Source => source;

    public async Task<FinanceSnapshot> GetAsync(CancellationToken cancellationToken, bool refresh = false)
    {
        var cached = _current;
        if (!refresh && cached is not null && clock.GetUtcNow() - cached.ReadAt < options.CacheFor) return cached;
        var readsBefore = Interlocked.Read(ref _reads);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            // Another caller may have refreshed while this one waited.
            if (!refresh && _current is not null && clock.GetUtcNow() - _current.ReadAt < options.CacheFor) return _current;
            // A read finished while this caller waited, so it shares that answer, failed or not:
            // when Google is down, a page and its bell don't each wait out their own read.
            if (!refresh && _reads != readsBefore && _latest is not null) return _latest;
            var snapshot = await source.ReadAsync(cancellationToken);
            // A failed read (no numbers, only a problem) is not kept, so the next visit tries again.
            _current = snapshot.Failed ? null : snapshot;
            _latest = snapshot;
            Interlocked.Increment(ref _reads);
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

    public Task<WriteResult> CategorizeAsync(FinanceTransaction transaction, string category, string? needWant, CancellationToken cancellationToken) =>
        WriteAsync(() => source.CategorizeAsync(transaction, category, needWant, cancellationToken), cancellationToken);

    public Task<WriteResult> MarkBillPaidAsync(UpcomingBill bill, CancellationToken cancellationToken) =>
        WriteAsync(() => source.MarkBillPaidAsync(bill, cancellationToken), cancellationToken);

    public Task<WriteResult> AppendTransactionsAsync(IReadOnlyList<NewTransaction> rows, CancellationToken cancellationToken) =>
        WriteAsync(() => source.AppendTransactionsAsync(rows, cancellationToken), cancellationToken);

    public Task<WriteResult> StopRecurringAsync(RecurringCharge charge, CancellationToken ct) =>
        WriteAsync(() => source.StopRecurringAsync(charge, ct), ct);

    public Task<WriteResult> StopBillAsync(UpcomingBill bill, CancellationToken ct) =>
        WriteAsync(() => source.StopBillAsync(bill, ct), ct);

    // Reads and writes share a gate: a read started before a write must not publish its stale
    // snapshot after that write invalidates the cache. Appends also need to choose empty rows serially.
    private async Task<WriteResult> WriteAsync(Func<Task<WriteResult>> write, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try { return await write(); }
        finally
        {
            // Even a failed request can have reached Google. The next read must check the source.
            _current = null;
            _latest = null;
            _gate.Release();
        }
    }
}
