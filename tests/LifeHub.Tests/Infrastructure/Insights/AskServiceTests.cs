using System.Net;
using System.Text;
using LifeHub.Core.Insights.Ask;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.Insights.Ask;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.Insights;

public sealed class AskServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc));
    private readonly Model _model = new();

    public void Dispose() => _db.Dispose();

    private (AskService Ask, LifeOsService Life, ReminderService Reminders) Build(bool demo = false, string? ollamaUrl = null)
    {
        var options = Options.Create(new LifeHubOptions { Demo = demo });
        var life = new LifeOsService(_db, new PlatformSettings(_db, options, _clock), _clock);
        var reminders = new ReminderService(_db, _clock);
        var finance = new FinanceStore(new SampleFinanceSource(_clock), new FinanceOptions(), _clock);
        var model = new OllamaInterpreter(new Factory(_model), Options.Create(new AskOptions { OllamaUrl = ollamaUrl, Model = "test-model" }), NullLogger<OllamaInterpreter>.Instance);
        return (new AskService(model, life, reminders, finance, new LibraryQueries(_db), options), life, reminders);
    }

    [Fact]
    public async Task Without_a_model_the_rules_answer_from_the_database()
    {
        var (ask, life, _) = Build();
        await life.AddTaskAsync("Pay rent", null, life.Today);
        var result = await ask.AskAsync("what's planned today?");
        Assert.False(result.ByModel);
        Assert.False(ask.UsesModel);
        Assert.Equal(AskTool.TasksDue, result.Request.Tool);
        Assert.Equal("1 planned today.", result.Answer.Text);
        Assert.Empty(_model.Bodies);
    }

    [Fact]
    public async Task The_model_picks_the_query_and_LifeHub_answers_it()
    {
        _model.Reply = """{"tool":"tasks_due","period":"today","month":"","category":"","artist":"","title":"","date":"","time":""}""";
        var (ask, life, _) = Build(ollamaUrl: "http://ollama:11434");
        await life.AddTaskAsync("Pay rent", null, life.Today);

        var result = await ask.AskAsync("what am I on the hook for");
        Assert.True(result.ByModel);
        Assert.Equal("1 planned today.", result.Answer.Text);

        var sent = Assert.Single(_model.Bodies);
        Assert.Equal("http://ollama:11434/api/chat", _model.Uris[0].ToString());
        Assert.Contains("what am I on the hook for", sent, StringComparison.Ordinal);
        Assert.Contains("\"model\":\"test-model\"", sent, StringComparison.Ordinal);
        // A sized body, not a chunked stream: some proxies in front of Ollama refuse chunked requests.
        Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(sent), _model.Lengths[0]);
        // The task itself never goes to the model; only the question does.
        Assert.DoesNotContain("Pay rent", sent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_model_is_kept_loaded_told_not_to_think_and_asked_for_a_short_reply()
    {
        _model.Reply = """{"tool":"sleep","period":"this_week"}""";
        var (ask, _, _) = Build(ollamaUrl: "http://ollama:11434");
        await ask.AskAsync("how was my rest");

        var sent = System.Text.Json.Nodes.JsonNode.Parse(Assert.Single(_model.Bodies))!;
        Assert.Equal(-1, sent["keep_alive"]!.GetValue<int>());
        Assert.False(sent["think"]!.GetValue<bool>());
        Assert.Equal(OllamaInterpreter.MaxReplyTokens, sent["options"]!["num_predict"]!.GetValue<int>());
        // Only the query is required, so the model can leave out the fields a question doesn't use.
        Assert.Equal("""["tool"]""", sent["format"]!["required"]!.ToJsonString());
        Assert.Contains("leave every other field out", sent["messages"]![0]!["content"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("-1", "-1")]
    [InlineData(" 300 ", "300")]
    [InlineData("10m", "\"10m\"")]
    [InlineData("1h30m", "\"1h30m\"")]
    [InlineData("forever", "-1")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Keep_alive_goes_as_seconds_a_duration_or_not_at_all(string? setting, string? json) =>
        Assert.Equal(json, OllamaRequest.KeepAlive(setting)?.ToJsonString());

    [Fact]
    public void Ask_and_the_photo_reader_default_to_the_same_model()
    {
        Assert.Equal("qwen3.5:4b", new AskOptions().Model);
        Assert.Equal(new AskOptions().Model, new LifeHub.Infrastructure.MediaVault.Photos.PhotoReaderOptions().Model);
        Assert.Equal("-1", new AskOptions().KeepAlive);
        Assert.Equal("-1", new LifeHub.Infrastructure.MediaVault.Photos.PhotoReaderOptions().KeepAlive);
    }

    [Fact]
    public async Task A_failing_or_unsure_model_falls_back_to_the_rules()
    {
        var (ask, _, _) = Build(ollamaUrl: "http://ollama:11434");
        _model.Status = HttpStatusCode.InternalServerError;
        var failed = await ask.AskAsync("remind me to stretch at 4pm");
        Assert.False(failed.ByModel);
        Assert.Equal(AskTool.DraftReminder, failed.Request.Tool);

        _model.Status = HttpStatusCode.OK;
        _model.Reply = """{"tool":"help"}""";
        var shrug = await ask.AskAsync("how did I sleep this week");
        Assert.False(shrug.ByModel);
        Assert.Equal(AskTool.Sleep, shrug.Request.Tool);

        _model.Reply = "nonsense";
        Assert.False((await ask.AskAsync("what's due")).ByModel);
    }

    [Fact]
    public async Task Questions_the_rules_understand_never_go_to_the_model()
    {
        _model.Reply = """{"tool":"spending","period":"this_month"}""";
        var (ask, life, _) = Build(ollamaUrl: "http://ollama:11434");
        await life.AddTaskAsync("Pay rent", null, life.Today);

        var result = await ask.AskAsync("what's planned today?");

        Assert.False(result.ByModel);
        Assert.Equal(AskTool.TasksDue, result.Request.Tool);
        Assert.Empty(_model.Bodies);
    }

    [Fact]
    public void The_model_only_fills_in_what_the_rules_could_not()
    {
        var context = new AskContext(new DateOnly(2026, 12, 10), ["Dining Out", "Groceries"], []);
        var november = new AskRange(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), "November");
        var rules = new AskRequest(AskTool.Spending, november);

        // A spending question without a category: the model's category is added, the rules' period kept.
        Assert.True(AskService.NeedsModel(rules, context));
        var (filled, byModel) = AskService.Combine(rules, new AskRequest(AskTool.Spending, null, "Dining Out"));
        Assert.True(byModel);
        Assert.Equal((november, "Dining Out"), (filled.Range, filled.Category));

        // Anything else the rules read stands, whatever the model says.
        var reminder = new AskRequest(AskTool.DraftReminder, Title: "Take out the trash", Date: new DateOnly(2026, 12, 11), Time: new TimeOnly(19, 0));
        Assert.False(AskService.NeedsModel(reminder, context));
        Assert.Equal((reminder, false), AskService.Combine(reminder, new AskRequest(AskTool.Reminders)));

        // Where the rules found nothing, the model's reading is used, unless it found nothing too.
        var help = new AskRequest(AskTool.Help);
        Assert.Equal((AskTool.Plays, true), (AskService.Combine(help, new AskRequest(AskTool.Plays)).Request.Tool, AskService.Combine(help, new AskRequest(AskTool.Plays)).ByModel));
        Assert.Equal((help, false), AskService.Combine(help, new AskRequest(AskTool.Help)));
        Assert.Equal((help, false), AskService.Combine(help, null));
        // "tell me a joke" → a bare spending guess is not an answer.
        Assert.Equal((help, false), AskService.Combine(help, new AskRequest(AskTool.Spending)));
        Assert.True(AskService.Combine(help, new AskRequest(AskTool.Spending, null, "Rent")).ByModel);
    }

    [Fact]
    public async Task The_public_demo_never_calls_a_model()
    {
        var (ask, _, _) = Build(demo: true, ollamaUrl: "http://ollama:11434");
        Assert.False(ask.UsesModel);
        await ask.AskAsync("what's due today");
        Assert.Empty(_model.Bodies);
    }

    [Fact]
    public async Task Sample_figures_outside_the_demo_are_not_answered_from()
    {
        var (ask, _, _) = Build();
        Assert.StartsWith("Finance isn't connected", (await ask.AskAsync("how much did I spend this month")).Answer.Text);
        var (demo, _, _) = Build(demo: true);
        Assert.StartsWith("You spent", (await demo.AskAsync("how much did I spend this month")).Answer.Text);
    }

    [Fact]
    public async Task Asking_saves_nothing_until_a_draft_is_confirmed()
    {
        var (ask, life, reminders) = Build();
        var result = await ask.AskAsync("remind me to call the dentist tomorrow at 9am");
        Assert.Empty(await reminders.ListAsync());

        var message = await ask.SaveDraftAsync(result.Answer.Draft! with { Title = "Call the dentist about the crown" });
        Assert.Equal("Reminder saved for Thu Dec 10 at 9:00 AM.", message);
        var saved = Assert.Single(await reminders.ListAsync());
        Assert.Equal(("Call the dentist about the crown", life.Today.AddDays(1), (TimeOnly?)new TimeOnly(9, 0)), (saved.Title, saved.Date, saved.Time));

        var task = await ask.AskAsync("add a task to renew the car registration on Friday");
        Assert.Empty(await life.TasksAsync());
        await ask.SaveDraftAsync(task.Answer.Draft!);
        var t = Assert.Single(await life.TasksAsync());
        Assert.Equal(("Renew the car registration", (DateOnly?)new DateOnly(2026, 12, 11)), (t.Title, t.PlannedFor));
    }

    [Fact]
    public async Task Settings_can_tell_whether_the_model_is_ready()
    {
        Assert.Equal(ModelState.Off, (await Build().Ask.ModelStatusAsync()).State);
        Assert.Equal(ModelState.Off, (await Build(demo: true, ollamaUrl: "http://ollama:11434").Ask.ModelStatusAsync()).State);

        var (ask, _, _) = Build(ollamaUrl: "http://ollama:11434");
        var ready = await ask.ModelStatusAsync();
        Assert.Equal((ModelState.Ready, "test-model"), (ready.State, ready.Model));
        Assert.Equal(["qwen2.5:3b", "test-model:latest"], ready.Available);

        _model.Tags = """{"models":[{"name":"qwen2.5:3b"}]}""";
        Assert.Equal(ModelState.ModelMissing, (await ask.ModelStatusAsync()).State);
        _model.Status = HttpStatusCode.BadGateway;
        var down = await ask.ModelStatusAsync();
        Assert.Equal((ModelState.Unreachable, "The server answered 502."), (down.State, down.Problem));
    }

    [Fact]
    public async Task Trying_a_question_shows_the_model_alone_with_no_fallback()
    {
        _model.Reply = """{"tool":"sleep","period":"this_week"}""";
        var (ask, _, _) = Build(ollamaUrl: "http://ollama:11434");
        var (request, _) = await ask.TryModelAsync("how was my rest");
        Assert.Equal("Sleep, this week", request!.Describe());

        _model.Reply = "nonsense";
        Assert.Null((await ask.TryModelAsync("how did I sleep this week")).Request);
    }

    private sealed class Model : HttpMessageHandler
    {
        public string Reply { get; set; } = """{"tool":"help"}""";
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public string Tags { get; set; } = """{"models":[{"name":"test-model:latest"},{"name":"qwen2.5:3b"}]}""";
        public List<string> Bodies { get; } = [];
        public List<Uri> Uris { get; } = [];
        public List<long?> Lengths { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Uris.Add(request.RequestUri!);
            if (request.RequestUri!.AbsolutePath == "/api/tags")
                return new HttpResponseMessage(Status) { Content = new StringContent(Tags, Encoding.UTF8, "application/json") };
            Lengths.Add(request.Content!.Headers.ContentLength);
            Bodies.Add(await request.Content!.ReadAsStringAsync(ct));
            var json = System.Text.Json.JsonSerializer.Serialize(new { message = new { role = "assistant", content = Reply } });
            return new HttpResponseMessage(Status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
