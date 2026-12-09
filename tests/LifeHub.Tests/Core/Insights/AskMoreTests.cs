using LifeHub.Core.Finance;
using LifeHub.Core.Insights.Ask;
using LifeHub.Core.LifeOs;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Infrastructure.Insights.Ask;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.Insights;

/// <summary>Habits, goals, the wishlist and comparisons.</summary>
public sealed class AskMoreTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);   // a Wednesday
    private static readonly DateTime Now = new(2026, 12, 9, 15, 0, 0);
    private static readonly AskContext Context = new(Today, ["Groceries", "Dining out"], ["Mira Okafor"], ["Meditation", "Read before bed", "Sleep by 11"], ["Emergency fund", "Read 20 books"]);

    private static AskRequest Parse(string q) => AskRules.Parse(q, Context);

    // ---------- reading the question ----------

    [Theory]
    [InlineData("how are my habits going?", AskTool.Habits, null)]
    [InlineData("did I meditate this week", AskTool.Habits, "Meditation")]
    [InlineData("how's my streak on read before bed", AskTool.Habits, "Read before bed")]
    [InlineData("how am I doing on my goals", AskTool.Goals, null)]
    [InlineData("how close am I to the emergency fund", AskTool.Goals, "Emergency fund")]
    [InlineData("am I on pace with the reading goal?", AskTool.Goals, "Read 20 books")]
    [InlineData("what's on my wishlist", AskTool.Wishlist, null)]
    [InlineData("how did I sleep this week", AskTool.Sleep, null)]
    public void Habits_goals_and_the_wishlist_are_recognised(string q, AskTool tool, string? name)
    {
        var r = Parse(q);
        Assert.Equal(tool, r.Tool);
        Assert.Equal(name, r.Name);
    }

    [Fact]
    public void A_price_limit_is_read_for_the_wishlist()
    {
        Assert.Equal(30m, Parse("anything on my wishlist under $30?").Under);
        Assert.Equal(25.5m, Parse("wish list records below 25.50").Under);
        Assert.Null(Parse("what's on my wishlist").Under);
    }

    [Fact]
    public void Comparisons_read_the_span_before_than()
    {
        var r = Parse("did I spend more on groceries this month than last month?");
        Assert.Equal(AskTool.Spending, r.Tool);
        Assert.True(r.Compare);
        Assert.Equal("Groceries", r.Category);
        Assert.Equal(new DateOnly(2026, 12, 1), r.Range!.From);
        Assert.Equal("Spending on Groceries, this month, against November", r.Describe());

        var sleep = Parse("sleep this week vs last week");
        Assert.Equal(AskTool.Sleep, sleep.Tool);
        Assert.True(sleep.Compare);
        Assert.Equal("last week", sleep.Range!.Previous().Label);

        Assert.False(Parse("how much did I spend on groceries this month").Compare);
    }

    [Fact]
    public void The_span_before_keeps_its_length()
    {
        var week = new AskRange(new(2026, 12, 7), new(2026, 12, 13), "this week");
        Assert.Equal(new AskRange(new(2026, 11, 30), new(2026, 12, 6), "last week"), week.Previous());
        Assert.Equal(new AskRange(new(2026, 11, 1), new(2026, 11, 30), "November"), AskDates.MonthOf(Today, Today).Previous());
        Assert.Equal("the 7 days before", new AskRange(Today.AddDays(-6), Today, "the last 7 days").Previous().Label);
    }

    [Fact]
    public void A_model_name_must_be_one_of_the_owners()
    {
        var r = OllamaInterpreter.Read("""{"tool":"habits","period":"this_week","name":"meditation","compare":false}""", Context)!;
        Assert.Equal("Meditation", r.Name);
        var made = OllamaInterpreter.Read("""{"tool":"goals","period":"none","name":"Buy a boat","compare":false}""", Context)!;
        Assert.Null(made.Name);
        var w = OllamaInterpreter.Read("""{"tool":"wishlist","period":"none","under":40,"compare":false}""", Context)!;
        Assert.Equal(40m, w.Under);
        var c = OllamaInterpreter.Read("""{"tool":"plays","period":"none","compare":true}""", Context)!;
        Assert.True(c.Compare);
        Assert.Equal(new DateOnly(2026, 12, 1), c.Range!.From);
        Assert.False(OllamaInterpreter.Read("""{"tool":"net_worth","period":"none","compare":true}""", Context)!.Compare);
    }

    // ---------- answers ----------

    private static AskData Data() => new(Today, Now, TimeZoneInfo.Utc);

    [Fact]
    public void Habits_are_counted_against_their_weekly_target()
    {
        Habit H(string name, int target, params int[] daysAgo)
        {
            var h = new Habit { Name = name, TargetPerWeek = target };
            h.Logs.AddRange(daysAgo.Select(d => new HabitLog { Date = Today.AddDays(-d) }));
            return h;
        }
        var habits = new[] { H("Meditation", 5, 0, 1, 2, 4, 6), H("Stretch", 7, 1, 3), H("Old", 3, 20) };
        var week = new AskRange(Today.AddDays(-6), Today, "the last 7 days");

        var all = AskAnswers.Habits(Data() with { Habits = habits }, week, null);
        Assert.Equal("1 of 3 habits on target in the last 7 days. Strongest: Meditation. Furthest behind: Old.", all.Text);
        Assert.Equal("Old: 0 days of 3 aimed for", all.Details[0]);

        var one = AskAnswers.Habits(Data() with { Habits = habits }, week, "Stretch");
        Assert.Equal("You did Stretch on 2 days in the last 7 days, 5 short of the target (7 a week).", one.Text);
        Assert.StartsWith("You aren't tracking", AskAnswers.Habits(Data() with { Habits = [] }, week, null).Text);
    }

    [Fact]
    public void Goals_report_progress_pace_and_finance_figures()
    {
        var books = new Goal { Name = "Read 20 books", Target = 20, Unit = "books", DueDate = new DateOnly(2026, 12, 30) };
        books.Entries.AddRange(Enumerable.Range(0, 14).Select(i => new GoalEntry { Date = new DateOnly(2026, 3, 1).AddDays(i * 10), Amount = 1 }));
        var fund = new Goal { Name = "Emergency fund", Target = 5000, FinanceGoal = "Emergency fund" };
        var money = FinanceSnapshot.Empty("Test", DateTimeOffset.UnixEpoch) with { Goals = [new("Emergency fund", 5000m, 3200m, 300m, null, null)] };
        var data = Data() with { Goals = [books, fund], Finance = money };

        var one = AskAnswers.Goals(data, "Read 20 books");
        Assert.Equal("Read 20 books: 14 of 20 books (70%), due Dec 30. 6 to go in 3 weeks, about 2 a week.", one.Text);

        var all = AskAnswers.Goals(data, null);
        Assert.Equal("2 goals: 0 reached, 2 in progress.", all.Text);
        Assert.Contains("Emergency fund: $3,200.00 of $5,000.00 (64%)", all.Details);
    }

    [Fact]
    public void The_wishlist_lists_priorities_and_prices()
    {
        Release R(string title, WishlistPriority priority, decimal? low)
        {
            var r = Build.Release(title, "Mira Okafor");
            r.WishlistEntries.Add(new WishlistEntry { Priority = priority, Release = r });
            if (low is { } l) r.PriceSnapshots.Add(new PriceSnapshot { Source = "discogs", Low = l, CheckedAt = new DateTime(2026, 12, 1) });
            return r;
        }
        var bought = R("Owned now", WishlistPriority.High, 5m);
        bought.WishlistEntries[0].BoughtAt = new DateTime(2026, 11, 1);
        var data = Data() with { Wishlist = [R("Night Shift", WishlistPriority.High, 42m), R("Tidewater", WishlistPriority.Low, 18.5m), R("Unpriced", WishlistPriority.Medium, null), bought] };

        var all = AskAnswers.Wishlist(data, null);
        Assert.Equal("3 records on your wishlist, 1 marked high priority. Cheapest listing: Tidewater from $18.50.", all.Text);
        Assert.Equal("Night Shift by Mira Okafor: listed from $42.00, high priority", all.Details[0]);

        var cheap = AskAnswers.Wishlist(data, 30m);
        Assert.Equal("1 record on your wishlist is listed under $30.00.", cheap.Text);
        Assert.StartsWith("Nothing on your wishlist is listed under $10.00", AskAnswers.Wishlist(data, 10m).Text);
    }

    [Fact]
    public void Comparisons_say_how_much_more_or_less()
    {
        FinanceTransaction Spend(DateOnly date, decimal amount) => new(0, date, "x", amount, "Expense", "Groceries", null, null, false, true, null, amount, "Needs", null);
        var money = FinanceSnapshot.Empty("Test", DateTimeOffset.UnixEpoch) with
        {
            Transactions = [Spend(new(2026, 12, 2), 120m), Spend(new(2026, 11, 10), 200m), Spend(new(2026, 12, 8), 30m), Spend(new(2026, 12, 1), 10m)],
        };
        var month = AskAnswers.Spending(Data() with { Finance = money }, AskDates.MonthOf(Today, Today), "Groceries", compare: true);
        Assert.EndsWith("November was $200.00, so $40.00 less with the month not over yet.", month.Text);

        var week = new AskRange(new(2026, 12, 7), new(2026, 12, 13), "this week");
        var w = AskAnswers.Spending(Data() with { Finance = money }, week, "Groceries", compare: true);
        Assert.EndsWith("Last week it was $130.00, so $100.00 less.", w.Text);

        var nights = new[] { (1, 8m), (2, 7m), (8, 6m), (9, 6m) }.Select(x => new CheckIn { Date = Today.AddDays(-x.Item1), SleepHours = x.Item2 }).ToList();
        var sleep = AskAnswers.Sleep(Data() with { CheckIns = nights }, new AskRange(Today.AddDays(-7), Today.AddDays(-1), "the last 7 nights"), compare: true);
        Assert.Equal("You averaged 7.5 hours of sleep over 2 nights logged in the last 7 nights. In the 7 days before it was 6 hours over 2 nights, so 1.5 hours more a night.", sleep.Text);
    }
}
