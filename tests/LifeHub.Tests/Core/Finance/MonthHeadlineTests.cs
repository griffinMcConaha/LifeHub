using LifeHub.Core.Finance;

namespace LifeHub.Tests.Core.Finance;

/// <summary>Decision 081: what the Finance page leads with.</summary>
public sealed class MonthHeadlineTests
{
    private static readonly DateOnly Today = new(2026, 12, 21);

    private static FinanceSnapshot With(params SheetFigure[] figures) =>
        FinanceSnapshot.Empty("Test", DateTimeOffset.UnixEpoch) with { Figures = figures, DashboardMonth = new DateOnly(Today.Year, Today.Month, 1) };

    [Fact]
    public void The_sheets_own_tiles_give_whats_left_the_plan_and_the_pace()
    {
        var h = MonthHeadline.For(With(
            new SheetFigure("Left to spend", "$358", "$33/day for the 11 days left"),
            new SheetFigure("Spent so far", "$1,962", "$703 under plan"),
            new SheetFigure("Checking after bills", "$375", "Covers the card bills due")), Today);

        Assert.Equal(703m, h.LeftToSpend);
        Assert.Equal(358m, h.DiscretionaryLeft);
        Assert.Equal(2665m, h.Plan);
        Assert.Equal(11, h.DaysLeft);
        Assert.Equal(375m, h.CheckingAfterBills);
        // $1,962 of $2,665 is 74%, and 21 of 31 days is 68%: within a tenth of an even pace.
        Assert.Equal(PaceStatus.OnTrack, h.Status);
        Assert.Equal(703m / 11, h.PerDay);
    }

    [Fact]
    public void Spending_well_ahead_of_an_even_pace_or_past_the_plan_says_so()
    {
        var ahead = MonthHeadline.For(With(new SheetFigure("Spent so far", "$2,400", "$265 under plan")), new DateOnly(2026, 12, 10));
        var over = MonthHeadline.For(With(new SheetFigure("Spent so far", "$2,800", "$135 over plan")), Today);

        Assert.Equal(PaceStatus.Ahead, ahead.Status);
        Assert.Equal(PaceStatus.Over, over.Status);
        Assert.Equal(2665m, over.Plan);
        Assert.Equal(-135m, over.LeftToSpend);
    }

    [Fact]
    public void Without_a_dashboard_tab_there_is_no_plan_only_whats_been_spent()
    {
        var h = MonthHeadline.For(With(), Today);

        Assert.Equal(PaceStatus.NoPlan, h.Status);
        Assert.Null(h.LeftToSpend);
        Assert.Null(h.Plan);
    }

    [Fact]
    public void Cash_balances_more_than_a_week_old_are_flagged()
    {
        var s = With() with
        {
            Accounts =
            [
                new FinanceAccount("Primary checking", "Bank", "Checking", BalanceClass.Asset, 500m, new DateOnly(2026, 12, 1), null),
                new FinanceAccount("Bank savings", "Bank", "Savings", BalanceClass.Asset, 5000m, new DateOnly(2026, 12, 20), null),
                new FinanceAccount("Student loan", "Servicer", "Student loan", BalanceClass.Liability, 8000m, new DateOnly(2026, 11, 1), null),
            ],
        };

        Assert.Equal(new DateOnly(2026, 12, 1), MonthHeadline.StaleBalancesSince(s, Today));
        Assert.Null(MonthHeadline.StaleBalancesSince(s, new DateOnly(2026, 12, 5)));
    }

    [Fact]
    public void A_closed_selected_month_keeps_its_period_and_separates_discretionary_from_overall()
    {
        var s = With(new("Spent so far", "$1,200", "$200 over plan"), new("Left to spend", "($450)", "Month complete"))
            with { DashboardMonth = new DateOnly(2026, 12, 1) };
        var h = MonthHeadline.For(s, new DateOnly(2027, 1, 1));
        Assert.Equal(new DateOnly(2026, 12, 1), h.Month);
        Assert.Equal(-200m, h.LeftToSpend);
        Assert.Equal(-450m, h.DiscretionaryLeft);
        Assert.Equal(h.Plan - h.Spent, h.LeftToSpend);
        Assert.Equal(PaceStatus.Over, h.Status);
        Assert.True(h.IsComplete); Assert.False(h.IsCurrentMonth);
        Assert.Equal(0, h.DaysLeft); Assert.Equal(1d, h.MonthElapsed); Assert.Null(h.PerDay);
    }

    [Fact]
    public void An_unknown_summary_period_uses_only_current_dated_transactions_without_guessing_a_plan()
    {
        var month = new DateOnly(2027, 1, 1);
        var s = With(new("Spent so far", "$1,200", "$200 over plan"), new("Left to spend", "($450)", null)) with
        {
            DashboardMonth = null,
            Transactions = [new FinanceTransaction(1, month, "Example purchase", 20m, "Expense", "Food", "Checking", null, false, true, month, 20m, "Essentials", null)]
        };
        var h = MonthHeadline.For(s, month);
        Assert.Equal(month, h.Month); Assert.Equal(20m, h.Spent);
        Assert.Null(h.Plan); Assert.Null(h.LeftToSpend); Assert.Null(h.DiscretionaryLeft);
        Assert.True(h.PeriodUnknown);
    }

    [Fact]
    public void Discretionary_balance_cannot_supply_a_missing_overall_plan()
    {
        var h = MonthHeadline.For(With(new("Spent so far", "$1,200", "No plan note"), new("Left to spend", "($450)", null)), Today);
        Assert.Equal(1200m, h.Spent); Assert.Null(h.Plan); Assert.Null(h.LeftToSpend);
        Assert.Equal(-450m, h.DiscretionaryLeft); Assert.Equal(PaceStatus.NoPlan, h.Status);
    }

    [Fact]
    public void The_selected_month_label_is_required_and_read_dates_are_not_reporting_months()
    {
        Assert.Equal(new DateOnly(2026, 12, 1), BudgetSheet.ReportingMonth([
            ["As of Jan 1, 2027"], ["Month ▸", "December 2026"]]));
        Assert.Null(BudgetSheet.ReportingMonth([["As of Jan 1, 2027"], ["LEFT TO SPEND", "$200"]]));
        Assert.Null(BudgetSheet.ReportingMonth([["Month ▸", "not a date"]]));
    }
}
