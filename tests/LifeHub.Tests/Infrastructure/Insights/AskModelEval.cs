using System.Diagnostics;
using System.Globalization;
using LifeHub.Core.Insights.Ask;
using LifeHub.Infrastructure.Insights.Ask;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit.Abstractions;

namespace LifeHub.Tests.Infrastructure.Insights;

/// <summary>
/// A set of everyday questions with the lookup each should map to, for judging Ask's local model
/// (decision 063). The set itself is checked on every run; asking a real model happens only when
/// LIFEHUB_ASK_EVAL_URL is an Ollama address, for example after pulling a model on a PC:
///
///     LIFEHUB_ASK_EVAL_URL=http://localhost:11434 dotnet test --filter AskModelEval --logger "console;verbosity=detailed"
///
/// LIFEHUB_ASK_EVAL_MODEL picks the model (default qwen3.5:4b), LIFEHUB_ASK_EVAL_TIMEOUT the
/// seconds per question (default 120, so slow answers are timed rather than cut off) and
/// LIFEHUB_ASK_EVAL_MIN the share that must be right (default 0.8). It prints every question with
/// what the model made of it and how long it took. Speed on another machine says little about the
/// server: Settings › Ask › Try a question times the model there.
/// </summary>
public sealed class AskModelEval(ITestOutputHelper output)
{
    public const string UrlVariable = "LIFEHUB_ASK_EVAL_URL";

    private static readonly DateOnly Today = new(2026, 12, 9); // a Wednesday

    /// <summary>What Ask would know about a typical owner. Only these names go into the prompt.</summary>
    public static readonly AskContext Context = new(
        Today,
        ["Groceries", "Dining out", "Gas", "Rent", "Utilities", "Coffee", "Entertainment", "Shopping", "Car insurance"],
        ["Radiohead", "Taylor Swift", "Mira Okafor"],
        ["Meditation", "Read before bed", "Gym"],
        ["Emergency fund", "Read 20 books"]);

    /// <summary>
    /// One question and the lookup it should map to. Only the parts given are checked; Period is
    /// the label LifeHub shows for the span ("last month", "this week").
    /// </summary>
    public sealed record Case(
        string Question,
        AskTool Tool,
        string? Period = null,
        string? Category = null,
        AskCollectionFact? Fact = null,
        string? Kind = null,
        string? Name = null,
        string? Title = null);

    /// <summary>
    /// Everyday questions (the kinds decision 057 counted) and loose ways of asking them, the ones
    /// the rules are most likely to hand to the model.
    /// </summary>
    public static readonly IReadOnlyList<Case> Questions =
    [
        // Money
        new("how much did I spend on groceries last month", AskTool.Spending, "last month", "Groceries"),
        new("what did I blow on takeout last week", AskTool.Spending, "last week", "Dining out"),
        new("how much have I dropped at restaurants this month", AskTool.Spending, "this month", "Dining out"),
        new("did I spend more on coffee this month than last", AskTool.Spending, Category: "Coffee"),
        new("how much did I put in the tank last month", AskTool.Spending, "last month", "Gas"),
        new("what's my net worth", AskTool.NetWorth),
        new("am I richer than I was", AskTool.NetWorth),
        new("what bills are coming up", AskTool.Bills),
        new("anything I need to pay this week", AskTool.Bills, "this week"),
        new("what's left in the bank", AskTool.Accounts),
        new("how much is on my credit card", AskTool.Accounts),
        new("how much did work pay me last month", AskTool.Income, "last month"),
        new("what did I earn this year", AskTool.Income, "this year"),
        new("what subscriptions am I paying for", AskTool.Subscriptions),
        new("which charges repeat every month", AskTool.Subscriptions),

        // Day to day
        new("what's on my plate today", AskTool.TasksDue, "today"),
        new("what am I on the hook for tomorrow", AskTool.TasksDue, "tomorrow"),
        new("is tomorrow busy", AskTool.Agenda, "tomorrow"),
        new("am I free friday", AskTool.Agenda),
        new("when is my dentist appointment", AskTool.Agenda),
        new("what reminders do I have coming up", AskTool.Reminders),
        new("how was my rest this week", AskTool.Sleep, "this week"),
        new("have I been sleeping ok", AskTool.Sleep),

        // Habits, goals, people, work
        new("how are my habits going", AskTool.Habits),
        new("have I kept up with the gym", AskTool.Habits, Name: "Gym"),
        new("how close am I to the emergency fund", AskTool.Goals, Name: "Emergency fund"),
        new("am I on track with my goals", AskTool.Goals),
        new("who am I waiting to hear back from", AskTool.Waiting),
        new("who should I catch up with", AskTool.People),
        new("what did I get done at work last week", AskTool.Wins, "last week"),
        new("what decisions should I look back on", AskTool.Decisions),
        new("any flash cards to review", AskTool.Study),

        // Music and the collection
        new("how big is my vinyl stash", AskTool.Collection, Fact: AskCollectionFact.Count, Kind: "records"),
        new("how many CDs have I got", AskTool.Collection, Fact: AskCollectionFact.Count, Kind: "CDs"),
        new("what's my collection worth", AskTool.Collection, Fact: AskCollectionFact.Value),
        new("what's the priciest record I have", AskTool.Collection, Fact: AskCollectionFact.MostValuable),
        new("which records have I never spun", AskTool.Collection, Fact: AskCollectionFact.NotPlayed),
        new("how much Radiohead have I listened to this month", AskTool.Plays, "this month"),
        new("what's on my wishlist under 30 bucks", AskTool.Wishlist),
        new("who has my records right now", AskTool.Loans),

        // Drafts
        new("remind me to call mom tomorrow at 6pm", AskTool.DraftReminder, Title: "call mom"),
        new("add a task to renew my license", AskTool.DraftTask, Title: "renew my license"),

        // Not something Ask looks up
        new("tell me a joke", AskTool.Help),
        new("what's the weather like", AskTool.Help),
    ];

    /// <summary>Whether the model's reading matches what the question should map to.</summary>
    public static bool Matches(Case expected, AskRequest? got)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (got is null || got.Tool != expected.Tool) return false;
        static bool Same(string? want, string? have) => want is null || string.Equals(want, have, StringComparison.OrdinalIgnoreCase);
        return Same(expected.Period, got.Range?.Label)
            && Same(expected.Category, got.Category)
            && (expected.Fact is null || expected.Fact == got.Fact)
            && Same(expected.Kind, got.Kind)
            && Same(expected.Name, got.Name)
            && (expected.Title is null || got.Title?.Contains(expected.Title, StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    public void The_question_set_is_complete_and_its_answers_are_readable()
    {
        Assert.True(Questions.Count >= 40);
        Assert.Equal(Questions.Count, Questions.Select(q => q.Question).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        // Every lookup the model can pick is covered at least once.
        Assert.Empty(Enum.GetValues<AskTool>().Except(Questions.Select(q => q.Tool)));
        // Names it should pick are ones the model is actually shown.
        foreach (var q in Questions)
        {
            if (q.Category is { } c) Assert.Contains(c, Context.Categories);
            if (q.Name is { } n) Assert.Contains(n, Context.HabitNames.Concat(Context.GoalNames));
        }
    }

    [Theory]
    // The short replies the model is now asked for: the query and only the fields that apply.
    [InlineData("""{"tool":"spending","period":"last_month","category":"groceries"}""", 0)]
    [InlineData("""{"tool":"net_worth"}""", 5)]
    [InlineData("""{"tool":"calendar","period":"tomorrow"}""", 17)]
    [InlineData("""{"tool":"habits","name":"gym"}""", 24)]
    [InlineData("""{"tool":"collection","fact":"count","kind":"records"}""", 32)]
    [InlineData("""{"tool":"draft_reminder","title":"call mom","date":"2026-12-10","time":"18:00"}""", 40)]
    [InlineData("""{"tool":"help"}""", 42)]
    public void Short_replies_read_as_the_expected_lookup(string reply, int index)
    {
        var expected = Questions[index];
        Assert.True(Matches(expected, OllamaInterpreter.Read(reply, Context)), expected.Question);
    }

    [AskModelEvalFact]
    public async Task A_real_model_maps_the_questions_to_their_lookups()
    {
        var url = Environment.GetEnvironmentVariable(UrlVariable)!;
        var model = Environment.GetEnvironmentVariable("LIFEHUB_ASK_EVAL_MODEL") is { Length: > 0 } m ? m : OllamaRequest.DefaultModel;
        var timeout = int.TryParse(Environment.GetEnvironmentVariable("LIFEHUB_ASK_EVAL_TIMEOUT"), out var t) ? t : 120;
        var min = double.TryParse(Environment.GetEnvironmentVariable("LIFEHUB_ASK_EVAL_MIN"), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 0.8;

        using var factory = new RealFactory();
        var interpreter = new OllamaInterpreter(factory,
            Options.Create(new AskOptions { OllamaUrl = url, Model = model, TimeoutSeconds = timeout }), NullLogger<OllamaInterpreter>.Instance);
        var status = await interpreter.StatusAsync(CancellationToken.None);
        Assert.True(status.State == ModelState.Ready, $"{model} isn't ready at {url}: {status.State} {status.Problem}");

        // The first question also loads the model, so it is timed on its own.
        var load = Stopwatch.StartNew();
        await interpreter.InterpretAsync("hello", Context, CancellationToken.None);
        output.WriteLine($"{model}: first question, including loading, {load.Elapsed.TotalSeconds:0.0} s");

        var right = 0;
        var seconds = new List<double>();
        foreach (var q in Questions)
        {
            var watch = Stopwatch.StartNew();
            var got = await interpreter.InterpretAsync(q.Question, Context, CancellationToken.None);
            seconds.Add(watch.Elapsed.TotalSeconds);
            var ok = Matches(q, got);
            if (ok) right++;
            output.WriteLine($"{(ok ? "ok  " : "MISS")} {watch.Elapsed.TotalSeconds,5:0.0} s  {q.Question}  ->  {got?.Describe() ?? "(no answer)"}{(ok ? "" : $"  [wanted {q.Tool}{(q.Period is null ? "" : ", " + q.Period)}{(q.Category is null ? "" : ", " + q.Category)}]")}");
        }

        seconds.Sort();
        var share = (double)right / Questions.Count;
        output.WriteLine($"{model}: {right} of {Questions.Count} right ({share:P0}); median {seconds[seconds.Count / 2]:0.0} s, slowest {seconds[^1]:0.0} s, {seconds.Count(s => s > 30)} over Ask's 30 s default.");
        Assert.True(share >= min, $"{model} got {share:P0} right, below {min:P0}.");
    }

    private sealed class RealFactory : IHttpClientFactory, IDisposable
    {
        private readonly HttpClient _client = new() { Timeout = Timeout.InfiniteTimeSpan };
        public HttpClient CreateClient(string name) => _client;
        public void Dispose() => _client.Dispose();
    }
}

/// <summary>Runs only when <see cref="AskModelEval.UrlVariable"/> names an Ollama server.</summary>
public sealed class AskModelEvalFactAttribute : FactAttribute
{
    public AskModelEvalFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(AskModelEval.UrlVariable)))
            Skip = $"Set {AskModelEval.UrlVariable} to an Ollama address to ask a real model.";
    }
}
