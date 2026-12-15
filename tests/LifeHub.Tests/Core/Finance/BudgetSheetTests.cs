using LifeHub.Core.Finance;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.Finance;

public sealed class BudgetSheetTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private static FinanceSnapshot Snapshot() => BudgetSheet.Parse(SampleBudgetWorkbook.Tabs, At, "Sample");

    [Theory]
    [InlineData("$1,234.56", 1234.56)]
    [InlineData("($535)", -535)]
    [InlineData("-$15.00", -15)]
    [InlineData("$-15.00", -15)]
    [InlineData("−$41.02", -41.02)]
    [InlineData("+$983", 983)]
    [InlineData("12", 12)]
    public void Money_reads_the_sheets_formats(string text, double expected) =>
        Assert.Equal((decimal)expected, SheetValues.Money(text));

    [Theory]
    [InlineData("")]
    [InlineData("TBD")]
    [InlineData("n/a")]
    public void Money_is_null_for_blanks_and_words(string text) => Assert.Null(SheetValues.Money(text));

    [Theory]
    [InlineData("8/6/2024", 2024, 8, 6)]
    [InlineData("12/20/2026", 2026, 12, 20)]
    [InlineData("Nov 29, 2026", 2026, 11, 29)]
    [InlineData("2026-08-14", 2026, 8, 14)]
    [InlineData("2026-08-15T00:15:00.000Z", 2026, 8, 15)]
    public void Dates_read_every_format_in_the_workbooks(string text, int y, int m, int d) =>
        Assert.Equal(new DateOnly(y, m, d), SheetValues.Date(text));

    [Fact]
    public void Column_letters_go_past_z() => Assert.Equal(["A", "Z", "AA", "AZ", "BA"], new[] { 0, 25, 26, 51, 52 }.Select(SheetTable.Letter));

    [Fact]
    public void Transactions_are_read_below_their_title_rows_and_bad_rows_are_skipped()
    {
        var s = Snapshot();
        Assert.Equal(7, s.Transactions.Count);
        var first = s.Transactions[0];
        Assert.Equal(5, first.SheetRow); // the header sits on row 4
        Assert.Equal("Payroll deposit", first.Description);
        Assert.Equal(1200m, first.Amount);
        Assert.True(first.IsIncome);
        Assert.Equal(new DateOnly(2026, 11, 1), first.SpendingMonth);
        Assert.Empty(s.Problems);
    }

    [Fact]
    public void Side_by_side_tables_are_read_separately_and_section_titles_end_them()
    {
        var s = Snapshot();
        Assert.Equal(["Rewards card", "Checking", "High-yield savings", "Student loan", "Brokerage"], s.Accounts.Select(a => a.Name));
        Assert.Equal(BalanceClass.Liability, s.Accounts[0].Class);
        Assert.Equal(new DateOnly(2026, 11, 29), s.Accounts[0].AsOf);

        Assert.Equal(["Music streaming", "Weekly investing", "Old gym"], s.RecurringCharges.Select(r => r.Name));
        Assert.Equal(["Emergency fund", "House down payment", "Closed goal"], s.Goals.Select(g => g.Name));
        Assert.Equal(0.25m, s.Goals[1].Progress);
    }

    [Fact]
    public void Bills_keep_their_row_and_paid_column_for_writing_back()
    {
        var bill = Snapshot().Bills.Single(b => b.Name == "Student loan");
        Assert.Equal(9, bill.SheetRow);
        Assert.Equal("G", bill.PaidColumn);
        Assert.False(bill.Paid);
    }

    [Fact]
    public void Net_worth_snapshots_stop_at_months_not_yet_closed()
    {
        var s = Snapshot();
        Assert.Equal(2, s.NetWorth.Count);
        Assert.Equal(9500m, s.NetWorth[^1].NetWorth);
    }

    [Fact]
    public void A_missing_tab_is_reported_not_thrown()
    {
        var tabs = SampleBudgetWorkbook.Tabs.Where(t => t.Key != "Recurring Bills").ToDictionary(t => t.Key, t => t.Value);
        var s = BudgetSheet.Parse(tabs, At, "Sample");
        Assert.Empty(s.Bills);
        Assert.Contains(s.Problems, p => p.Contains("Recurring Bills", StringComparison.Ordinal));
        Assert.NotEmpty(s.Transactions);
    }

    [Fact]
    public void Card_minimum_payments_show_the_full_statement_because_cards_are_paid_in_full()
    {
        UpcomingBill Min(string name) => new(30, name, 25m, new DateOnly(2026, 12, 19), "Minimum payment", "Open", false, "G");
        var bills = new List<UpcomingBill> { Min("Savor"), Min("Quicksilver"), Min("Unknown card"),
            new(31, "iCloud+", 2.99m, new DateOnly(2026, 12, 22), "Subscription", "Active", false, "G") };
        var accounts = new[]
        {
            new FinanceAccount("Savor", "Capital One", "Credit card", BalanceClass.Liability, 190.02m, null, null),
            new FinanceAccount("Quicksilver", "Capital One", "Credit card", BalanceClass.Liability, 250.70m, null, null),
        };
        var next30 = new List<(string, decimal)> { ("Quicksilver statement", 209.32m) };

        var result = BudgetSheet.CardBillsAtFullAmount(bills, accounts, next30);

        Assert.Equal([190.02m, 209.32m, 25m, 2.99m], result.Select(b => b.Amount!.Value)); // balance, statement, no data, untouched
        Assert.Equal("Card statement", result[1].Type);
        Assert.Equal(30, result[1].SheetRow); // Paid still writes to the same cell
    }
}
