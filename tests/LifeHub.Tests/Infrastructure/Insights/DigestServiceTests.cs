using LifeHub.Core.Insights;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.Insights.Delivery;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.Insights;

public sealed class DigestServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    // A Sunday, a few minutes after the default 18:00 slot.
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 13, 18, 5, 0, DateTimeKind.Utc));
    private readonly Channel _channel = new();

    public void Dispose() => _db.Dispose();

    private DigestService Build(bool demo = false, bool configured = true)
    {
        _channel.IsConfigured = configured;
        var options = Options.Create(new LifeHubOptions { Demo = demo });
        var settings = new PlatformSettings(_db, options, _clock);
        var life = new LifeOsService(_db, settings, _clock);
        var reminders = new ReminderService(_db, _clock);
        var finance = new FinanceStore(new SampleFinanceSource(_clock), new FinanceOptions(), _clock);
        var library = new LibraryQueries(_db);
        var delivery = Options.Create(new ReminderDeliveryOptions { PublicUrl = "https://hub.example.test" });
        var dispatcher = new ReminderDispatcher(reminders, [_channel], delivery, NullLogger<ReminderDispatcher>.Instance);
        var insights = new InsightService(_db, life, finance, library, options, _clock);
        return new DigestService(settings, life, reminders, finance, library, insights, dispatcher, delivery, options, NullLogger<DigestService>.Instance);
    }

    [Fact]
    public async Task It_is_off_until_turned_on()
    {
        var digest = Build();
        Assert.Equal(DigestSchedule.Default, await digest.ScheduleAsync());
        await digest.SendIfDueAsync(default);
        Assert.Empty(_channel.Sent);
    }

    [Fact]
    public async Task Turning_it_on_waits_for_the_next_slot_then_sends_once()
    {
        var digest = Build();
        await digest.SaveScheduleAsync(DigestSchedule.Default with { On = true });
        await digest.SendIfDueAsync(default);
        Assert.Empty(_channel.Sent);                    // today's 18:00 had already passed when it was turned on

        _clock.Now = _clock.Now.AddDays(7);
        await digest.SendIfDueAsync(default);
        await digest.SendIfDueAsync(default);
        var sent = Assert.Single(_channel.Sent);
        Assert.Equal("Your week ahead", sent.Title);
        Assert.Equal("Your week ahead", sent.Subject);
        Assert.Equal("https://hub.example.test/insights/week", sent.Url);   // opens the Sunday review (decision 075)
        Assert.DoesNotContain("$", sent.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_demo_and_an_instance_with_no_channel_never_send()
    {
        foreach (var digest in new[] { Build(demo: true), Build(configured: false) })
        {
            Assert.False(digest.CanSend);
            Assert.Equal(0, await digest.SendNowAsync());
            Assert.NotEmpty((await digest.PreviewAsync()).Lines);
        }
        Assert.Empty(_channel.Sent);
    }

    private sealed class Channel : IReminderChannel
    {
        public List<ReminderMessage> Sent { get; } = [];
        public string Name => "Test";
        public bool IsConfigured { get; set; }
        public string? Target => "test";

        public Task SendAsync(ReminderMessage message, CancellationToken ct)
        {
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }
}
