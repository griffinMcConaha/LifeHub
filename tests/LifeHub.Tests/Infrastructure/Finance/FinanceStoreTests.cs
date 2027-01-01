using LifeHub.Core.Finance;
using LifeHub.Infrastructure.Finance;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Infrastructure.Finance;

public sealed class FinanceStoreTests
{
    private sealed class CountingSource(IFinanceSource inner) : IFinanceSource
    {
        public int Reads { get; private set; }
        public bool Fail { get; set; }
        public string Name => inner.Name;
        public bool IsSample => inner.IsSample;
        public bool CanWrite => inner.CanWrite;
        public async Task<FinanceSnapshot> ReadAsync(CancellationToken cancellationToken)
        {
            Reads++;
            var snapshot = await inner.ReadAsync(cancellationToken);
            return Fail ? FinanceSnapshot.Empty(Name, snapshot.ReadAt, "Couldn't reach the sheet.") : snapshot;
        }
        public Task<WriteResult> CategorizeAsync(FinanceTransaction transaction, string category, string? needWant, CancellationToken cancellationToken) =>
            inner.CategorizeAsync(transaction, category, needWant, cancellationToken);
        public Task<WriteResult> MarkBillPaidAsync(UpcomingBill bill, CancellationToken cancellationToken) =>
            inner.MarkBillPaidAsync(bill, cancellationToken);
    }

    private static (FinanceStore Store, CountingSource Source, FixedClock Clock) Create()
    {
        var clock = new FixedClock(new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc));
        var source = new CountingSource(new SampleFinanceSource(clock));
        return (new FinanceStore(source, new FinanceOptions { CacheFor = TimeSpan.FromMinutes(5) }, clock), source, clock);
    }

    [Fact]
    public async Task Reads_are_reused_for_a_few_minutes_then_refreshed()
    {
        var (store, source, clock) = Create();
        await store.GetAsync(default);
        await store.GetAsync(default);
        Assert.Equal(1, source.Reads);
        clock.Now = clock.Now.AddMinutes(6);
        await store.GetAsync(default);
        Assert.Equal(2, source.Reads);
        await store.GetAsync(default, refresh: true);
        Assert.Equal(3, source.Reads);
    }

    [Fact]
    public async Task A_failed_read_is_tried_again_next_time()
    {
        var (store, source, _) = Create();
        source.Fail = true;
        Assert.NotEmpty((await store.GetAsync(default)).Problems);
        source.Fail = false;
        Assert.NotEmpty((await store.GetAsync(default)).Transactions);
        Assert.Equal(2, source.Reads);
    }

    /// <summary>Waits until released, then fails, like Google timing out.</summary>
    private sealed class SlowFailingSource(TimeProvider clock) : IFinanceSource
    {
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Reads;
        public string Name => "Budget";
        public bool IsSample => false;
        public bool CanWrite => false;
        public async Task<FinanceSnapshot> ReadAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Reads);
            await Release.Task.WaitAsync(cancellationToken);
            return FinanceSnapshot.Empty(Name, clock.GetUtcNow(), "Couldn't reach Google Sheets.");
        }
        public Task<WriteResult> CategorizeAsync(FinanceTransaction transaction, string category, string? needWant, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<WriteResult> MarkBillPaidAsync(UpcomingBill bill, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Callers_waiting_on_a_failed_read_share_it_instead_of_each_waiting_again()
    {
        var clock = new FixedClock(new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc));
        var source = new SlowFailingSource(clock);
        var store = new FinanceStore(source, new FinanceOptions(), clock);

        var page = store.GetAsync(default);
        var bell = store.GetAsync(default);
        var calendar = store.GetAsync(default);
        source.Release.SetResult();
        var results = await Task.WhenAll(page, bell, calendar);

        Assert.All(results, r => Assert.True(r.Failed));
        Assert.Equal(1, source.Reads);
        // A later visit still tries again.
        await store.GetAsync(default);
        Assert.Equal(2, source.Reads);
    }

    [Fact]
    public async Task A_write_shows_up_on_the_next_read()
    {
        var (store, _, _) = Create();
        var snapshot = await store.GetAsync(default);
        var open = FinanceViews.ToCategorize(snapshot).First();
        Assert.True((await store.CategorizeAsync(open.Transaction, "Groceries", "Need", default)).Ok);
        var after = await store.GetAsync(default);
        Assert.Equal("Groceries", after.Transactions.Single(t => t.SheetRow == open.Transaction.SheetRow).Category);

        var bill = after.Bills.First(b => !b.Paid);
        Assert.True((await store.MarkBillPaidAsync(bill, default)).Ok);
        Assert.True((await store.GetAsync(default)).Bills.Single(b => b.SheetRow == bill.SheetRow).Paid);
    }

    private sealed class PausedReadSource(IFinanceSource inner) : IFinanceSource
    {
        public bool Pause { get; set; }
        public bool Writing { get; private set; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string Name => inner.Name;
        public bool IsSample => inner.IsSample;
        public bool CanWrite => inner.CanWrite;
        public async Task<FinanceSnapshot> ReadAsync(CancellationToken ct)
        {
            var snapshot = await inner.ReadAsync(ct);
            if (Pause)
            {
                Pause = false;
                Started.TrySetResult();
                await Release.Task.WaitAsync(ct);
            }
            return snapshot;
        }
        public Task<WriteResult> CategorizeAsync(FinanceTransaction t, string c, string? n, CancellationToken ct)
        {
            Writing = true;
            return inner.CategorizeAsync(t, c, n, ct);
        }
        public Task<WriteResult> MarkBillPaidAsync(UpcomingBill b, CancellationToken ct) => inner.MarkBillPaidAsync(b, ct);
    }

    [Fact]
    public async Task A_refresh_started_before_a_write_cannot_restore_a_stale_cache_after_it()
    {
        var clock = new FixedClock(new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc));
        var source = new PausedReadSource(new SampleFinanceSource(clock));
        var store = new FinanceStore(source, new FinanceOptions(), clock);
        var transaction = (await store.GetAsync(default)).Transactions.First(t => t.NeedsCategory);
        source.Pause = true;
        var refresh = store.GetAsync(default, refresh: true);
        await source.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var write = store.CategorizeAsync(transaction, "Groceries", "Need", default);
        var wroteWhileReading = source.Writing;
        source.Release.SetResult();
        await refresh;
        Assert.True((await write).Ok);
        Assert.False(wroteWhileReading);
        Assert.Equal("Groceries", (await store.GetAsync(default)).Transactions.Single(t => t.SheetRow == transaction.SheetRow).Category);
    }

    [Fact]
    public async Task Sample_data_is_complete_enough_for_every_view()
    {
        var (store, _, clock) = Create();
        var s = await store.GetAsync(default);
        Assert.Empty(s.Problems);
        Assert.True(store.Source.IsSample);
        var today = DateOnly.FromDateTime(clock.Now);
        Assert.NotEmpty(FinanceViews.ToCategorize(s));
        Assert.NotEmpty(FinanceViews.BillsDue(s, today, 30));
        Assert.NotEmpty(FinanceViews.OpenReviewItems(s));
        Assert.True(s.NetWorth.Count >= 3);
        Assert.NotEmpty(FinanceViews.Month(s, new DateOnly(today.Year, today.Month, 1)).BySection);
    }
}
