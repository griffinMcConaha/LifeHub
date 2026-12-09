using LifeHub.Core.Finance;
using LifeHub.Tests.TestSupport;
using LifeHub.Web.Finance;

namespace LifeHub.Tests.Web;

public sealed class FinanceNotificationTests
{
    private static readonly FinanceSnapshot S = BudgetSheet.Parse(SampleBudgetWorkbook.Tabs, DateTimeOffset.UnixEpoch, "Sample");

    [Fact]
    public void Nudges_cover_bills_due_soon_and_the_categorize_inbox()
    {
        var today = new DateOnly(2026, 12, 9);
        var list = FinanceNotificationSource.Build(S, today);
        var due = FinanceViews.BillsDue(S, today, 3);
        Assert.Equal(due.Count + 1, list.Count);
        Assert.All(list.Take(due.Count), n => Assert.Equal("/finance/recurring", n.Href));
        Assert.EndsWith("to categorize", list[^1].Title, StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_to_say_means_no_nudges()
    {
        var empty = FinanceSnapshot.Empty("Sample", DateTimeOffset.UnixEpoch);
        Assert.Empty(FinanceNotificationSource.Build(empty, new DateOnly(2026, 12, 9)));
    }

    [Theory]
    [InlineData(983, true, "+$983.00")]
    [InlineData(64.18, false, "−$64.18")]
    public void Signed_amounts_never_rest_on_colour(decimal amount, bool moneyIn, string text) =>
        Assert.Equal(text, Cash.Signed(amount, moneyIn));

    [Theory]
    [InlineData(0, "Due today")]
    [InlineData(1, "Due tomorrow")]
    [InlineData(4, "Due in 4 days")]
    [InlineData(-2, "2 days late")]
    public void Due_dates_read_plainly(int days, string text)
    {
        var today = new DateOnly(2026, 12, 9);
        Assert.Equal(text, Cash.DueIn(today.AddDays(days), today));
    }
}
