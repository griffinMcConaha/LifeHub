using LifeHub.Core.Finance;

namespace LifeHub.Tests.Core.Finance;

public class FinanceReviewTests
{
    [Theory]
    [InlineData(1000, 250, 100, 750, 8)]
    [InlineData(1000, 1100, 100, 0, 0)]
    [InlineData(1000, 250, 0, 750, null)]
    [InlineData(1000, 250, -50, 750, null)]
    public void Goal_runway_uses_only_remaining_target_and_positive_contributions(decimal target, decimal allocated, decimal plan, decimal remaining, int? months)
    {
        var r = FinanceReview.Runway(new("House", target, allocated, plan, "Active", null));
        Assert.Equal(remaining, r.Remaining);
        Assert.Equal(months, r.Months);
    }

    [Fact]
    public void A_failed_source_produces_no_actions_from_empty_figures()
    {
        Assert.Empty(FinanceReview.Actions(FinanceSnapshot.Empty("Sheet", DateTimeOffset.UtcNow, "Unavailable"), new(2026, 12, 31)));
    }
}

public class LongerForecastTests
{
    [Theory]
    [InlineData(false, 3, 700)]
    [InlineData(true, 2, 800)]
    public void One_bill_occurrence_does_not_hide_the_following_months(bool paid, int expectedPayments, decimal expectedEnd)
    {
        var today = new DateOnly(2026, 12, 31);
        var snapshot = FinanceSnapshot.Empty("Sheet", DateTimeOffset.UtcNow) with
        {
            Accounts = [new("Checking", "Bank", "Checking", BalanceClass.Asset, 1000, today, null)],
            Bills = [new(5, "Rent", 100, new(2027, 1, 1), "Housing", "Active", paid, "G")],
            RecurringCharges = [new("Rent", 100, "Monthly", "Active", 100, new(2027, 1, 1))],
        };
        var f = MoneyPatterns.Forecast(snapshot, today, 90);
        Assert.Equal(expectedPayments, f.Events.Count);
        Assert.Equal(expectedEnd, f.End);
        Assert.Single(f.Events, e => e.Date == new DateOnly(2027, 2, 1));
        Assert.Single(f.Events, e => e.Date == new DateOnly(2027, 3, 1));
    }
}

public class StoppedForecastTests
{
    [Fact]
    public void An_inactive_recurring_entry_prevents_past_charges_reintroducing_it_into_the_forecast()
    {
        var today = new DateOnly(2026, 12, 31);
        var transactions = Enumerable.Range(0, 3).Select(i => new FinanceTransaction(i + 5, new DateOnly(2026, 10, 15).AddMonths(i), "Cloud storage", 10, "Expense", "Subscription", "Checking", null, true, true, null, 10, null, null)).ToList();
        var snapshot = FinanceSnapshot.Empty("Sheet", DateTimeOffset.UtcNow) with
        {
            Transactions = transactions,
            Accounts = [new("Checking", "Bank", "Checking", BalanceClass.Asset, 1000, today, null)],
            RecurringCharges = [new("Cloud storage", 10, "Monthly", "Inactive", 10, new(2027, 1, 15))],
        };
        Assert.Empty(MoneyPatterns.RepeatingCharges(snapshot, today));
        Assert.Empty(MoneyPatterns.Forecast(snapshot, today, 90).Events);
    }
}
