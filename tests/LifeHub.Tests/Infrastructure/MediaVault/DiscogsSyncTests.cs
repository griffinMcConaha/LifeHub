using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.Platform;
using LifeHub.Infrastructure.MediaVault.Discogs;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.MediaVault;

public sealed class DiscogsSyncTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 9, 12, 0, 0));
    private readonly RecordingDiscogs _discogs = new();
    private readonly PlatformSettings _settings;
    private readonly LibraryWriter _writer;
    private readonly DiscogsSync _sync;

    public DiscogsSyncTests()
    {
        _settings = new PlatformSettings(_db, Options.Create(new LifeHubOptions { StoragePath = Path.GetTempPath() }), _clock);
        _writer = new LibraryWriter(_db, new InMemoryStorage(), new StubImageFetcher(), _clock, NullLogger<LibraryWriter>.Instance);
        _sync = Sync(fake: false);
    }

    public void Dispose() => _db.Dispose();

    private DiscogsSync Sync(bool fake) =>
        new(_db, _discogs, _settings, Options.Create(new LifeHubOptions { ExternalClients = fake ? "Fake" : "Real" }), _clock, NullLogger<DiscogsSync>.Instance);

    [Fact]
    public async Task The_offline_catalog_never_claims_a_push()
    {
        await _settings.SetPushToDiscogsAsync(true);

        Assert.Equal(PushOutcome.NotConfigured, await Sync(fake: true).PushAsync(await AddAsync()));
        Assert.Empty(_discogs.Added);
    }

    private async Task<int> AddAsync(string discogsId = "1001", CopySource source = CopySource.Manual, LookupSource lookup = LookupSource.Discogs) =>
        (await _writer.AddCopyAsync(Build.Details("Harbour Lights", source: lookup, sourceId: lookup == LookupSource.Discogs ? discogsId : Guid.NewGuid().ToString(), groupId: null), new CopyDraft { Source = source })).CopyId;

    [Fact]
    public async Task Nothing_is_pushed_unless_the_owner_turned_it_on()
    {
        var copy = await AddAsync();

        Assert.Equal(PushOutcome.Off, await _sync.PushAsync(copy));
        Assert.Empty(_discogs.Added);
    }

    [Fact]
    public async Task A_pushed_copy_remembers_its_instance_and_is_never_sent_twice()
    {
        await _settings.SetPushToDiscogsAsync(true);
        var copy = await AddAsync();

        Assert.Equal(PushOutcome.Pushed, await _sync.PushAsync(copy));
        Assert.Equal(PushOutcome.AlreadyThere, await _sync.PushAsync(copy));

        Assert.Equal([1001], _discogs.Added);
        await using var db = _db.CreateDbContext();
        Assert.Equal(55501001, (await db.Copies.FindAsync(copy))!.DiscogsInstanceId);
    }

    [Fact]
    public async Task Imported_copies_and_musicbrainz_only_pressings_are_not_sent()
    {
        await _settings.SetPushToDiscogsAsync(true);

        Assert.Equal(PushOutcome.AlreadyThere, await _sync.PushAsync(await AddAsync("2002", CopySource.DiscogsImport)));
        Assert.Equal(PushOutcome.NotOnDiscogs, await _sync.PushAsync(await AddAsync(lookup: LookupSource.MusicBrainz)));
        Assert.Empty(_discogs.Added);
    }

    [Fact]
    public async Task Without_a_token_nothing_is_sent()
    {
        await _settings.SetPushToDiscogsAsync(true);
        _discogs.Token = false;

        Assert.Equal(PushOutcome.NotConfigured, await _sync.PushAsync(await AddAsync()));
        Assert.Equal(new PriceRefreshResult(0, 0, 0), await _sync.RefreshPricesAsync());
        Assert.Empty(_discogs.Asked);
    }

    [Fact]
    public async Task Prices_are_recorded_as_dated_observations_and_the_run_is_noted()
    {
        await AddAsync("1001");
        await AddAsync("3003"); // no listings, no suggestions
        _discogs.Fail.Add(4004);
        await AddAsync("4004");

        var result = await _sync.RefreshPricesAsync();

        Assert.Equal(new PriceRefreshResult(3, 1, 1), result);
        await using var db = _db.CreateDbContext();
        var snapshots = await db.PriceSnapshots.Where(p => p.Source == DiscogsSync.PriceSource).ToListAsync();
        Assert.Equal(3, snapshots.Count); // one lowest listing + two suggestions
        Assert.All(snapshots, s => Assert.Equal(_clock.GetUtcNow().UtcDateTime, s.CheckedAt));
        Assert.Contains(snapshots, s => s.Low == 20m && s.Condition is null);
        Assert.Contains(snapshots, s => s.Suggested == 30m && s.Condition == MediaCondition.VeryGoodPlus);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, await _settings.GetDateAsync(SettingKeys.PriceRefreshLastRun));
        Assert.Equal("Checked 3 records, 1 failed", await _settings.GetAsync(SettingKeys.PriceRefreshStatus));
    }

    [Fact]
    public async Task Each_check_replaces_the_earlier_prices()
    {
        await AddAsync("1001");
        await _sync.RefreshPricesAsync();
        var first = _clock.GetUtcNow().UtcDateTime;
        _clock.Now += DiscogsSync.RefreshEvery;

        await _sync.RefreshPricesAsync();

        await using var db = _db.CreateDbContext();
        var snapshots = await db.PriceSnapshots.Where(p => p.Source == DiscogsSync.PriceSource).ToListAsync();
        Assert.Equal(3, snapshots.Count);
        Assert.All(snapshots, s => Assert.Equal(first + DiscogsSync.RefreshEvery, s.CheckedAt));
    }

    [Fact]
    public async Task A_check_that_finds_no_listings_clears_the_old_price()
    {
        await AddAsync("1001");
        await _sync.RefreshPricesAsync();
        _discogs.SoldOut.Add(1001);

        Assert.Equal(new PriceRefreshResult(1, 0, 0), await _sync.RefreshPricesAsync());

        await using var db = _db.CreateDbContext();
        Assert.Empty(await db.PriceSnapshots.Where(p => p.Source == DiscogsSync.PriceSource).ToListAsync());
    }

    [Fact]
    public async Task A_failed_check_keeps_the_last_prices()
    {
        await AddAsync("1001");
        await _sync.RefreshPricesAsync();
        _discogs.Fail.Add(1001);

        Assert.Equal(new PriceRefreshResult(1, 0, 1), await _sync.RefreshPricesAsync());

        await using var db = _db.CreateDbContext();
        Assert.Equal(3, await db.PriceSnapshots.CountAsync(p => p.Source == DiscogsSync.PriceSource));
    }

    [Fact]
    public async Task Prices_for_records_no_longer_owned_or_wanted_are_dropped()
    {
        var copy = await AddAsync("1001");
        await _sync.RefreshPricesAsync();
        await using (var db = _db.CreateDbContext())
        {
            db.Copies.Remove((await db.Copies.FindAsync(copy))!);
            await db.SaveChangesAsync();
        }

        await _sync.RefreshPricesAsync();

        await using var check = _db.CreateDbContext();
        Assert.Empty(await check.PriceSnapshots.Where(p => p.Source == DiscogsSync.PriceSource).ToListAsync());
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("2026-12-09T05:00:00", 0)]
    [InlineData("2026-12-09T10:00:00", 4)]
    public void The_check_is_due_six_hours_after_the_last(string? last, int hoursToWait) =>
        Assert.Equal(TimeSpan.FromHours(hoursToWait), DiscogsSync.DelayUntilNext(last is null ? null : DateTime.Parse(last), new DateTime(2026, 12, 9, 12, 0, 0)));

    private sealed class RecordingDiscogs : IDiscogsClient
    {
        public bool Token { get; set; } = true;
        public List<int> Added { get; } = [];
        public List<int> Asked { get; } = [];
        public HashSet<int> Fail { get; } = [];
        public HashSet<int> SoldOut { get; } = [];

        public LookupSource Source => LookupSource.Discogs;
        public bool IsAvailable => Token;
        public bool HasToken => Token;
        public string? ConfiguredUsername => "collector";

        public Task<int?> AddToCollectionAsync(int releaseId, CancellationToken cancellationToken)
        {
            Added.Add(releaseId);
            return Task.FromResult<int?>(55_500_000 + releaseId);
        }

        public Task<DiscogsMarketStats?> GetMarketStatsAsync(int releaseId, CancellationToken cancellationToken)
        {
            Asked.Add(releaseId);
            if (Fail.Contains(releaseId)) throw new HttpRequestException("503");
            return Task.FromResult<DiscogsMarketStats?>(releaseId == 1001 && !SoldOut.Contains(releaseId) ? new DiscogsMarketStats(20m, "USD", 3) : new DiscogsMarketStats(null, null, 0));
        }

        public Task<IReadOnlyList<DiscogsPriceSuggestion>> GetPriceSuggestionsAsync(int releaseId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DiscogsPriceSuggestion>>(releaseId == 1001 && !SoldOut.Contains(releaseId)
                ? [new(MediaCondition.VeryGoodPlus, 30m, "USD"), new(MediaCondition.NearMint, 38m, "USD")]
                : []);

        public Task<IReadOnlyList<ReleaseCandidate>> SearchAsync(LookupQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ReleaseDetails?> GetDetailsAsync(string sourceId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<DiscogsCollectionPage> GetCollectionAsync(string username, int page, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
