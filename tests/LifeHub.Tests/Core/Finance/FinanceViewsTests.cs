using LifeHub.Core.Finance;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.Finance;

public sealed class FinanceViewsTests
{
    private static readonly FinanceSnapshot S = BudgetSheet.Parse(SampleBudgetWorkbook.Tabs, DateTimeOffset.UnixEpoch, "Sample");
    private static readonly DateOnly Today = new(2026, 12, 9);

    [Fact]
    public void Month_totals_use_the_sheets_net_spending_so_refunds_and_transfers_count_as_the_sheet_says()
    {
        var dec = FinanceViews.Month(S, new DateOnly(2026, 12, 15));
        // 64.18 + 19.99 + 0 (transfer) + 41.02 - 15.00 (refund)
        Assert.Equal(110.19m, dec.Spent);
        Assert.Equal(("Essentials", 64.18m), (dec.BySection[0].Name, dec.BySection[0].Amount));
        Assert.Equal(("Uncategorized", 61.01m), (dec.BySection[1].Name, dec.BySection[1].Amount));
        Assert.Equal(0m, dec.MoneyIn);

        var nov = FinanceViews.Month(S, new DateOnly(2026, 11, 1));
        Assert.Equal(38.10m, nov.Spent);
        Assert.Equal(1200m, nov.MoneyIn);
    }

    [Fact]
    public void Net_worth_comes_from_todays_balances_against_the_last_snapshot()
    {
        var nw = FinanceViews.NetWorth(S);
        Assert.Equal(15500m, nw.Assets);
        Assert.Equal(5250.70m, nw.Liabilities);
        Assert.Equal(10249.30m, nw.NetWorth);
        Assert.Equal(749.30m, nw.ChangeSinceLastSnapshot);
        Assert.Equal(new DateOnly(2026, 11, 1), nw.LastSnapshotMonth);
        Assert.Equal(13500m, FinanceViews.CashOnHand(S));
    }

    [Fact]
    public void Bills_due_are_unpaid_active_and_within_the_window_including_past_due()
    {
        var due = FinanceViews.BillsDue(S, Today, 30);
        Assert.Equal(["Student loan", "Music streaming", "Rent"], due.Select(b => b.Name));
    }

    [Fact]
    public void Transactions_to_categorize_get_the_most_specific_matching_rule()
    {
        var queue = FinanceViews.ToCategorize(S);
        Assert.Equal(["Sunoco 2231", "CARD CO AUTOPAY PYMT", "STEAM PURCHASE"], queue.Select(c => c.Transaction.Description));
        Assert.Equal("Gas", queue[0].Suggestion!.Category); // case-insensitive
        Assert.Null(queue[1].Suggestion); // transfer rules carry no category
        Assert.Equal("Video games", queue[2].Suggestion!.Category); // longest pattern wins
    }

    [Fact]
    public void Open_review_items_hide_resolved_ones() =>
        Assert.Equal(2, FinanceViews.OpenReviewItems(S).Count);

    [Fact]
    public void Filters_combine_and_every_search_word_must_match()
    {
        Assert.Equal(2, FinanceViews.Filter(S, new TransactionFilter(Query: "sunoco")).Count);
        Assert.Single(FinanceViews.Filter(S, new TransactionFilter(Query: "sunoco 2231")));
        Assert.Equal(3, FinanceViews.Filter(S, new TransactionFilter(OnlyNeedsCategory: true)).Count);
        Assert.Equal(2, FinanceViews.Filter(S, new TransactionFilter(Account: "checking")).Count);
        Assert.Equal(5, FinanceViews.Filter(S, new TransactionFilter(Month: new DateOnly(2026, 12, 1))).Count);
    }

    [Fact]
    public void Recurring_cost_skips_inactive_charges() =>
        Assert.Equal(76.99m, FinanceViews.RecurringPerMonth(S));

    [Fact]
    public void Category_choices_match_the_kind_of_row()
    {
        var all = FinanceViews.Categories(S);
        var spending = FinanceViews.Categories(S, moneyIn: false);
        var income = FinanceViews.Categories(S, moneyIn: true);
        Assert.All(income, c => Assert.DoesNotContain(c, spending));
        Assert.Equal(all.Count, spending.Count + income.Count);
    }
}
