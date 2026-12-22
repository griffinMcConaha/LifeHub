using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.Insights.Delivery;
using LifeHub.Infrastructure.MediaVault.Discogs;
using LifeHub.Infrastructure.MediaVault.External.Fakes;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.MediaVault.PriceWatch;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using LifeHub.Web.MediaVault;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.MediaVault;

public sealed class PriceWatchServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 21, 12, 0, 0));
    private readonly FakeSource _lego = new();
    private readonly FakeChannel _phone = new();
    private readonly PlatformSettings _settings;
    private readonly LibraryWriter _writer;

    public PriceWatchServiceTests()
    {
        _settings = new PlatformSettings(_db, Options.Create(new LifeHubOptions { StoragePath = Path.GetTempPath() }), _clock);
        _writer = new LibraryWriter(_db, new InMemoryStorage(), new StubImageFetcher(), _clock, NullLogger<LibraryWriter>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private PriceWatchService Service(params IReminderChannel[] channels) =>
        new(_db, [_lego, new DiscogsWatchSource(_db, new FakeDiscogsClient())], channels.Length == 0 ? [_phone] : channels,
            Options.Create(new ReminderDeliveryOptions { PublicUrl = "https://hub.example" }), _settings, _clock, NullLogger<PriceWatchService>.Instance);

    private async Task<int> WatchLegoAsync(PriceWatchService service, decimal target = 400)
    {
        _lego.Next = null;
        var (watch, problem) = await service.AddAsync(new PriceWatchDraft("Barad-dûr", PriceWatchKind.Lego, target, SearchWords: "10333"));
        Assert.Null(problem);
        return watch!.Id;
    }

    private async Task<PriceWatch> LoadAsync(int id)
    {
        await using var db = _db.CreateDbContext();
        return await db.PriceWatches.SingleAsync(w => w.Id == id);
    }

    [Fact]
    public async Task A_drop_to_the_target_sends_one_alert_with_a_link_to_the_page()
    {
        var service = Service();
        var id = await WatchLegoAsync(service);

        _lego.Next = 389.99m;
        var run = await service.CheckAllAsync();
        await service.CheckAllAsync();

        Assert.Equal(1, run.Alerts);
        var sent = Assert.Single(_phone.Sent);
        Assert.Equal("Price drop: Barad-dûr", sent.Title);
        Assert.Contains("$389.99 on eBay, $10.01 under your target", sent.Body, StringComparison.Ordinal);
        Assert.Equal("https://hub.example/media/price-watch", sent.Url);
        var watch = await LoadAsync(id);
        Assert.Equal(389.99m, watch.AlertedPrice);
        Assert.Equal("https://www.ebay.com/itm/1", watch.PriceUrl);
    }

    [Fact]
    public async Task A_further_drop_alerts_again_and_a_rise_rearms()
    {
        var service = Service();
        var id = await WatchLegoAsync(service);

        _lego.Next = 390; await service.CheckAllAsync();
        _lego.Next = 395; await service.CheckAllAsync();   // still under, higher than the alert: quiet
        _lego.Next = 370; await service.CheckAllAsync();   // lower: alert
        _lego.Next = 420; await service.CheckAllAsync();   // above: re-armed
        _lego.Next = 390; await service.CheckAllAsync();   // under again: alert

        Assert.Equal(3, _phone.Sent.Count);
        Assert.Equal(390, (await LoadAsync(id)).AlertedPrice);
    }

    [Fact]
    public async Task Adding_a_watch_checks_its_price_but_never_pushes()
    {
        var service = Service();
        _lego.Next = 350;
        var (watch, _) = await service.AddAsync(new PriceWatchDraft("", PriceWatchKind.Lego, 400, SearchWords: "10333"));

        var saved = await LoadAsync(watch!.Id);
        Assert.Equal("LEGO 10333", saved.Name);
        Assert.Equal(350, saved.Price);
        Assert.Empty(_phone.Sent);
        Assert.Single(PriceWatchNotificationSource.Build(await service.ListAsync()));
    }

    [Fact]
    public async Task Raising_the_target_over_the_current_price_does_not_push_it()
    {
        var service = Service();
        var id = await WatchLegoAsync(service, target: 300);
        _lego.Next = 350;
        await service.CheckAllAsync();

        Assert.True(await service.SetTargetAsync(id, 360));
        await service.CheckAllAsync();

        Assert.Empty(_phone.Sent);
        _lego.Next = 340;
        await service.CheckAllAsync();
        Assert.Single(_phone.Sent);
    }

    [Fact]
    public async Task When_every_channel_fails_the_alert_is_tried_at_the_next_check()
    {
        var broken = new FakeChannel(fails: true);
        var service = Service(broken);
        var id = await WatchLegoAsync(service);
        _lego.Next = 380;

        await service.CheckAllAsync();
        Assert.Null((await LoadAsync(id)).AlertedPrice);

        broken.Fails = false;
        await service.CheckAllAsync();
        Assert.Single(broken.Sent);
    }

    [Fact]
    public async Task A_source_that_fails_clears_the_old_price_but_keeps_the_alert_state()
    {
        var service = Service();
        var id = await WatchLegoAsync(service);
        _lego.Next = 380;
        await service.CheckAllAsync();

        _lego.Throw = true;
        var run = await service.CheckAllAsync();
        var watch = await LoadAsync(id);
        Assert.Equal(1, run.Failed);
        Assert.Null(watch.Price);
        Assert.Equal(380, watch.AlertedPrice);
        Assert.StartsWith("Couldn't reach eBay", watch.CheckProblem, StringComparison.Ordinal);

        _lego.Throw = false;
        await service.CheckAllAsync();
        Assert.Single(_phone.Sent);   // the same price isn't pushed twice
    }

    [Fact]
    public async Task A_source_that_is_not_set_up_says_what_is_missing()
    {
        _lego.Configured = false;
        var service = Service();
        var id = await WatchLegoAsync(service);

        Assert.Equal("Fake isn't set up", (await LoadAsync(id)).CheckProblem);
    }

    [Fact]
    public async Task Records_use_the_discogs_price_already_stored_for_the_wishlist()
    {
        await _writer.AddToWishlistAsync(Build.Details("Harbour Lights", sourceId: "1001"), WishlistPriority.High);
        int releaseId;
        await using (var db = _db.CreateDbContext())
        {
            releaseId = (await db.Releases.SingleAsync()).Id;
            db.PriceSnapshots.Add(new PriceSnapshot { ReleaseId = releaseId, Source = DiscogsSync.PriceSource, Low = 28.50m, Currency = "USD", CheckedAt = _clock.Now });
            await db.SaveChangesAsync();
        }
        var service = Service();
        Assert.Single(await service.WatchableRecordsAsync());

        var (watch, _) = await service.AddAsync(new PriceWatchDraft("", PriceWatchKind.Record, 30, ReleaseId: releaseId));

        var saved = await LoadAsync(watch!.Id);
        Assert.Equal("Harbour Lights", saved.Name);
        Assert.Equal(28.50m, saved.Price);
        Assert.Equal("https://www.discogs.com/sell/release/1001", saved.PriceUrl);
        Assert.Empty(await service.WatchableRecordsAsync());
        var (again, problem) = await service.AddAsync(new PriceWatchDraft("", PriceWatchKind.Record, 30, ReleaseId: releaseId));
        Assert.Null(again);
        Assert.Equal("That record is already watched", problem);
    }

    [Theory]
    [InlineData(PriceWatchKind.SteamGame, null, null, 20, "Paste the game's Steam store link")]
    [InlineData(PriceWatchKind.Lego, null, null, 20, "Enter the set number")]
    [InlineData(PriceWatchKind.Lego, null, "10333", 0, "Enter the most you'd pay")]
    [InlineData(PriceWatchKind.Record, null, null, 20, "Pick a record from the wishlist")]
    public async Task Missing_details_are_named(PriceWatchKind kind, string? steam, string? words, double target, string expected)
    {
        var (watch, problem) = await Service().AddAsync(new PriceWatchDraft("", kind, (decimal)target, SteamLink: steam, SearchWords: words));

        Assert.Null(watch);
        Assert.Equal(expected, problem);
    }

    private sealed class FakeSource : IPriceWatchSource
    {
        public decimal? Next { get; set; }
        public bool Throw { get; set; }
        public bool Configured { get; set; } = true;
        public string Name => "eBay";
        public IReadOnlyCollection<PriceWatchKind> Kinds { get; } = [PriceWatchKind.Lego, PriceWatchKind.ConsoleGame, PriceWatchKind.SteamGame];
        public bool IsConfigured => Configured;
        public string NotSetUp => "Fake isn't set up";

        public Task<SourceResult> CheckAsync(PriceWatch watch, CancellationToken cancellationToken)
        {
            if (Throw) throw new HttpRequestException("down");
            return Task.FromResult(Next is { } p
                ? SourceResult.Found(new PriceQuote(p, "USD", "eBay", "https://www.ebay.com/itm/1", "LEGO 10333 new"))
                : SourceResult.Missing("Nothing listed"));
        }
    }

    private sealed class FakeChannel(bool fails = false) : IReminderChannel
    {
        public bool Fails { get; set; } = fails;
        public List<ReminderMessage> Sent { get; } = [];
        public string Name => "Fake";
        public bool IsConfigured => true;
        public string? Target => "test";

        public Task SendAsync(ReminderMessage message, CancellationToken ct)
        {
            if (Fails) throw new HttpRequestException("down");
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }
}
