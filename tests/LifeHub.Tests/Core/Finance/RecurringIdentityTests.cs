using LifeHub.Core.Finance;

namespace LifeHub.Tests.Core.Finance;

public sealed class RecurringIdentityTests
{
    [Theory]
    [InlineData(10, 20, 1)]
    [InlineData(10, 10, 2)]
    public void An_unscoped_stop_suppresses_only_an_unambiguous_charge(decimal first, decimal second, int remaining)
    {
        var today = new DateOnly(2027, 1, 1);
        var transactions = new[] { (Account: "Checking", Amount: first), (Account: "Other checking", Amount: second) }
            .SelectMany((a, i) => Enumerable.Range(0, 3).Select(n => new FinanceTransaction(i * 3 + n + 5,
                new DateOnly(2026, 10 + n, 15), "Cloud storage", a.Amount, "Expense", "Subscription", a.Account,
                "Want", true, true, null, a.Amount, "Discretionary", null))).ToList();
        var snapshot = FinanceSnapshot.Empty("Test", DateTimeOffset.UnixEpoch) with
        {
            Transactions = transactions,
            Accounts = [new("Checking", "Bank", "Checking", BalanceClass.Asset, 1000, today, null), new("Other checking", "Bank", "Checking", BalanceClass.Asset, 1000, today, null)],
            RecurringCharges = [new("Cloud storage", first, "Monthly", "Inactive", first, today.AddDays(14))],
        };
        var inferred = MoneyPatterns.RepeatingCharges(snapshot, today);
        Assert.Equal(remaining, inferred.Count);
        Assert.All(inferred, charge => Assert.True(charge.Untracked));
        var actions = FinanceReview.Actions(snapshot, today).Where(a => a.Key.StartsWith("recurring:", StringComparison.Ordinal)).ToList();
        Assert.Equal(remaining, actions.Count);
        Assert.Equal(remaining, actions.Select(a => a.Key).Distinct().Count());
        var forecast = MoneyPatterns.Forecast(snapshot, today, 30);
        Assert.Equal(remaining, forecast.Events.Count);
        Assert.Contains(forecast.Events, e => e.Amount == -second);
    }

    [Fact]
    public void A_scoped_stop_preserves_the_other_account_even_at_the_same_price()
    {
        var today = new DateOnly(2027, 1, 1);
        var snapshot = FinanceSnapshot.Empty("Test", DateTimeOffset.UnixEpoch) with
        {
            Transactions = new[] { "Checking", "Other checking" }.SelectMany((account, i) => Enumerable.Range(0, 3)
                .Select(n => new FinanceTransaction(i * 3 + n + 5, new(2026, 10 + n, 15), "Cloud storage", 10,
                    "Expense", "Subscription", account, "Want", true, true, null, 10, "Discretionary", null))).ToList(),
            RecurringCharges = [new("Cloud storage", 10, "Monthly", "Inactive", 10, today.AddDays(14)) { Account = "Checking" }],
        };
        Assert.Equal("Other checking", Assert.Single(MoneyPatterns.RepeatingCharges(snapshot, today)).Account);
    }

    [Fact]
    public void Stopping_one_product_does_not_suppress_another_sharing_a_merchant_word()
    {
        var today = new DateOnly(2027, 1, 1);
        var snapshot = FinanceSnapshot.Empty("Test", DateTimeOffset.UnixEpoch) with
        {
            Transactions = Enumerable.Range(0, 3).Select(n => new FinanceTransaction(n + 5, new(2026, 10 + n, 15),
                "Cloud video", 10, "Expense", "Subscription", "Checking", "Want", true, true, null, 10, "Discretionary", null)).ToList(),
            RecurringCharges = [new("Cloud storage", 10, "Monthly", "Inactive", 10, today.AddDays(14))],
        };
        Assert.Single(MoneyPatterns.RepeatingCharges(snapshot, today));
    }
}
