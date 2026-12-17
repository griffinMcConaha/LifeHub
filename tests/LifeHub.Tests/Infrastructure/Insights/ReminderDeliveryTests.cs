using System.Net;
using System.Text.Json;
using LifeHub.Core.Insights;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.Insights.Delivery;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.Insights;

public sealed class ReminderDeliveryTests : IDisposable
{
    private static readonly ReminderDeliveryOptions Options_ = new() { PublicUrl = "https://hub.example" };
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc));
    private readonly ReminderService _reminders;

    public ReminderDeliveryTests() => _reminders = new ReminderService(_db, _clock);

    public void Dispose() => _db.Dispose();

    private sealed class FakeChannel(bool configured = true, bool fails = false) : IReminderChannel
    {
        public List<ReminderMessage> Sent { get; } = [];
        public string Name => "Fake";
        public bool IsConfigured => configured;
        public string? Target => "test";
        public Task SendAsync(ReminderMessage message, CancellationToken ct)
        {
            if (fails) throw new HttpRequestException("down");
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    private ReminderDispatcher Dispatcher(params IReminderChannel[] channels) =>
        new(_reminders, channels, Options.Create(Options_), NullLogger<ReminderDispatcher>.Instance);

    [Fact]
    public void To_send_skips_sent_snoozed_and_old_occurrences()
    {
        var now = new DateTime(2026, 12, 9, 15, 0, 0);
        var due = new Reminder { Id = 1, Date = new DateOnly(2026, 12, 9), Time = new TimeOnly(14, 0) };
        var sent = new Reminder { Id = 2, Date = new DateOnly(2026, 12, 9), Time = new TimeOnly(14, 0), SentFor = new DateTime(2026, 12, 9, 14, 0, 0) };
        var old = new Reminder { Id = 3, Date = new DateOnly(2026, 12, 8), Time = new TimeOnly(1, 0) };
        var snoozed = new Reminder { Id = 4, Date = new DateOnly(2026, 12, 9), SnoozedUntil = now.AddHours(1) };
        var snoozeEnded = new Reminder { Id = 5, Date = new DateOnly(2026, 12, 9), Time = new TimeOnly(9, 0), SentFor = new DateTime(2026, 12, 9, 9, 0, 0), SnoozedUntil = now.AddMinutes(-1) };
        var list = ReminderRules.ToSend([due, sent, old, snoozed, snoozeEnded], now, ReminderDispatcher.Window);
        Assert.Equal([1, 5], list.Select(r => r.Id));

        // All-day: from 08:00, not midnight.
        var allDay = new Reminder { Id = 6, Date = new DateOnly(2026, 12, 9) };
        Assert.Empty(ReminderRules.ToSend([allDay], new DateTime(2026, 12, 9, 7, 59, 0), ReminderDispatcher.Window));
        Assert.Single(ReminderRules.ToSend([allDay], new DateTime(2026, 12, 9, 8, 0, 0), ReminderDispatcher.Window));
    }

    [Fact]
    public async Task Each_occurrence_goes_out_once_and_a_failing_channel_does_not_block_another()
    {
        await _reminders.AddAsync(new("Call the bank", _reminders.Today, new TimeOnly(9, 0), ReminderRepeat.None, "/finance", "Ask about the fee."));
        var good = new FakeChannel();
        var dispatcher = Dispatcher(new FakeChannel(fails: true), good, new FakeChannel(configured: false));

        Assert.Equal(new SendResult(1, 0), await dispatcher.SendDueAsync(CancellationToken.None));
        var m = Assert.Single(good.Sent);
        Assert.Equal("Call the bank", m.Title);
        Assert.Equal("Due at 9:00 AM\nAsk about the fee.", m.Body);
        Assert.Equal("https://hub.example/finance", m.Url);

        Assert.Equal(new SendResult(0, 0), await dispatcher.SendDueAsync(CancellationToken.None));
        Assert.Single(good.Sent);
    }

    [Fact]
    public async Task When_every_channel_fails_it_is_tried_again()
    {
        await _reminders.AddAsync(new("Water plants", _reminders.Today, null, ReminderRepeat.Daily, null, null));
        var dispatcher = Dispatcher(new FakeChannel(fails: true));
        Assert.Equal(new SendResult(0, 1), await dispatcher.SendDueAsync(CancellationToken.None));
        Assert.Equal(new SendResult(0, 1), await dispatcher.SendDueAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Nothing_happens_without_a_configured_channel()
    {
        await _reminders.AddAsync(new("Anything", _reminders.Today, null, ReminderRepeat.None, null, null));
        Assert.False(Dispatcher(new FakeChannel(configured: false)).AnyConfigured);
        Assert.Equal(new SendResult(0, 0), await Dispatcher(new FakeChannel(configured: false)).SendDueAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData(null, "https://hub.example/insights/reminders")]
    [InlineData("/lifeos", "https://hub.example/lifeos")]
    [InlineData("https://bank.example/pay", "https://bank.example/pay")]
    public void Links_point_back_into_lifehub_when_the_address_is_known(string? link, string expected)
    {
        var r = new Reminder { Title = "x", Date = new DateOnly(2026, 12, 9), Link = link };
        Assert.Equal(expected, ReminderDispatcher.MessageFor(r, new DateTime(2026, 12, 9, 10, 0, 0), Options_).Url);
        Assert.Null(new ReminderDeliveryOptions { PublicUrl = "http://insecure.example" }.LinkFor("/x"));
    }

    private sealed class Capture : HttpMessageHandler
    {
        public string? Body; public Uri? Uri; public string? Auth;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Uri = request.RequestUri; Auth = request.Headers.Authorization?.ToString();
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    [Fact]
    public async Task Ntfy_publishes_json_with_the_token_when_set()
    {
        var capture = new Capture();
        var options = new ReminderDeliveryOptions { Ntfy = new() { Url = "https://ntfy.example/", Topic = "my-topic", Token = "tk_secret" } };
        var ntfy = new NtfyChannel(new Factory(capture), Options.Create(options));
        Assert.True(ntfy.IsConfigured);
        Assert.Equal("ntfy.example", ntfy.Target);

        await ntfy.SendAsync(new("Café ☕ at 3", "Due at 15:00", "https://hub.example/x"), CancellationToken.None);
        Assert.Equal("https://ntfy.example/", capture.Uri!.ToString());
        Assert.Equal("Bearer tk_secret", capture.Auth);
        using var json = JsonDocument.Parse(capture.Body!);
        Assert.Equal("my-topic", json.RootElement.GetProperty("topic").GetString());
        Assert.Equal("Café ☕ at 3", json.RootElement.GetProperty("title").GetString());
        Assert.Equal("https://hub.example/x", json.RootElement.GetProperty("click").GetString());
    }

    [Theory]
    [InlineData("http://ntfy.example", "t", false)]
    [InlineData("https://ntfy.example", "", false)]
    [InlineData("https://ntfy.example", "t", true)]
    public void Ntfy_needs_https_and_a_topic(string url, string topic, bool ok) =>
        Assert.Equal(ok, new NtfyOptions { Url = url, Topic = topic }.IsConfigured);
}
