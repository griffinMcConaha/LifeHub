using LifeHub.Core.Finance;

namespace LifeHub.Tests.Core.Finance;

public sealed class AccountGroupsAndHistoryTests
{
    private static FinanceSnapshot With(IReadOnlyList<FinanceAccount>? accounts = null, IReadOnlyList<FinanceTransaction>? transactions = null) =>
        FinanceSnapshot.Empty("Test", DateTimeOffset.UnixEpoch) with { Accounts = accounts ?? [], Transactions = transactions ?? [] };

    private static FinanceAccount Account(string name, string type, BalanceClass c, decimal balance) => new(name, "Bank", type, c, balance, null, null);

    private static FinanceTransaction Tx(int row, string description, string? category, string type = "Expense", string? needWant = null) =>
        new(row, new DateOnly(2026, 12, row % 28 + 1), description, 20m, type, category, "Checking", needWant, false, true, null, null, null, null);

    [Fact]
    public void Accounts_group_by_kind_with_totals_and_hide_zero_balances()
    {
        var s = With([
            Account("Primary checking", "Checking", BalanceClass.Asset, 936.11m),
            Account("Venmo", "Cash wallet", BalanceClass.Asset, 790.44m),
            Account("Principal retirement", "Retirement", BalanceClass.Asset, 293.54m),
            Account("Apple Card", "Credit card", BalanceClass.Liability, 1203.42m),
            Account("Savor", "Credit card", BalanceClass.Liability, 190.02m),
            Account("Edfinancial", "Student loan", BalanceClass.Liability, 8090.25m),
            Account("Housing check", "Uncashed check", BalanceClass.Asset, 0m),
            Account("Discover", "Credit card", BalanceClass.Liability, 0m),
        ]);

        var groups = FinanceViews.AccountGroups(s, out var hidden);

        Assert.Equal(["Cash", "Investing", "Credit cards", "Loans"], groups.Select(g => g.Name));
        Assert.Equal(1726.55m, groups[0].Total);
        Assert.Equal("Primary checking", groups[0].Accounts[0].Name);
        Assert.True(groups[2].Owed);
        Assert.Equal(1393.44m, groups[2].Total);
        Assert.Equal(2, hidden);
    }

    [Fact]
    public void A_description_seen_before_suggests_its_usual_category()
    {
        var waiting = Tx(30, "Venmo cashout 12/09", null);
        var s = With(transactions: [Tx(1, "Venmo cashout", "Transfers", needWant: "Need"), Tx(2, "VENMO CASHOUT #4411", "Transfers", needWant: "Need"), Tx(3, "Venmo cashout", "Transfers"), waiting]);

        var suggestion = FinanceViews.FromHistory(s, waiting);

        Assert.NotNull(suggestion);
        Assert.Equal("Transfers", suggestion.Category);
        Assert.Equal("Need", suggestion.NeedWant);
        Assert.Equal("from past rows", suggestion.Confidence);
    }

    [Fact]
    public void One_past_row_or_a_split_history_suggests_nothing()
    {
        var waiting = Tx(30, "Target", null);
        Assert.Null(FinanceViews.FromHistory(With(transactions: [Tx(1, "Target", "Groceries"), waiting]), waiting));
        Assert.Null(FinanceViews.FromHistory(With(transactions: [Tx(1, "Target", "Groceries"), Tx(2, "Target", "Household"), Tx(3, "Target", "Gifts"), waiting]), waiting));
    }

    [Fact]
    public void Review_falls_back_to_history_when_no_rule_matches()
    {
        var waiting = Tx(30, "Sheetz 1234", null);
        var s = With(transactions: [Tx(1, "Sheetz 0001", "Gas"), Tx(2, "SHEETZ 0002", "Gas"), waiting]);

        var item = Assert.Single(FinanceViews.ToCategorize(s));
        Assert.Equal("Gas", item.Suggestion?.Category);
    }
}
