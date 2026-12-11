using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Calendar;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.Insights.Delivery;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.Calendar;

public sealed class GoogleCalendarWriterTests : IDisposable
{
    private const string CalendarId = "abc123@group.calendar.google.com";
    private const string Email = "lifehub@example-project.iam.gserviceaccount.com";

    /// <summary>An in-memory Google calendar: keeps events by id, remembers deleted ids (Google does), honors the owner filter.</summary>
    private sealed class FakeCalendar : HttpMessageHandler
    {
        public Dictionary<string, JsonObject> Events { get; } = new(StringComparer.Ordinal);
        public HashSet<string> Deleted { get; } = new(StringComparer.Ordinal);
        public List<string> Calls { get; } = [];
        public HttpStatusCode? FailWith { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var uri = request.RequestUri!;
            if (uri.Host == "oauth2.googleapis.com") return Json("""{"access_token":"t","expires_in":3600}""");
            if (FailWith is { } fail) return new HttpResponseMessage(fail);
            var path = Uri.UnescapeDataString(uri.AbsolutePath);
            Calls.Add($"{request.Method} {path}");
            var prefix = $"/calendar/v3/calendars/{CalendarId}";
            if (path == prefix) return Json("""{"summary":"LifeHub"}""");
            if (path == prefix + "/events" && request.Method == HttpMethod.Get)
            {
                var own = Uri.UnescapeDataString(uri.Query).Contains("privateExtendedProperty=lifehub=1", StringComparison.Ordinal);
                var items = Events.Values.Where(e => !own || e["extendedProperties"]?["private"]?["lifehub"]?.GetValue<string>() == "1");
                return Json(new JsonObject { ["items"] = new JsonArray([.. items.Select(e => e.DeepClone())]) }.ToJsonString());
            }
            var body = request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync(ct))!.AsObject();
            if (path == prefix + "/events" && request.Method == HttpMethod.Post)
            {
                var id = body!["id"]!.GetValue<string>();
                if (Events.ContainsKey(id) || Deleted.Contains(id)) return new HttpResponseMessage(HttpStatusCode.Conflict);
                Events[id] = body;
                return Json(body.ToJsonString());
            }
            var eventId = path[(prefix.Length + "/events/".Length)..];
            if (request.Method == HttpMethod.Put)
            {
                Deleted.Remove(eventId);
                Events[eventId] = body!;
                return Json(body!.ToJsonString());
            }
            if (request.Method == HttpMethod.Delete)
            {
                if (!Events.Remove(eventId)) return new HttpResponseMessage(HttpStatusCode.Gone);
                Deleted.Add(eventId);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        public IEnumerable<string> Summaries => Events.Values.Select(e => e["summary"]!.GetValue<string>()).Order(StringComparer.Ordinal);
    }

    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 10, 15, 0, 0, DateTimeKind.Utc));
    private readonly FakeCalendar _google = new();
    private readonly LifeOsService _life;
    private readonly GoogleCalendarWriter _writer;

    public GoogleCalendarWriterTests()
    {
        _life = new LifeOsService(_db, new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock), _clock);
        _writer = Writer(CalendarId);
    }

    public void Dispose() => _db.Dispose();

    private GoogleCalendarWriter Writer(string? calendarId, bool withClient = true)
    {
        var feed = new CalendarFeedService(_life, new ReminderService(_db, _clock), new FinanceStore(new SampleFinanceSource(_clock), new FinanceOptions(), _clock), _clock);
        using var rsa = RSA.Create(2048);
        var http = new HttpClient(_google);
        var client = withClient ? new GoogleCalendarClient(http, new GoogleTokenSource(http, new ServiceAccountKey(Email, rsa.ExportPkcs8PrivateKeyPem(), null), GoogleCalendarClient.Scope, _clock)) : null;
        return new GoogleCalendarWriter(feed, Options.Create(new GoogleCalendarOptions { CalendarId = calendarId }),
            Options.Create(new ReminderDeliveryOptions { PublicUrl = "https://hub.example.com" }), _clock, NullLogger<GoogleCalendarWriter>.Instance, client);
    }

    [Fact]
    public async Task Writes_new_items_then_only_what_changed()
    {
        var today = _life.Today;
        var task = await _life.AddTaskAsync("Renew passport", 30, today.AddDays(2));
        await _life.AddBlockAsync("Deep work", today.AddDays(1), new TimeOnly(9, 0), new TimeOnly(11, 0), BlockKind.DeepWork);

        var first = await _writer.SyncAsync();
        Assert.True(first.Ok, first.Problem);
        Assert.Equal(2, first.Inserted);
        Assert.Equal("LifeHub", _writer.CalendarName);
        Assert.Equal(["Planned: Renew passport", "Schedule: Deep work"], _google.Summaries);
        var block = _google.Events.Values.Single(e => e["summary"]!.GetValue<string>() == "Schedule: Deep work");
        Assert.Equal("opaque", block["transparency"]!.GetValue<string>());
        Assert.NotNull(block["start"]!["dateTime"]);
        Assert.Contains("https://hub.example.com/", block["description"]!.GetValue<string>(), StringComparison.Ordinal);

        _google.Calls.Clear();
        var second = await _writer.SyncAsync();
        Assert.Equal((0, 0, 0, 2), (second.Inserted, second.Updated, second.Deleted, second.Unchanged));
        Assert.DoesNotContain(_google.Calls, c => !c.StartsWith("GET", StringComparison.Ordinal));

        await _life.SetTaskStateAsync(task.Id, TaskState.Done);
        var third = await _writer.SyncAsync();
        Assert.Equal(1, third.Deleted);
        Assert.Equal(["Schedule: Deep work"], _google.Summaries);
    }

    [Fact]
    public async Task Events_lifehub_did_not_write_are_never_touched()
    {
        _google.Events["dentist"] = new JsonObject { ["id"] = "dentist", ["summary"] = "Dentist" };
        await _writer.SyncAsync();
        Assert.Contains("Dentist", _google.Summaries);
        Assert.DoesNotContain(_google.Calls, c => c.Contains("dentist", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_item_that_comes_back_restores_its_deleted_event()
    {
        var task = await _life.AddTaskAsync("Call the bank", 10, _life.Today);
        await _writer.SyncAsync();
        await _life.SetTaskStateAsync(task.Id, TaskState.Done);
        await _writer.SyncAsync();
        Assert.Empty(_google.Events);

        await _life.SetTaskStateAsync(task.Id, TaskState.Next);
        var result = await _writer.SyncAsync();
        Assert.True(result.Ok, result.Problem);
        Assert.Equal(["Planned: Call the bank"], _google.Summaries);
        Assert.Contains(_google.Calls, c => c.StartsWith("PUT", StringComparison.Ordinal)); // 409 on insert, then brought back
    }

    [Fact]
    public async Task A_calendar_not_shared_says_who_to_share_it_with()
    {
        await _life.AddTaskAsync("Anything", null, _life.Today);
        _google.FailWith = HttpStatusCode.NotFound;
        var result = await _writer.SyncAsync();
        Assert.False(result.Ok);
        Assert.Contains(Email, result.Problem, StringComparison.Ordinal);
        Assert.Same(result, _writer.Last);
    }

    [Fact]
    public async Task Without_a_calendar_id_or_key_nothing_is_written()
    {
        var noId = Writer(null);
        var noKey = Writer(CalendarId, withClient: false);
        Assert.False(noId.Available);
        Assert.False(noKey.Available);
        Assert.False((await noId.SyncAsync()).Ok);
        noKey.RequestSync(); // a no-op, not an error
        Assert.Empty(_google.Calls);
    }

    [Fact]
    public void Zone_names_are_iana()
    {
        Assert.Equal("America/New_York", GoogleCalendarWriter.ZoneId(TimeZoneInfo.FindSystemTimeZoneById("America/New_York")));
        Assert.Equal("UTC", GoogleCalendarWriter.ZoneId(TimeZoneInfo.Utc));
    }

    [Fact]
    public void All_day_bodies_use_dates_and_mark_the_event_as_lifehubs()
    {
        var e = new LifeHub.Core.Calendar.SyncEvent("lhabc12", "Due: Taxes", new DateOnly(2026, 12, 10), null, null, null);
        var json = JsonSerializer.Serialize(GoogleCalendarClient.Body(e, "UTC"));
        Assert.Contains("\"start\":{\"date\":\"2026-12-10\"}", json, StringComparison.Ordinal);
        Assert.Contains("\"end\":{\"date\":\"2026-12-11\"}", json, StringComparison.Ordinal);
        Assert.Contains("\"lifehub\":\"1\"", json, StringComparison.Ordinal);
        Assert.Contains("\"transparency\":\"transparent\"", json, StringComparison.Ordinal);
    }
}
