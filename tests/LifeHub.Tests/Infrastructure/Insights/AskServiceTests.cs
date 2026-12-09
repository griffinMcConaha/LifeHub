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
        // The task itself never goes to the model; only the question does.
        Assert.DoesNotContain("Pay rent", sent, StringComparison.Ordinal);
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

    private sealed class Model : HttpMessageHandler
    {
        public string Reply { get; set; } = """{"tool":"help"}""";
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public List<string> Bodies { get; } = [];
        public List<Uri> Uris { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Uris.Add(request.RequestUri!);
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
