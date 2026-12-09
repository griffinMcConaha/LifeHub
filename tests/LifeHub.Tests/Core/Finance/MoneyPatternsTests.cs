using LifeHub.Core.Finance;

namespace LifeHub.Tests.Core.Finance;

public class MoneyPatternsTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);
    private int _row = 5;

    private FinanceTransaction Tx(DateOnly date, string description, decimal amount, string type = "Expense", string? category = "Misc", string account = "Checking") =>
        new(_row++, date, description, amount, type, category, account, null, false, true,
            new DateOnly(date.Year, date.Month, 1), type switch { "Expense" => amount, "Refund" => -amount, _ => 0m }, category is null ? "Uncategorized" : "Section", null);

    private static FinanceSnapshot Snap(IEnumerable<FinanceTransaction> txs, IEnumerable<FinanceAccount>? accounts = null,
        IEnumerable<RecurringCharge>? recurring = null, IEnumerable<UpcomingBill>? bills = null) =>
        new(txs.ToList(), (accounts ?? []).ToList(), (recurring ?? []).ToList(), [], (bills ?? []).ToList(), [], [], [], DateTimeOffset.UnixEpoch, "Test", []);

    private static DateOnly D(int month, int day, int year = 2026) => new(year, month, day);

    // ---- merchants and cadence ---------------------------------------------------------------

    [Theory]
    [InlineData("SUNOCO 0412 FUEL", "SUNOCO FUEL")]
    [InlineData("GREEN GROCER #12", "GREEN GROCER")]
    [InlineData("Music streaming", "MUSIC STREAMING")]
    [InlineData("SQ *NOODLE BAR LLC", "SQ NOODLE")]
    [InlineData("1042", "1042")]
    public void Merchant_keys_drop_store_numbers_and_punctuation(string description, string key) =>
        Assert.Equal(key, MoneyPatterns.MerchantKey(description));

    [Fact]
    public void Cadence_needs_three_evenly_spaced_dates()
    {
        Assert.Equal(Cadence.Weekly, MoneyPatterns.CadenceOf([D(11, 6), D(11, 13), D(11, 20)]));
        Assert.Equal(Cadence.Biweekly, MoneyPatterns.CadenceOf([D(11, 6), D(11, 20), D(12, 4)]));
        Assert.Equal(Cadence.Monthly, MoneyPatterns.CadenceOf([D(9, 30), D(10, 31), D(11, 30)]));
        Assert.Null(MoneyPatterns.CadenceOf([D(10, 1), D(11, 1)]));
        Assert.Null(MoneyPatterns.CadenceOf([D(10, 1), D(10, 12), D(11, 1)]));
    }

    // ---- repeating charges ---------------------------------------------------------------------

    [Fact]
    public void A_steady_monthly_charge_is_found_with_its_yearly_cost_and_next_date()
    {
        var s = Snap([Tx(D(9, 18), "Music streaming", 11.99m), Tx(D(10, 18), "Music streaming", 11.99m), Tx(D(11, 18), "Music streaming", 11.99m)],
            recurring: [new RecurringCharge("Music streaming", 11.99m, "Monthly", "Active", 11.99m, D(12, 18))]);

        var c = Assert.Single(MoneyPatterns.RepeatingCharges(s, Today));
        Assert.Equal(Cadence.Monthly, c.Cadence);
        Assert.Equal(143.88m, c.YearlyCost);
        Assert.Equal(D(12, 18), c.NextExpected);
        Assert.False(c.PriceChanged);
        Assert.Equal("Music streaming", c.TrackedAs);
    }

    [Fact]
    public void A_price_rise_and_a_missing_sheet_entry_are_flagged()
    {
        var s = Snap([Tx(D(9, 2), "CLOUDBOX STORAGE", 2.99m), Tx(D(10, 2), "CLOUDBOX STORAGE", 2.99m), Tx(D(11, 2), "CLOUDBOX STORAGE", 2.99m), Tx(D(12, 2), "CLOUDBOX STORAGE", 3.99m)]);

        var c = Assert.Single(MoneyPatterns.RepeatingCharges(s, Today));
        Assert.Equal(2.99m, c.PreviousAmount);
        Assert.Equal(3.99m, c.Amount);
        Assert.True(c.Untracked);
    }

    [Fact]
    public void Varying_amounts_stopped_charges_and_money_in_are_not_repeating()
    {
        var s = Snap([
            Tx(D(9, 6), "GREEN GROCER #12", 48m), Tx(D(10, 6), "GREEN GROCER #4", 91m), Tx(D(11, 6), "GREEN GROCER #12", 30m),
            Tx(D(6, 1), "Old gym", 40m), Tx(D(7, 1), "Old gym", 40m), Tx(D(8, 1), "Old gym", 40m),
            Tx(D(11, 20), "Payroll", 980m, "Income"), Tx(D(11, 27), "Payroll", 980m, "Income"), Tx(D(12, 4), "Payroll", 980m, "Income")]);

        Assert.Empty(MoneyPatterns.RepeatingCharges(s, Today));
    }

    // ---- unusual charges -----------------------------------------------------------------------

    [Fact]
    public void A_charge_far_above_the_usual_at_a_merchant_stands_out()
    {
        var s = Snap([Tx(D(9, 12), "Record shop", 28m), Tx(D(10, 12), "Record shop", 26m), Tx(D(11, 1), "Record shop", 30m), Tx(D(11, 29), "Record shop", 112m)]);

        var u = Assert.Single(MoneyPatterns.UnusualCharges(s, Today));
        Assert.Equal(UnusualKind.AboveUsualHere, u.Kind);
        Assert.Equal(28m, u.Usual);
        Assert.Equal("About 4 times what you usually pay here ($28.00)", u.Reason);
    }

    [Fact]
    public void A_first_large_charge_from_a_new_merchant_stands_out_once_the_sheet_has_history()
    {
        var history = Tx(D(8, 1), "Rent", 950m);
        var s = Snap([history, Tx(D(12, 1), "HARBOR AUTO REPAIR", 286.40m), Tx(D(12, 2), "New cafe", 12m)]);

        var u = Assert.Single(MoneyPatterns.UnusualCharges(s, Today));
        Assert.Equal(UnusualKind.FirstTimeHere, u.Kind);

        var young = Snap([Tx(D(11, 20), "Rent", 950m), Tx(D(12, 1), "HARBOR AUTO REPAIR", 286.40m)]);
        Assert.Empty(MoneyPatterns.UnusualCharges(young, Today)); // too little history to call anything new
    }

    [Fact]
    public void A_charge_far_above_its_category_stands_out()
    {
        var txs = Enumerable.Range(1, 5).Select(i => Tx(D(9, i * 3), $"Cafe {(char)('A' + i)}", 14m, category: "Dining out")).ToList();
        txs.Add(Tx(D(12, 5), "Steakhouse", 120m, category: "Dining out"));
        txs.Add(Tx(D(6, 1), "Start", 1m));

        var u = Assert.Single(MoneyPatterns.UnusualCharges(Snap(txs), Today));
        Assert.Equal(UnusualKind.AboveUsualCategory, u.Kind);
        Assert.Contains("your usual dining out charge", u.Reason);
    }

    [Fact]
    public void Old_charges_and_normal_ones_are_left_alone()
    {
        var s = Snap([Tx(D(6, 1), "Start", 1m), Tx(D(7, 1), "Big thing", 900m), Tx(D(12, 1), "Record shop", 28m)]);
        Assert.Empty(MoneyPatterns.UnusualCharges(s, Today));
    }

    // ---- cash flow ------------------------------------------------------------------------------

    private static readonly FinanceAccount Checking = new("Checking", "CU", "Checking", BalanceClass.Asset, 600m, Today, null);
    private static readonly FinanceAccount Card = new("Card", "Bank", "Credit card", BalanceClass.Liability, 412.60m, Today, null);

    [Fact]
    public void Forecast_adds_steady_pay_and_takes_out_unpaid_bills()
    {
        var s = Snap(
            [Tx(D(11, 20), "Payroll deposit", 980m, "Income"), Tx(D(11, 27), "Payroll deposit", 980m, "Income"), Tx(D(12, 4), "Payroll deposit", 980m, "Income")],
            accounts: [Checking, Card],
            bills: [
                new UpcomingBill(18, "Rent", 950m, D(12, 11), "Housing", "Active", false, "G"),
                new UpcomingBill(19, "Internet", 50m, D(12, 3), "Utility", "Active", true, "G"),
                new UpcomingBill(20, "Mystery", null, D(12, 20), null, "Active", false, "G"),
            ]);

        var f = MoneyPatterns.Forecast(s, Today);

        Assert.True(f.HasChecking);
        Assert.Equal(600m, f.Start);
        Assert.Equal(["Payroll deposit", "Rent", "Payroll deposit", "Payroll deposit", "Payroll deposit", "Payroll deposit"], f.Events.Select(e => e.Name));
        Assert.Equal(600m + 5 * 980m - 950m, f.End);
        Assert.Equal(412.60m, f.CardBalance);
        Assert.Equal(1, f.BillsWithoutAmount);
        Assert.False(f.GetsThin);
    }

    [Fact]
    public void Forecast_warns_when_checking_dips_below_zero_and_counts_late_bills_today()
    {
        var s = Snap([], accounts: [Checking], bills: [
            new UpcomingBill(18, "Rent", 950m, D(12, 1), "Housing", "Active", false, "G"),
            new UpcomingBill(19, "Phone", 45m, D(12, 22), null, "Active", false, "G")]);

        var f = MoneyPatterns.Forecast(s, Today);

        Assert.Equal(Today, f.Events[0].Date); // late rent lands today
        Assert.True(f.GoesNegative);
        Assert.Equal(-395m, f.Lowest); // 600 − 950 rent today − 45 phone
        Assert.Equal(D(12, 22), f.LowestOn);
    }

    [Fact]
    public void Forecast_uses_the_recurring_table_and_repeating_checking_payments_without_double_counting()
    {
        var txs = new[]
        {
            Tx(D(10, 3), "Internet", 50m), Tx(D(11, 3), "Internet", 50m), Tx(D(12, 3), "Internet", 50m),
            Tx(D(10, 18), "Music streaming", 11.99m, account: "Card"), Tx(D(11, 18), "Music streaming", 11.99m, account: "Card"), Tx(D(12, 18), "Music streaming", 11.99m, account: "Card"),
        };
        var s = Snap(txs, accounts: [Checking], recurring: [
            new RecurringCharge("Weekly investing", 15m, "Weekly", "Active", 65m, D(12, 14)),
            new RecurringCharge("Music streaming", 11.99m, "Monthly", "Active", 11.99m, D(12, 18)),
        ]);

        var f = MoneyPatterns.Forecast(s, new DateOnly(2026, 12, 9));

        Assert.Equal(4, f.Events.Count(e => e.Name == "Weekly investing" && e.Source == CashFlowSource.Recurring));
        Assert.Single(f.Events, e => e.Name == "Internet" && e.Source == CashFlowSource.Repeating && e.Date == D(1, 3, 2027));
        Assert.DoesNotContain(f.Events, e => e.Name == "Music streaming"); // paid on the card
    }

    [Fact]
    public void Without_a_checking_account_there_is_no_forecast()
    {
        Assert.False(MoneyPatterns.Forecast(Snap([]), Today).HasChecking);
    }

    // ---- spending against usual ------------------------------------------------------------------

    [Fact]
    public void This_month_is_compared_with_the_same_day_of_earlier_months()
    {
        var s = Snap([
            Tx(D(10, 1), "Rent", 950m, category: "Rent"), Tx(D(10, 5), "Cafe", 20m, category: "Dining out"), Tx(D(10, 20), "Cafe", 80m, category: "Dining out"),
            Tx(D(11, 1), "Rent", 950m, category: "Rent"), Tx(D(11, 6), "Cafe", 40m, category: "Dining out"),
            Tx(D(12, 1), "Rent", 950m, category: "Rent"), Tx(D(12, 4), "Steakhouse", 130m, category: "Dining out"), Tx(D(12, 5), "Cafe", 10m, category: "Dining out"),
            Tx(D(10, 3), "Pay", 3000m, "Income", "Paycheck"), Tx(D(11, 3), "Pay", 2000m, "Income", "Paycheck"),
        ]);

        var c = MoneyPatterns.SpendingVsUsual(s, Today);

        Assert.Equal(2, c.MonthsCompared);
        Assert.Equal(1090m, c.ThisMonth);
        Assert.Equal(980m, c.Usual); // (970 + 990) / 2: October's 20th-of-the-month cafe isn't counted
        var dining = c.Categories[0];
        Assert.Equal("Dining out", dining.Category);
        Assert.Equal(110m, dining.Difference);
        Assert.Equal("Steakhouse", dining.Biggest!.Description);
        Assert.Equal(0m, c.Categories.Single(p => p.Category == "Rent").Difference);
    }

    [Fact]
    public void Savings_rate_is_money_in_less_spending_for_recent_full_months()
    {
        var s = Snap([
            Tx(D(10, 1), "Rent", 1000m, category: "Rent"), Tx(D(10, 3), "Pay", 4000m, "Income", "Paycheck"),
            Tx(D(11, 1), "Rent", 1000m, category: "Rent"), Tx(D(11, 3), "Pay", 2000m, "Income", "Paycheck"),
        ]);

        var c = MoneyPatterns.SpendingVsUsual(s, Today);

        Assert.Equal([0.5m, 0.75m], c.SavingsRates.Select(r => r.Rate));
        Assert.Equal(0.625m, c.AverageSavingsRate);
    }

    [Fact]
    public void A_month_the_sheet_only_partly_covers_is_not_part_of_usual()
    {
        var s = Snap([Tx(D(11, 20), "Cafe", 50m, category: "Dining out"), Tx(D(12, 2), "Cafe", 10m, category: "Dining out")]);

        var c = MoneyPatterns.SpendingVsUsual(s, Today);

        Assert.Equal(0, c.MonthsCompared);
        Assert.Equal(0m, c.Usual);
    }
}
