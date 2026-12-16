using LifeHub.Core.Calendar;
using LifeHub.Core.Finance;
using LifeHub.Core.Insights.Ask;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.Insights.Ask;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.Insights;

/// <summary>Stores, accounts, the collection and the calendar (decision 057).</summary>
public sealed class AskLookupTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);   // a Wednesday
    private static readonly AskContext Context = new(Today,
        ["Groceries", "Dining out", "Subscriptions", "Entertainment & hobbies"], ["Mira Okafor", "The Lantern Choir"],
        ["Meditation", "Read before bed"], ["Emergency fund", "Read 20 books"],
        ["COSTCO WHSE #1042", "TRADER JOE S #552", "SINGAPORE AIR", "Corner Coffee"],
        ["Everyday Checking", "High-yield savings", "Roth IRA", "Rewards card", "Student loan"],
        ["Jazz", "Hip Hop", "Rock"], ["Blue Hour", "Tidewater"]);

    private static AskRequest Parse(string q) => AskRules.Parse(q, Context);

    // ---------- the right lookup ----------

    [Theory]
    [InlineData("How many records do I own?", AskTool.Collection)]
    [InlineData("how many CDs do I have", AskTool.Collection)]
    [InlineData("Do I own Blue Hour?", AskTool.Collection)]
    [InlineData("What's my collection worth?", AskTool.Collection)]
    [InlineData("what's my most valuable record", AskTool.Collection)]
    [InlineData("what records did I add this month", AskTool.Collection)]
    [InlineData("Which records haven't I played in a while?", AskTool.Collection)]
    [InlineData("which records still need grading", AskTool.Collection)]
    [InlineData("how many jazz records do I have", AskTool.Collection)]
    [InlineData("how many records did I play last month", AskTool.Plays)]
    [InlineData("how many times have I played Mira Okafor", AskTool.Plays)]
    [InlineData("How much is in checking?", AskTool.Accounts)]
    [InlineData("how much is in my savings account", AskTool.Accounts)]
    [InlineData("how much do I owe on my credit card", AskTool.Accounts)]
    [InlineData("how much cash do I have", AskTool.Accounts)]
    [InlineData("what's my Roth balance", AskTool.Accounts)]
    [InlineData("what's my net worth", AskTool.NetWorth)]
    [InlineData("how much is in my emergency fund", AskTool.Goals)]
    [InlineData("how much did I make last month", AskTool.Income)]
    [InlineData("what subscriptions do I pay for", AskTool.Subscriptions)]
    [InlineData("how much did I spend on subscriptions last month", AskTool.Spending)]
    [InlineData("How much did I spend at Costco?", AskTool.Spending)]
    [InlineData("what did I buy at costco last month", AskTool.Spending)]
    [InlineData("What's on my calendar tomorrow?", AskTool.Agenda)]
    [InlineData("am I free Thursday", AskTool.Agenda)]
    [InlineData("what do I have going on this weekend", AskTool.Agenda)]
    [InlineData("when is my dentist appointment", AskTool.Agenda)]
    [InlineData("what's happening this week", AskTool.Agenda)]
    [InlineData("What bills are coming up?", AskTool.Bills)]
    [InlineData("do I have any tasks due tomorrow", AskTool.TasksDue)]
    [InlineData("any reminders coming up", AskTool.Reminders)]
    public void Everyday_questions_reach_the_right_lookup(string q, AskTool tool) => Assert.Equal(tool, Parse(q).Tool);

    [Fact]
    public void Books_read_are_a_goal_or_habit_not_a_count_of_the_shelf() => Assert.NotEqual(AskTool.Collection, Parse("how many books have I read").Tool);

    [Fact]
    public void Examples_shown_in_the_chat_are_all_understood() =>
        Assert.All(AskAnswers.Examples, e => Assert.NotEqual(AskTool.Help, Parse(e).Tool));

    [Theory]
    [InlineData("How much did I spend at Costco?", "Costco", null, null)]
    [InlineData("how much did I spend at trader joe's last month", "Trader Joe's", null, null)]
    [InlineData("how much did I spend on coffee", "Coffee", null, null)]
    [InlineData("how much did I spend on parking", null, null, "parking")]
    [InlineData("how much have I spent at the Amoeba this year", "Amoeba", null, null)]
    [InlineData("how much did I spend on groceries at Costco", "Costco", null, null)]
    [InlineData("how much did I spend on dining out", null, "Dining out", null)]
    [InlineData("did I spend more this month than last month", null, null, null)]
    [InlineData("how much did I spend compared to last month", null, null, null)]
    [InlineData("how much did I spend on average", null, null, null)]
    [InlineData("how much did I spend at all this week", null, null, null)]
    public void Stores_categories_and_unknown_things_are_told_apart(string q, string? store, string? category, string? unmatched)
    {
        var r = Parse(q);
        Assert.Equal((AskTool.Spending, store, category, unmatched), (r.Tool, r.Merchant, r.Category, r.Unmatched));
    }

    [Fact]
    public void Stores_match_the_way_a_bank_writes_them()
    {
        Assert.True(AskLookups.IsAt("TRADER JOE S #552", "Trader Joe's"));
        Assert.True(AskLookups.IsAt("The GAP 221", "gap"));
        Assert.False(AskLookups.IsAt("SINGAPORE AIR", "gap"));
        Assert.Equal("Corner Coffee", Parse("how much did I spend on corner coffee").Merchant);
    }

    [Theory]
    [InlineData("how many CDs do I have", "CDs", null, null)]
    [InlineData("how many jazz records do I have", "records", "Jazz", null)]
    [InlineData("how many hip-hop albums do I own", "albums", "Hip Hop", null)]
    [InlineData("how many records by Mira Okafor do I have", "records", null, "Mira Okafor")]
    [InlineData("how many records by Nobody Known do I have", "records", null, "Nobody Known")]
    public void Counting_reads_the_format_genre_and_artist(string q, string kind, string? genre, string? artist)
    {
        var r = Parse(q);
        Assert.Equal((AskCollectionFact.Count, kind, genre, artist), (r.Fact, r.Kind, r.Genre, r.Artist));
    }

    [Theory]
    [InlineData("Do I own Blue Hour?", "Blue Hour")]
    [InlineData("do i already have tidewater on vinyl", "Tidewater")]
    [InlineData("do I own Kind of Blue", "Kind of Blue")]
    [InlineData("is Kind of Blue in my collection?", "Kind of Blue")]
    public void Looking_for_one_title(string q, string title)
    {
        var r = Parse(q);
        Assert.Equal((AskTool.Collection, AskCollectionFact.Find, title), (r.Tool, r.Fact, r.Name));
    }

    [Fact]
    public void One_named_day_is_read_as_that_day()
    {
        var friday = Parse("am I free on Friday?").Range!;
        Assert.Equal((new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 11), "on Friday"), (friday.From, friday.To, friday.Label));
        Assert.Equal(new DateOnly(2026, 12, 11), Parse("what's due Friday").Range!.From);
        var date = Parse("what's on my calendar Dec 12").Range!;
        Assert.Equal((new DateOnly(2026, 12, 12), 1), (date.From, date.Days));
        var weekend = Parse("what's happening this weekend").Range!;
        Assert.Equal((new DateOnly(2026, 12, 12), 2), (weekend.From, weekend.Days));
        Assert.Equal(31, Parse("what's happening in December").Range!.Days);
    }

    [Fact]
    public void Follow_ups_keep_the_lookup()
    {
        AskRequest Next(string first, string then) => AskRules.FollowUp(then, Parse(first), Context)!;
        Assert.Equal("Costco", Next("how much did I spend on groceries this month", "what about Costco?").Merchant);
        Assert.Null(Next("how much did I spend at Costco this month", "and groceries?").Merchant);
        Assert.Equal("savings", Next("how much is in checking", "and savings?").Name);
        Assert.Equal("CDs", Next("how many records do I own", "and CDs?").Kind);
        Assert.Equal(new DateOnly(2026, 12, 11), Next("what's on my calendar tomorrow", "and Friday?").Range!.From);
    }

    // ---------- when the model may step in ----------

    [Fact]
    public void Only_loosely_placed_questions_can_be_moved_by_the_model()
    {
        Assert.True(AskRules.IsLoose("tell me about my records", new AskRequest(AskTool.Plays)));
        Assert.False(AskRules.IsLoose("how many records did I play", new AskRequest(AskTool.Plays)));
        Assert.False(AskRules.IsLoose("how much did I spend", new AskRequest(AskTool.Spending)));

        var plays = new AskRequest(AskTool.Plays, AskDates.MonthOf(Today, Today));
        var owned = new AskRequest(AskTool.Collection);
        Assert.Equal((owned, true), AskService.Combine(plays, owned, loose: true));
        Assert.Equal((plays, false), AskService.Combine(plays, owned));
        Assert.Equal((plays, false), AskService.Combine(plays, new AskRequest(AskTool.Help), loose: true));
        Assert.Equal((plays, false), AskService.Combine(plays, new AskRequest(AskTool.DraftTask, Title: "Records"), loose: true));
        Assert.False(AskService.NeedsModel(Parse("how much did I spend at Costco"), Context));
        Assert.Null(AskService.Combine(Parse("how much did I spend on takeout"), new AskRequest(AskTool.Spending, Category: "Dining out")).Request.Unmatched);
    }

    [Fact]
    public void The_model_can_pick_the_new_lookups_but_not_invent_an_artist()
    {
        var r = OllamaInterpreter.Read("""{"tool":"collection","fact":"newest","kind":"records","period":"this_month","artist":"Somebody"}""", Context)!;
        Assert.Equal((AskTool.Collection, AskCollectionFact.Newest, "records", (string?)null), (r.Tool, r.Fact, r.Kind, r.Artist));
        Assert.Null(OllamaInterpreter.Read("""{"tool":"collection","kind":"all"}""", Context)!.Kind);
        Assert.Equal("tomorrow", OllamaInterpreter.Read("""{"tool":"calendar","period":"tomorrow"}""", Context)!.Range!.Label);
        Assert.Equal("this month", OllamaInterpreter.Read("""{"tool":"income","period":"none"}""", Context)!.Range!.Label);
        var prompt = OllamaInterpreter.SystemPrompt(Context);
        Assert.DoesNotContain("COSTCO", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("Everyday Checking", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("Blue Hour", prompt, StringComparison.Ordinal);
    }

    // ---------- answers ----------

    private static AskData Data() => new(Today, new DateTime(2026, 12, 9, 15, 0, 0), TimeZoneInfo.Utc);

    private static FinanceTransaction Row(DateOnly date, string description, decimal amount, string type = "Expense", string? category = "Groceries") =>
        new(0, date, description, amount, type, category, null, null, false, true, null, type == "Expense" ? amount : 0, null, null);

    private static readonly FinanceSnapshot Budget = FinanceSnapshot.Empty("Test", DateTimeOffset.UnixEpoch) with
    {
        Transactions = [Row(new(2026, 12, 2), "COSTCO WHSE #1042", 80m), Row(new(2026, 12, 5), "Corner Coffee", 5m, category: "Dining out"),
            Row(new(2026, 11, 20), "TRADER JOE S #552", 31.5m), Row(new(2026, 11, 3), "COSTCO WHSE #1042", 60m),
            Row(new(2026, 12, 4), "Payroll", 980m, "Income", null)],
        Accounts = [new("Everyday Checking", null, "Checking", BalanceClass.Asset, 1200m, new(2026, 12, 8), null), new("Nest egg", null, "HYSA", BalanceClass.Asset, 5000m, null, null),
            new("Rewards card", null, "Credit card", BalanceClass.Liability, 300m, null, null), new("Student loan", null, "Student loan", BalanceClass.Liability, 6000m, null, null)],
        RecurringCharges = [new("Phone", 45m, "Monthly", "Active", 45m, new(2026, 12, 10)), new("Old gym", 30m, "Monthly", "Inactive", 30m, null)],
    };

    private static string Money(string q) => AskAnswers.Answer(Parse(q), Data() with { Finance = Budget }).Text;

    [Fact]
    public void Money_answers_add_up_the_right_rows()
    {
        var costco = AskAnswers.Answer(Parse("how much did I spend at Costco this month"), Data() with { Finance = Budget });
        Assert.Equal("You spent $80.00 at Costco this month, across 1 transaction. November was $60.00 (this month isn't over yet).", costco.Text);
        Assert.Equal("/finance/transactions?q=Costco&month=2026-12", costco.Href);

        var joes = AskAnswers.Answer(Parse("how much did I spend at Trader Joe's this month"), Data() with { Finance = Budget });
        Assert.Equal("Nothing spent at Trader Joe's this month. The last time was Nov 20, $31.50.", joes.Text);
        Assert.Equal("/finance/transactions?q=trader%20joe", joes.Href);

        Assert.StartsWith("I couldn't find a category or store for “parking”, so here's everything. You spent $85.00 in total", Money("how much did I spend on parking"));
        Assert.Equal("Everyday Checking has $1,200.00, as of Dec 8.", Money("how much is in checking?"));
        Assert.Equal("Nest egg has $5,000.00.", Money("what's my savings balance"));
        Assert.Equal("You owe $6,300.00 across 2 accounts.", Money("how much do I owe"));
        Assert.Equal("$980.00 came in this month, across 1 deposit. The month isn't over yet.", Money("how much did I make this month"));
        Assert.Equal("1 recurring charge, about $45.00 a month in all.", Money("what subscriptions do I have"));
        Assert.StartsWith("Finance isn't connected", AskAnswers.Answer(Parse("how much is in checking"), Data()).Text);
    }

    private static IReadOnlyList<LibraryTile> Shelf()
    {
        static Release R(string title, string artist, string genre, ReleaseFormat format, DateTime added, int copies = 1, params DateTime[] plays)
        {
            var r = Build.Release(title, artist, groupId: title);
            r.Format = format;
            r.Year = 1979;
            r.Genres.Add(new ReleaseGenre { Release = r, Genre = new Genre { Name = genre } });
            for (var i = 0; i < copies; i++)
            {
                var c = Build.Copy(added: added);
                c.Release = r;
                r.Copies.Add(c);
            }
            r.Plays.AddRange(plays.Select(p => new Play { PlayedAt = p }));
            return r;
        }
        var blue = R("Blue Hour", "Mira Okafor", "Jazz", ReleaseFormat.Vinyl, new(2026, 12, 3), 2, new DateTime(2026, 2, 1, 12, 0, 0));
        blue.PriceSnapshots.Add(new PriceSnapshot { Source = "discogs", Currency = "USD", Low = 20m, CheckedAt = new DateTime(2026, 12, 1) });
        blue.Copies[1].MediaCondition = null;
        return LibraryTiles.Build(
        [
            blue, R("Tidewater", "Mira Okafor", "Jazz", ReleaseFormat.CD, new(2026, 1, 5)),
            R("Lanterns", "The Lantern Choir", "Rock", ReleaseFormat.Vinyl, new(2026, 5, 5), 1, new DateTime(2026, 12, 1, 12, 0, 0)),
        ]);
    }

    [Theory]
    [InlineData("how many records do I own", "You own 2 records, 3 copies in all.")]
    [InlineData("how many CDs do I have", "You own 1 CD.")]
    [InlineData("how many jazz records do I have", "You own 1 Jazz record, 2 copies in all.")]
    [InlineData("how many records by Nobody Known do I have", "You don't have any records by Nobody Known in your library.")]
    [InlineData("do I own Tidewater", "Yes: Tidewater by Mira Okafor, CD (1979).")]
    [InlineData("do I own Kind of Blue", "No, I can't find “Kind of Blue” in your library.")]
    [InlineData("what records did I add this month", "You added 2 records this month.")]
    [InlineData("which records need grading", "1 of 3 copies still needs grading.")]
    [InlineData("which records haven't I played in a while", "1 of 2 records has no plays logged in the last 6 months.")]
    [InlineData("what's my collection worth", "Roughly $20.00 for the 1 graded copy with Discogs prices. 3 more aren't counted: no grade or no price.")]
    [InlineData("what's my most valuable record", "Your most valuable is Blue Hour by Mira Okafor: $20.00, by Discogs prices. 2 more aren't counted: no grade or no price.")]
    public void Collection_answers_count_what_is_on_the_shelf(string q, string answer) =>
        Assert.Equal(answer, AskAnswers.Answer(Parse(q), Data() with { Library = Shelf() }).Text);

    [Fact]
    public void Calendar_answers_list_the_day_and_find_one_thing()
    {
        static CalendarEntry E(DateOnly d, TimeOnly? at, string title, EntryKind kind = EntryKind.Block, bool done = false) => new(d, at, at, title, kind, "x", null, "/x", done);
        var data = Data() with
        {
            Agenda = [E(new(2026, 12, 10), null, "Phone", EntryKind.Bill), E(new(2026, 12, 10), new(9, 30), "Standup"), E(new(2026, 12, 10), null, "Old", done: true),
                E(new(2026, 12, 17), new(14, 0), "Dentist checkup", EntryKind.Reminder)],
        };
        string Ask(string q) => AskAnswers.Answer(Parse(q), data).Text;
        var tomorrow = AskAnswers.Answer(Parse("what's on my calendar tomorrow"), data);
        Assert.Equal("2 things on your calendar tomorrow.", tomorrow.Text);
        Assert.Equal(["Bill: Phone", "Standup at 9:30 AM"], tomorrow.Details);
        Assert.Equal("Nothing is on your LifeHub calendar on Friday.", Ask("am I free on Friday"));
        // Wednesday: Monday's entry is behind us, so only what's left counts.
        var week = data with { Agenda = [E(new(2026, 12, 7), null, "Gone by"), .. data.Agenda] };
        Assert.Equal("2 things left on your calendar this week.", AskAnswers.Answer(Parse("what's happening this week"), week).Text);
        Assert.Equal("Dentist checkup is on Thursday, Dec 17 at 2:00 PM.", Ask("when is my dentist appointment"));
        Assert.Equal("Nothing called “haircut” is on your LifeHub calendar in the next 6 months.", Ask("when is my next haircut"));
    }
}
