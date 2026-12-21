using LifeHub.Core.Finance;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.Mail;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.Finance;

/// <summary>Decision 080: a mail check against the sample sheet and sample mail.</summary>
public sealed class FinanceMailSyncTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 21, 15, 0, 0, DateTimeKind.Utc));

    public void Dispose() => _db.Dispose();

    private (FinanceMailSync Sync, FinanceStore Store) Build(bool demo = true, FinanceMailOptions? mail = null)
    {
        var app = Microsoft.Extensions.Options.Options.Create(new LifeHubOptions { Demo = demo });
        var store = new FinanceStore(new SampleFinanceSource(_clock), new FinanceOptions(), _clock);
        var settings = new PlatformSettings(_db, app, _clock);
        var sync = new FinanceMailSync(new SampleMailbox(_clock), store, settings, app, mail ?? new FinanceMailOptions(), _clock, NullLogger<FinanceMailSync>.Instance);
        return (sync, store);
    }

    [Fact]
    public async Task A_check_adds_new_charges_once_and_shows_bills_and_pay_without_writing_them()
    {
        var (sync, store) = Build();
        var before = (await store.GetAsync(CancellationToken.None)).Transactions.Count;

        var first = await sync.RunAsync(CancellationToken.None);

        Assert.NotNull(first);
        Assert.True(first.Ok);
        // Coffee, the book order and Sam's Venmo; the 20%-off mail is not a charge.
        Assert.Equal(["Harbor Coffee", "Pine Street Books", "Venmo from Sam"], first.Added.Select(r => r.Description).Order());
        Assert.Equal("Lakeshore Electric", Assert.Single(first.Bills).Merchant);
        // The sample sheet has a deposit every Friday, so the pay statement is already matched.
        Assert.Empty(first.PayWithoutDeposit);
        var after = await store.GetAsync(CancellationToken.None, refresh: true);
        Assert.Equal(before + 3, after.Transactions.Count);
        Assert.All(after.Transactions.Skip(before), t => Assert.False(t.Cleared));

        var second = await sync.RunAsync(CancellationToken.None);
        Assert.Empty(second!.Added);
        Assert.Equal(3, second.AlreadyInSheet);
        Assert.Equal(before + 3, (await store.GetAsync(CancellationToken.None, refresh: true)).Transactions.Count);
    }

    [Fact]
    public async Task Sample_figures_outside_the_demo_are_never_written_to()
    {
        var (sync, _) = Build(demo: false);

        Assert.False(sync.IsOn);
        Assert.Null(await sync.RunAsync(CancellationToken.None));
    }

    [Fact]
    public async Task With_adding_turned_off_nothing_is_written()
    {
        var (sync, store) = Build(mail: new FinanceMailOptions { AddToSheet = false });
        var before = (await store.GetAsync(CancellationToken.None)).Transactions.Count;

        var run = await sync.RunAsync(CancellationToken.None);

        Assert.Empty(run!.Added);
        Assert.Equal(before, (await store.GetAsync(CancellationToken.None, refresh: true)).Transactions.Count);
    }

    [Fact]
    public void A_formula_carried_down_moves_its_own_row_only()
    {
        var moved = SheetsFinanceSource.MoveFormula("=IF(A956=\"\",\"\",IF(D956=\"Expense\",C956,IF(D956=\"Refund\",-C956,0)))+SUM($L$5:$L$1998)+L955+LOG10(2)", 956, 958);

        Assert.Equal("=IF(A958=\"\",\"\",IF(D958=\"Expense\",C958,IF(D958=\"Refund\",-C958,0)))+SUM($L$5:$L$1998)+L955+LOG10(2)", moved);
    }

    [Fact]
    public void A_new_row_fills_its_own_columns_and_carries_formulas_for_the_rest()
    {
        var row = new NewTransaction(new DateOnly(2026, 12, 18), "Chick-fil-A", 27.57m, "Expense", "Dining out", "Want", "Discretionary", null, "Email • LifeHub • Dec 18, 2026", "notes [mail:abcd1234]");

        Assert.Equal("12/18/2026", SheetsFinanceSource.Cell("Date", row, "12/1/2026", 956, 958));
        Assert.Equal(27.57m, SheetsFinanceSource.Cell("Amount", row, null, 956, 958));
        Assert.Equal(false, SheetsFinanceSource.Cell("Cleared?", row, "TRUE", 956, 958));
        Assert.Equal("12/1/2026", SheetsFinanceSource.Cell("Spending Month", row, null, 956, 958));
        Assert.Equal("=IF(A958=\"\",\"\",C958)", SheetsFinanceSource.Cell("Net spending", row, "=IF(A956=\"\",\"\",C956)", 956, 958));
        Assert.Equal("", SheetsFinanceSource.Cell("Posted Date", row, "12/19/2026", 956, 958));
    }
}
