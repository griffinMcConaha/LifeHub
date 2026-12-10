using LifeHub.Core.Finance;
using LifeHub.Core.Insights;
using LifeHub.Core.Insights.Ask;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Insights.Ask;

namespace LifeHub.Tests.Core.Insights;

public sealed class AskTests
{
    // A Wednesday.
    private static readonly DateOnly Today = new(2026, 12, 9);
    private static readonly AskContext Context = new(Today, ["Dining out", "Groceries", "Entertainment & hobbies", "Rent"], ["Mira Okafor", "Ada Brightwater Quartet"]);

    // ---------- dates ----------

    [Theory]
    [InlineData("call mom tomorrow", "2026-12-10")]
    [InlineData("on Friday", "2026-12-11")]
    [InlineData("wednesday", "2026-12-16")]          // said on a Wednesday: next week's
    [InlineData("today", "2026-12-09")]
    [InlineData("the day after tomorrow", "2026-12-11")]
    [InlineData("in 3 days", "2026-12-12")]
    [InlineData("in two weeks", "2026-12-23")]
    [InlineData("Dec 12", "2026-12-12")]
    [InlineData("on the 3rd of December", "2027-12-03")]  // passed this year: next year's
    [InlineData("12/31", "2026-12-31")]
    [InlineData("2027-01-15", "2027-01-15")]
    public void Days_people_type_are_read(string text, string expected) =>
        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), AskDates.Day(text, Today));

    [Fact]
    public void No_day_named_is_null() => Assert.Null(AskDates.Day("call mom", Today));

    [Theory]
    [InlineData("at 9am", 9, 0)]
    [InlineData("5:30 pm", 17, 30)]
    [InlineData("at 5", 17, 0)]       // an afternoon hour without am/pm
    [InlineData("at 10", 10, 0)]
    [InlineData("at 18:45", 18, 45)]
    [InlineData("at noon", 12, 0)]
    [InlineData("12am", 0, 0)]
    [InlineData("in the morning", 9, 0)]
    public void Times_people_type_are_read(string text, int hour, int minute) =>
        Assert.Equal(new TimeOnly(hour, minute), AskDates.Time(text));

    [Theory]
    [InlineData("last month", "2026-11-01", "2026-11-30")]
    [InlineData("this week", "2026-12-07", "2026-12-13")]
    [InlineData("in October", "2026-10-01", "2026-10-31")]
    [InlineData("in March 2025", "2025-03-01", "2025-03-31")]
    [InlineData("the last 30 days", "2026-11-10", "2026-12-09")]
    [InlineData("this year", "2026-01-01", "2026-12-31")]
    public void Ranges_cover_whole_periods(string text, string from, string to)
    {
        var r = AskDates.Range(text, Today)!;
        Assert.Equal((DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture)), (r.From, r.To));
    }

    [Fact]
    public void A_lowercase_may_is_a_word_not_a_month() => Assert.Null(AskDates.Range("what may I have spent", Today));

    [Theory]
    [InlineData("call mom tomorrow at 5pm", "call mom")]
    [InlineData("renew the car registration on Friday", "renew the car registration")]
    [InlineData("take the bins out tonight", "take the bins out")]
    [InlineData("pay rent on Dec 1 at 9am.", "pay rent")]
    public void Drafted_titles_lose_their_date_words(string text, string expected) =>
        Assert.Equal(expected, AskDates.StripWhen(text, Today));

    // ---------- reading questions ----------

    [Theory]
    [InlineData("How much did I spend on dining out this month?", AskTool.Spending)]
    [InlineData("What's due today?", AskTool.TasksDue)]
    [InlineData("anything overdue?", AskTool.TasksDue)]
    [InlineData("How did I sleep this week?", AskTool.Sleep)]
    [InlineData("What bills are coming up?", AskTool.Bills)]
    [InlineData("what's my net worth", AskTool.NetWorth)]
    [InlineData("any reminders this week?", AskTool.Reminders)]
    [InlineData("How many records did I play last month?", AskTool.Plays)]
    [InlineData("what's the weather", AskTool.Help)]
    [InlineData("", AskTool.Help)]
    public void Questions_map_to_one_query(string question, AskTool tool) =>
        Assert.Equal(tool, AskRules.Parse(question, Context).Tool);

    [Fact]
    public void A_category_word_finds_its_budget_category()
    {
        var r = AskRules.Parse("how much on dining last month", Context);
        Assert.Equal(AskTool.Spending, r.Tool);
        Assert.Equal("Dining out", r.Category);
        Assert.Equal(new DateOnly(2026, 11, 1), r.Range!.From);
        Assert.Equal("Entertainment & hobbies", AskRules.MatchCategory("spent on hobbies", Context.Categories));
        Assert.Null(AskRules.MatchCategory("spent on stuff", Context.Categories));

        var rent = AskRules.Parse("how much went to rent this year", Context);
        Assert.Equal((AskTool.Spending, "Rent", "this year"), (rent.Tool, rent.Category, rent.Range!.Label));
    }

    [Fact]
    public void Plays_name_an_artist_from_the_library_but_not_a_period()
    {
        var r = AskRules.Parse("how often have I played mira okafor", Context);
        Assert.Equal(("Mira Okafor", (AskRange?)null), (r.Artist, r.Range));

        var month = AskRules.Parse("How many records did I play last month?", Context);
        Assert.Null(month.Artist);
        Assert.Equal("last month", month.Range!.Label);

        Assert.Equal("Someone Else", AskRules.Parse("have I listened to Someone Else lately", Context).Artist);
    }

    [Fact]
    public void Remind_me_drafts_a_reminder_with_its_date_and_time()
    {
        var r = AskRules.Parse("Remind me to call the dentist tomorrow at 9am", Context);
        Assert.Equal(new AskRequest(AskTool.DraftReminder, Title: "Call the dentist", Date: Today.AddDays(1), Time: new TimeOnly(9, 0)), r);
        // No day named: today.
        Assert.Equal(Today, AskRules.Parse("remind me to stretch at 4pm", Context).Date);
    }

    [Theory]
    [InlineData("Add a task to renew the car registration on Friday", "Renew the car registration", "2026-12-11")]
    [InlineData("add buy stamps to my list", "Buy stamps", null)]
    [InlineData("todo: pick up dry cleaning tomorrow", "Pick up dry cleaning", "2026-12-10")]
    public void Add_a_task_drafts_a_task(string question, string title, string? day)
    {
        var r = AskRules.Parse(question, Context);
        Assert.Equal(AskTool.DraftTask, r.Tool);
        Assert.Equal(title, r.Title);
        Assert.Equal(day is null ? null : DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture), r.Date);
    }

    // ---------- answers ----------

    private static readonly DateTime Now = new(2026, 12, 9, 15, 0, 0);

    private static FinanceTransaction Spend(DateOnly date, string category, decimal amount, string description = "x") =>
        new(0, date, description, amount, "Expense", category, null, null, false, true, null, amount, "Wants", null);

    private static AskData Data(FinanceSnapshot? money = null, IReadOnlyList<LifeTask>? tasks = null, IReadOnlyList<CheckIn>? checkIns = null) =>
        new(Today, Now, TimeZoneInfo.Utc, money, tasks, checkIns);

    [Fact]
    public void Spending_adds_up_the_month_and_compares_with_the_one_before()
    {
        var money = FinanceSnapshot.Empty("Test", DateTimeOffset.UnixEpoch) with
        {
            Transactions = [Spend(new(2026, 12, 2), "Dining out", 20.5m, "Noodle bar"), Spend(new(2026, 12, 5), "Dining out", 40m, "Pizza"),
                Spend(new(2026, 12, 6), "Groceries", 100m), Spend(new(2026, 11, 20), "Dining out", 75m)],
        };
        var a = AskAnswers.Spending(Data(money), AskDates.MonthOf(Today, Today), "Dining out");
        Assert.Equal("You spent $60.50 on Dining out this month, across 2 transactions. November was $75.00 (this month isn't over yet).", a.Text);
        Assert.Equal(["Pizza: $40.00 on Dec 5", "Noodle bar: $20.50 on Dec 2"], a.Details);
        Assert.Equal("/finance/transactions?category=Dining%20out&month=2026-12", a.Href);

        var all = AskAnswers.Spending(Data(money), AskDates.MonthOf(Today, Today), null);
        Assert.StartsWith("You spent $160.50 in total this month", all.Text);
        Assert.Equal("Groceries: $100.00", all.Details[0]);
    }

    [Fact]
    public void Money_questions_without_a_budget_sheet_say_so()
    {
        foreach (var tool in new[] { AskTool.Spending, AskTool.NetWorth, AskTool.Bills })
            Assert.StartsWith("Finance isn't connected", AskAnswers.Answer(new AskRequest(tool), Data()).Text);
    }

    [Fact]
    public void Tasks_today_count_due_planned_and_overdue()
    {
        LifeTask T(string title, DateOnly? due = null, DateOnly? planned = null, TaskState state = TaskState.Next) =>
            new() { Title = title, DueDate = due, PlannedFor = planned, State = state };
        var tasks = new[]
        {
            T("Pay rent", due: Today), T("Old thing", due: Today.AddDays(-3)), T("Write", planned: Today),
            T("Bill", due: Today.AddDays(1), planned: Today), T("Done one", due: Today, state: TaskState.Done), T("Later", due: Today.AddDays(5)),
        };
        var a = AskAnswers.Tasks(Data(tasks: tasks), new AskRange(Today, Today, "today"));
        Assert.Equal("1 task due and 2 planned today. 1 is overdue.", a.Text);
        Assert.Equal(["Old thing: overdue since Dec 6", "Pay rent: due today", "Write: planned today", "Bill: planned today, due tomorrow"], a.Details);
    }

    [Fact]
    public void Sleep_averages_the_nights_logged()
    {
        var nights = new[] { 6.5m, 8m, 7m }.Select((h, i) => new CheckIn { Date = Today.AddDays(-1 - i), SleepHours = h, SleepQuality = 3 }).ToList();
        var a = AskAnswers.Sleep(Data(checkIns: nights), new AskRange(Today.AddDays(-7), Today.AddDays(-1), "the last 7 nights"));
        Assert.Equal("You averaged 7.2 hours of sleep over 3 nights logged in the last 7 nights. Shortest: 6.5 hours on Tue Dec 8; longest: 8 hours on Mon Dec 7.", a.Text);
        Assert.Equal("Nights under 7 hours: 1 of 3", a.Details[0]);
        Assert.StartsWith("No sleep logged", AskAnswers.Sleep(Data(checkIns: []), new AskRange(Today, Today, "today")).Text);
    }

    [Fact]
    public void Drafts_carry_their_fields_and_nothing_else()
    {
        var a = AskAnswers.Answer(new AskRequest(AskTool.DraftReminder, Title: "Call", Date: Today, Time: new TimeOnly(9, 0)), Data());
        Assert.Equal(new AskDraft(AskDraftKind.Reminder, "Call", Today, new TimeOnly(9, 0)), a.Draft);
        var t = AskAnswers.Answer(new AskRequest(AskTool.DraftTask, Title: "Buy stamps", Time: new TimeOnly(9, 0)), Data());
        Assert.Equal(new AskDraft(AskDraftKind.Task, "Buy stamps", null, null), t.Draft);
        Assert.Null(AskAnswers.Answer(new AskRequest(AskTool.Sleep), Data(checkIns: [])).Draft);
    }

    // ---------- the model's reply ----------

    [Fact]
    public void A_model_reply_is_checked_against_what_exists()
    {
        var r = OllamaInterpreter.Read("""{"tool":"spending","period":"month","month":"2026-10","category":"dining OUT","artist":"","title":"","date":"","time":""}""", Context)!;
        Assert.Equal(AskTool.Spending, r.Tool);
        Assert.Equal("Dining out", r.Category);
        Assert.Equal(new DateOnly(2026, 10, 1), r.Range!.From);

        var made = OllamaInterpreter.Read("""{"tool":"spending","period":"this_month","category":"Yachts"}""", Context)!;
        Assert.Null(made.Category);

        var remind = OllamaInterpreter.Read("""{"tool":"draft_reminder","period":"none","title":"Call mom","date":"2026-12-10","time":"17:00"}""", Context)!;
        Assert.Equal((AskTool.DraftReminder, "Call mom", (DateOnly?)new DateOnly(2026, 12, 10), (TimeOnly?)new TimeOnly(17, 0)), (remind.Tool, remind.Title, remind.Date, remind.Time));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"tool":"delete_everything"}""")]
    [InlineData("""{"tool":"draft_task","title":""}""")]
    [InlineData("[1,2]")]
    public void A_model_reply_that_does_not_hold_together_is_dropped(string json) =>
        Assert.Null(OllamaInterpreter.Read(json, Context));

    [Fact]
    public void The_model_is_told_the_date_and_categories_and_nothing_else()
    {
        var prompt = OllamaInterpreter.SystemPrompt(Context);
        Assert.Contains("Wednesday, 2026-12-09", prompt, StringComparison.Ordinal);
        Assert.Contains("Dining out, Groceries", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("Mira Okafor", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void Requests_describe_themselves()
    {
        Assert.Equal("Spending on Dining out, this month", new AskRequest(AskTool.Spending, AskDates.MonthOf(Today, Today), "Dining out").Describe());
        Assert.Equal("Plays of Mira Okafor, all time", new AskRequest(AskTool.Plays, Artist: "Mira Okafor").Describe());
    }
}
