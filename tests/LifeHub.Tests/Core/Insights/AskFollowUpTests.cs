using LifeHub.Core.Insights.Ask;

namespace LifeHub.Tests.Core.Insights;

/// <summary>Follow-ups in the Ask chat (decision 054): the last question, with only what the new one names changed.</summary>
public sealed class AskFollowUpTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);
    private static readonly AskContext Context = new(Today, ["Dining out", "Groceries", "Rent"], ["Mira Okafor"]);

    private static AskRequest Ask(string q, AskRequest previous)
    {
        var rules = AskRules.Parse(q, Context);
        return rules.Tool == AskTool.Help ? AskRules.FollowUp(q, previous, Context) ?? rules : rules;
    }

    private static readonly AskRequest DiningThisMonth = AskRules.Parse("how much did I spend on dining out this month?", Context);

    [Fact]
    public void A_new_period_keeps_the_question()
    {
        var r = Ask("and last month?", DiningThisMonth);
        Assert.Equal(AskTool.Spending, r.Tool);
        Assert.Equal("Dining out", r.Category);
        Assert.Equal(new DateOnly(2026, 11, 1), r.Range!.From);
    }

    [Fact]
    public void A_new_category_keeps_the_period()
    {
        var r = Ask("what about groceries?", DiningThisMonth);
        Assert.Equal(AskTool.Spending, r.Tool);
        Assert.Equal("Groceries", r.Category);
        Assert.Equal(DiningThisMonth.Range, r.Range);
    }

    [Fact]
    public void Compared_turns_on_the_comparison()
    {
        var r = Ask("compared to last month?", DiningThisMonth);
        Assert.True(r.Compare);
        Assert.Equal(DiningThisMonth.Range, r.Range); // the baseline after "to" is always the span before
    }

    [Fact]
    public void A_full_question_is_read_on_its_own()
    {
        var r = Ask("how did I sleep this week?", DiningThisMonth);
        Assert.Equal(AskTool.Sleep, r.Tool);
    }

    [Fact]
    public void Nothing_to_carry_over_stays_help()
    {
        Assert.Equal(AskTool.Help, Ask("what about groceries?", new AskRequest(AskTool.Sleep, AskDates.MonthOf(Today, Today))).Tool);
        Assert.Null(AskRules.FollowUp("and last month?", new AskRequest(AskTool.DraftTask, Title: "x"), Context));
        Assert.Null(AskRules.FollowUp("tell me a long story about something else entirely please", DiningThisMonth, Context));
    }
}
