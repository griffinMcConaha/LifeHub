using LifeHub.Core.Insights;
using LifeHub.Core.Insights.Ask;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Insights.Ask;
using LifeHub.Web.LifeOs;

namespace LifeHub.Tests.Core.Insights;

/// <summary>People, Journal and Study on Today, in the bell, the digest and Ask.</summary>
public sealed class AskLogsTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);   // a Wednesday
    private static readonly DateTime Now = new(2026, 12, 9, 15, 0, 0);
    private static readonly AskContext Context = new(Today, ["Groceries", "Dining out"], ["Mira Okafor"], ["Meditation"], ["Emergency fund"]);

    private static AskRequest Parse(string q) => AskRules.Parse(q, Context);

    private static DateTime Ago(int days) => Today.AddDays(-days).ToDateTime(new TimeOnly(9, 0));

    private static LifeOsLogData Logs() => new(
        People:
        [
            new Connection { Id = 1, Name = "Dana Lee", EveryDays = 30, LastContact = Today.AddDays(-40) },
            new Connection { Id = 2, Name = "Sam Ortiz", EveryDays = 14, LastContact = Today.AddDays(-3) },
            new Connection { Id = 3, Name = "Old friend", EveryDays = 14, Archived = true },
            new Connection { Id = 4, Name = "Priya", EveryDays = 90 },
        ],
        WaitingTasks:
        [
            new LifeTask { Title = "Contract draft", State = TaskState.Waiting, WaitingOn = "Dana", CreatedAt = Ago(10) },
            new LifeTask { Title = "Invoice", State = TaskState.Next, WaitingOn = "Dana", CreatedAt = Ago(2), DueDate = Today.AddDays(1) },
            new LifeTask { Title = "Keys", State = TaskState.Waiting, WaitingOn = "Landlord", CreatedAt = Ago(1) },
            new LifeTask { Title = "Done thing", State = TaskState.Done, WaitingOn = "Landlord", CreatedAt = Ago(30) },
        ],
        Decisions:
        [
            new DecisionEntry { Id = 1, Title = "Switch banks", Date = Today.AddDays(-90), ReviewOn = Today.AddDays(-1) },
            new DecisionEntry { Id = 2, Title = "New laptop", Date = Today.AddDays(-30), ReviewOn = Today.AddDays(20) },
            new DecisionEntry { Id = 3, Title = "Took the job", Date = Today.AddDays(-200), ReviewOn = Today.AddDays(-100), Verdict = DecisionVerdict.Good, ReviewedAt = Ago(90) },
        ],
        Wins:
        [
            new WorkWin { Id = 1, Title = "Shipped search", Date = Today.AddDays(-2), Tag = "Delivery", Impact = "Cut lookups by half" },
            new WorkWin { Id = 2, Title = "Mentored intern", Date = Today.AddDays(-20), Tag = "People" },
            new WorkWin { Id = 3, Title = "Fixed outage", Date = Today.AddDays(-40), Tag = "delivery" },
            new WorkWin { Id = 4, Title = "Last year", Date = new DateOnly(2025, 6, 1) },
        ],
        Cards:
        [
            new StudyCard { Id = 1, Deck = "Spanish", DueOn = Today, Box = 2 },
            new StudyCard { Id = 2, Deck = "Spanish", DueOn = Today.AddDays(-3), Box = 1 },
            new StudyCard { Id = 3, Deck = "SQL", DueOn = Today, Box = 3 },
            new StudyCard { Id = 4, Deck = "SQL", DueOn = Today.AddDays(5), Box = 5 },
        ]);

    private static AskData Data(LifeOsLogData? logs = null) => new(Today, Now, TimeZoneInfo.Utc, Logs: logs ?? Logs());

    // ---------- nudges ----------

    [Fact]
    public void Nudges_gather_what_is_due_today()
    {
        var n = LifeOsLogs.Nudges(Logs(), Today);
        Assert.True(n.Any);
        Assert.Equal([2, 1, 3], n.CardsDue.Select(c => c.Id));                      // oldest due first
        Assert.Equal(["Dana Lee", "Priya"], n.PeopleDue.Select(v => v.Connection.Name)); // never-talked counts as due; archived doesn't
        Assert.Equal(["Switch banks"], n.DecisionsDue.Select(d => d.Title));
        Assert.Equal(["Dana", "Landlord"], n.Waiting.Select(g => g.Person));
        Assert.Equal(3, n.WaitingTasks);
        Assert.False(LifeOsLogs.Nudges(LifeOsLogData.Empty, Today).Any);
    }

    [Fact]
    public void Due_cards_group_by_deck_biggest_first()
    {
        var cards = new[] { "SQL", "Spanish", "spanish", "Art" }.Select(d => new StudyCard { Deck = d });
        Assert.Equal([("Spanish", 2), ("Art", 1), ("SQL", 1)], LifeOsLogs.DueByDeck(cards));
    }

    // ---------- reading the question ----------

    [Theory]
    [InlineData("What am I waiting on?", AskTool.Waiting)]
    [InlineData("anything I need to follow up on", AskTool.Waiting)]
    [InlineData("Who should I reach out to?", AskTool.People)]
    [InlineData("who haven't I talked to in a while", AskTool.People)]
    [InlineData("who should I call this weekend", AskTool.People)]
    [InlineData("What were my wins this quarter?", AskTool.Wins)]
    [InlineData("what did I accomplish last month", AskTool.Wins)]
    [InlineData("any decisions to look back on?", AskTool.Decisions)]
    [InlineData("how many flash cards are due", AskTool.Study)]
    [InlineData("what should I study today", AskTool.Study)]
    public void People_journal_and_study_questions_are_recognised(string q, AskTool tool) =>
        Assert.Equal(tool, Parse(q).Tool);

    [Fact]
    public void Spending_on_people_is_still_spending()
    {
        Assert.Equal(AskTool.Spending, Parse("how much did I spend on dining out with friends this month").Tool);
        Assert.Equal(AskTool.Habits, Parse("did I meditate this week").Tool);
    }

    [Fact]
    public void Wins_read_their_span_and_default_to_three_months()
    {
        var q = Parse("What were my wins this quarter?");
        Assert.Equal(new DateOnly(2026, 10, 1), q.Range!.From);
        Assert.Equal(new DateOnly(2026, 12, 31), q.Range.To);
        var last = Parse("wins last quarter").Range!;
        Assert.Equal((new DateOnly(2026, 7, 1), new DateOnly(2026, 9, 30)), (last.From, last.To));
        Assert.Contains("Work wins", Parse("show my wins").Describe(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_model_can_pick_the_new_tools()
    {
        Assert.Equal(AskTool.Waiting, OllamaInterpreter.Read("""{"tool":"waiting","period":"none","compare":false}""", Context)!.Tool);
        Assert.Equal(AskTool.People, OllamaInterpreter.Read("""{"tool":"people","period":"none","compare":false}""", Context)!.Tool);
        Assert.Equal(AskTool.Decisions, OllamaInterpreter.Read("""{"tool":"decisions","period":"none","compare":false}""", Context)!.Tool);
        Assert.Equal(AskTool.Study, OllamaInterpreter.Read("""{"tool":"study","period":"none","compare":false}""", Context)!.Tool);
        var wins = OllamaInterpreter.Read("""{"tool":"wins","period":"this_month","compare":false}""", Context)!;
        Assert.Equal(AskTool.Wins, wins.Tool);
        Assert.Equal(new DateOnly(2026, 12, 1), wins.Range!.From);
    }

    // ---------- answers ----------

    [Fact]
    public void Waiting_names_who_and_how_long()
    {
        var a = AskAnswers.Answer(Parse("what am I waiting on"), Data());
        Assert.Equal("You're waiting on 2 people for 3 things. The oldest has waited 10 days.", a.Text);
        Assert.Equal("Dana: Contract draft", a.Details[0]);
        Assert.Equal("Dana: Invoice (expected tomorrow)", a.Details[1]);
        Assert.Equal("/lifeos/people", a.Href);
        Assert.Equal("You're not waiting on anyone right now.", AskAnswers.Waiting(Data(LifeOsLogData.Empty)).Text);
    }

    [Fact]
    public void People_says_who_is_due_and_who_is_next()
    {
        var a = AskAnswers.People(Data());
        Assert.Equal("Time to reach out to Dana Lee and Priya. Next up: Sam Ortiz, in 11 days.", a.Text);
        Assert.Equal(["Dana Lee: last talked 40 days ago", "Priya: not talked yet"], a.Details);
    }

    [Fact]
    public void Wins_count_the_span_and_name_the_usual_tags()
    {
        var a = AskAnswers.Answer(Parse("my wins this quarter"), Data());
        Assert.Equal("You logged 3 wins this quarter. Mostly Delivery and People.", a.Text);
        Assert.Equal("Dec 7: Shipped search (Cut lookups by half)", a.Details[0]);
        Assert.StartsWith("No work wins logged", AskAnswers.Answer(Parse("wins this week"), Data(LifeOsLogData.Empty)).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Decisions_say_what_is_ready_and_how_past_ones_went()
    {
        var a = AskAnswers.Decisions(Data());
        Assert.Equal("1 decision is ready to look back on: Switch banks. Of 1 decision looked back on: 1 good call.", a.Text);
        Assert.Equal("Switch banks: decided Sep 10, ready now", a.Details[0]);
        Assert.StartsWith("New laptop: look back", a.Details[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Study_counts_cards_due_by_deck()
    {
        Assert.Equal("3 cards due today: Spanish (2) and SQL (1). 1 of 4 are in the last box.", AskAnswers.Study(Data()).Text);
        var later = Logs() with { Cards = [new StudyCard { Deck = "SQL", DueOn = Today.AddDays(1) }] };
        Assert.Equal("No cards due today. The next is due tomorrow.", AskAnswers.Study(Data(later)).Text);
    }

    // ---------- the digest and the bell ----------

    [Fact]
    public void The_digest_mentions_people_journal_and_study()
    {
        var lines = WeeklyDigest.Write(new AskData(Today, Now, TimeZoneInfo.Utc, null, [], [], [], Logs: Logs())).Lines;
        Assert.Contains("Study: 3 cards due today.", lines);
        Assert.Contains("Time to reach out to Dana Lee and Priya.", lines);
        Assert.Contains("A decision is ready to look back on.", lines);
        Assert.DoesNotContain(lines, l => l.Contains("Switch banks", StringComparison.Ordinal) || l.Contains("Shipped search", StringComparison.Ordinal));
        Assert.Contains("Waiting on 2 people for 3 things.", lines);
        Assert.Contains("You logged 1 work win this week.", lines);

        var none = WeeklyDigest.Write(new AskData(Today, Now, TimeZoneInfo.Utc, null, [], [], [])).Lines;
        Assert.DoesNotContain(none, l => l.StartsWith("Study", StringComparison.Ordinal));
    }

    [Fact]
    public void The_bell_rings_for_people_decisions_and_cards_but_not_waiting()
    {
        var items = LifeOsLogsNotificationSource.Build(LifeOsLogs.Nudges(Logs(), Today));
        Assert.Equal(["2 people to reach out to", "A decision to look back on", "3 study cards due"], items.Select(i => i.Title));
        Assert.Equal(["/lifeos/people", "/lifeos/journal", "/lifeos/study"], items.Select(i => i.Href));
        Assert.Equal("Switch banks. How did it turn out?", items[1].Detail);
        Assert.Equal("In Spanish, SQL.", items[2].Detail);

        var one = Logs() with { People = [new Connection { Name = "Dana Lee", EveryDays = 30, LastContact = Today.AddDays(-31) }], Decisions = [], Cards = [] };
        var single = Assert.Single(LifeOsLogsNotificationSource.Build(LifeOsLogs.Nudges(one, Today)));
        Assert.Equal("Time to reach out to Dana Lee", single.Title);
        Assert.Equal("Last talked 31 days ago.", single.Detail);
        Assert.Empty(LifeOsLogsNotificationSource.Build(LifeOsLogs.Nudges(LifeOsLogData.Empty, Today)));
    }
}
