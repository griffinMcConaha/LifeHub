using System.Collections.Concurrent;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.MediaVault.External.Fakes;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.MediaVault.Lookup;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.MediaVault;

public sealed class LookupCoordinatorTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly LibraryWriter _writer;

    public LookupCoordinatorTests() =>
        _writer = new LibraryWriter(_db, new InMemoryStorage(), new StubImageFetcher(), new FixedClock(new DateTime(2026, 12, 9)), NullLogger<LibraryWriter>.Instance);

    public void Dispose() => _db.Dispose();

    private LookupCoordinator Coordinator(params IMetadataSource[] sources) => new(sources, _writer, NullLogger<LookupCoordinator>.Instance);

    [Fact]
    public async Task Reports_every_source_and_returns_candidates_from_all_of_them()
    {
        var statuses = new ConcurrentBag<SourceStatus>();
        var matches = await Coordinator(new FakeMusicBrainzClient(TimeSpan.Zero), new FakeDiscogsClient(TimeSpan.Zero))
            .SearchAsync(LookupQuery.Guess("harbour lights"), statuses.Add);

        Assert.Contains(statuses, s => s is { Source: LookupSource.MusicBrainz, State: SourceState.Found });
        Assert.Contains(statuses, s => s is { Source: LookupSource.Discogs, State: SourceState.Found });
        Assert.Contains(matches, m => m.Candidate.Source == LookupSource.Discogs);
        Assert.Contains(matches, m => m.Candidate.Source == LookupSource.MusicBrainz);
    }

    [Fact]
    public async Task A_failing_source_is_reported_and_the_others_still_answer()
    {
        var statuses = new ConcurrentBag<SourceStatus>();
        var matches = await Coordinator(new FakeMusicBrainzClient(TimeSpan.Zero), new FailingSource())
            .SearchAsync(LookupQuery.Guess("harbour lights"), statuses.Add);

        Assert.Contains(statuses, s => s is { Source: LookupSource.Discogs, State: SourceState.Failed });
        Assert.NotEmpty(matches);
    }

    [Fact]
    public async Task An_unconfigured_source_is_unavailable_with_a_hint()
    {
        var statuses = new ConcurrentBag<SourceStatus>();
        await Coordinator(new UnavailableSource()).SearchAsync(LookupQuery.Guess("anything"), statuses.Add);
        var status = Assert.Single(statuses);
        Assert.Equal(SourceState.Unavailable, status.State);
        Assert.Contains("Settings", status.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Owned_pressings_are_flagged_but_still_listed()
    {
        var discogs = new FakeDiscogsClient(TimeSpan.Zero);
        var first = (await discogs.SearchAsync(LookupQuery.Guess("harbour lights"), default))[0];
        await _writer.AddCopyAsync((await discogs.GetDetailsAsync(first.SourceId, default))!, new CopyDraft());

        var matches = await Coordinator(discogs).SearchAsync(LookupQuery.Guess("harbour lights"), _ => { });

        var owned = Assert.Single(matches, m => m.Candidate.Key == first.Key);
        Assert.Equal(OwnershipKind.SameRelease, owned.Ownership.Kind);
        Assert.Contains(matches, m => m.Ownership.Kind == OwnershipKind.SameGroup);
    }

    private sealed class FailingSource : IMetadataSource
    {
        public LookupSource Source => LookupSource.Discogs;
        public bool IsAvailable => true;
        public Task<IReadOnlyList<ReleaseCandidate>> SearchAsync(LookupQuery query, CancellationToken cancellationToken) => throw new HttpRequestException("429");
        public Task<ReleaseDetails?> GetDetailsAsync(string sourceId, CancellationToken cancellationToken) => throw new HttpRequestException("429");
    }

    private sealed class UnavailableSource : IMetadataSource
    {
        public LookupSource Source => LookupSource.Discogs;
        public bool IsAvailable => false;
        public Task<IReadOnlyList<ReleaseCandidate>> SearchAsync(LookupQuery query, CancellationToken cancellationToken) => throw new InvalidOperationException();
        public Task<ReleaseDetails?> GetDetailsAsync(string sourceId, CancellationToken cancellationToken) => throw new InvalidOperationException();
    }
}
