using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.MediaVault;

public sealed class CoverRepairTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly InMemoryStorage _storage = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 9, 12, 0, 0));

    public void Dispose() => _db.Dispose();

    /// <summary>Adds a record while the cover site is down, so it has no cover.</summary>
    private async Task<int> AddWithoutCoverAsync(LookupSource source = LookupSource.Discogs, string id = "1001")
    {
        var writer = new LibraryWriter(_db, _storage, new DownFetcher(), _clock, NullLogger<LibraryWriter>.Instance);
        return (await writer.AddCopyAsync(Build.Details("Harbour Lights", source: source, sourceId: id), new CopyDraft())).ReleaseId;
    }

    private CoverRepair Repair(IImageFetcher images, params IMetadataSource[] sources) =>
        new(_db, sources, images, _storage, NullLogger<CoverRepair>.Instance);

    [Fact]
    public async Task A_missing_cover_is_fetched_again_from_the_records_source()
    {
        var id = await AddWithoutCoverAsync();
        var discogs = new StubSource(LookupSource.Discogs);

        Assert.Equal(CoverRepairOutcome.Fetched, await Repair(new StubImageFetcher(), discogs).RetryAsync(id));
        Assert.Equal(["1001"], discogs.Asked);
        await using var db = _db.CreateDbContext();
        Assert.NotNull((await db.Releases.FindAsync(id))!.CoverPath);
        Assert.Equal(CoverRepairOutcome.AlreadyHasCover, await Repair(new StubImageFetcher(), discogs).RetryAsync(id));
    }

    [Fact]
    public async Task An_unavailable_source_is_not_asked()
    {
        var id = await AddWithoutCoverAsync();
        var discogs = new StubSource(LookupSource.Discogs) { Available = false };

        Assert.Equal(CoverRepairOutcome.NoSource, await Repair(new StubImageFetcher(), discogs).RetryAsync(id));
        Assert.Empty(discogs.Asked);
    }

    [Fact]
    public async Task Still_down_and_no_cover_at_source_are_told_apart()
    {
        var id = await AddWithoutCoverAsync();

        Assert.Equal(CoverRepairOutcome.Failed, await Repair(new DownFetcher(), new StubSource(LookupSource.Discogs)).RetryAsync(id));
        Assert.Equal(CoverRepairOutcome.NoCoverAtSource, await Repair(new StubImageFetcher(), new StubSource(LookupSource.Discogs) { HasCover = false }).RetryAsync(id));
    }

    [Fact]
    public async Task The_daily_run_fetches_every_missing_cover_it_can()
    {
        await AddWithoutCoverAsync(id: "1001");
        await AddWithoutCoverAsync(id: "1002");

        Assert.Equal(2, await Repair(new StubImageFetcher(), new StubSource(LookupSource.Discogs)).RetryMissingAsync());
        Assert.Equal(0, await Repair(new StubImageFetcher(), new StubSource(LookupSource.Discogs)).RetryMissingAsync());
    }

    private sealed class DownFetcher : IImageFetcher
    {
        public Task<StoredImage?> FetchAsync(Uri url, CancellationToken cancellationToken) => throw new HttpRequestException("503");
    }

    private sealed class StubSource(LookupSource source) : IMetadataSource
    {
        public bool Available { get; init; } = true;
        public bool HasCover { get; init; } = true;
        public List<string> Asked { get; } = [];
        public LookupSource Source => source;
        public bool IsAvailable => Available;

        public Task<IReadOnlyList<ReleaseCandidate>> SearchAsync(LookupQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ReleaseDetails?> GetDetailsAsync(string sourceId, CancellationToken cancellationToken)
        {
            Asked.Add(sourceId);
            var details = Build.Details("Harbour Lights", source: source, sourceId: sourceId);
            return Task.FromResult<ReleaseDetails?>(HasCover ? details : details with { CoverLargeUrl = null, CoverThumbnailUrl = null });
        }
    }
}
