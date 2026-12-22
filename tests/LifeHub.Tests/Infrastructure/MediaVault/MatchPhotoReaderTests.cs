using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Photos;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.MediaVault.External.Fakes;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Infrastructure.MediaVault.Lookup;
using LifeHub.Infrastructure.MediaVault.Photos;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.MediaVault;

public sealed class MatchPhotoReaderTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly InMemoryStorage _storage = new();
    private readonly MatchPhotoSignal _signal = new();
    private readonly MatchQueue _queue;
    private readonly LookupCoordinator _coordinator;

    public MatchPhotoReaderTests()
    {
        var clock = new FixedClock(new DateTime(2026, 12, 10, 12, 0, 0));
        _queue = new MatchQueue(_db, _storage, clock, _signal);
        var writer = new LibraryWriter(_db, _storage, new StubImageFetcher(), clock, NullLogger<LibraryWriter>.Instance);
        _coordinator = new LookupCoordinator([new FakeMusicBrainzClient(TimeSpan.Zero), new FakeDiscogsClient(TimeSpan.Zero)], writer, NullLogger<LookupCoordinator>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private MatchPhotoReader Reader(IRecordPhotoReader reader) =>
        new(_queue, new PhotoLookup(_coordinator, reader), _storage, NullLogger<MatchPhotoReader>.Instance);

    [Fact]
    public async Task A_photo_entry_gets_suggestions_and_a_summary()
    {
        var id = await _queue.SaveAsync(MatchKind.Photo, null, PhotoLookupTests.Photo("harbour-us79"), null, PhotoLookupTests.Photo("none"), null);
        Assert.True(await _signal.WaitAsync(TimeSpan.Zero, CancellationToken.None));

        Assert.Equal(1, await Reader(new FakeRecordPhotoReader(TimeSpan.Zero)).ReadWaitingAsync(CancellationToken.None));

        var entry = await _queue.GetAsync(id);
        Assert.NotNull(entry?.ReadAt);
        Assert.Contains("LNC-4410", entry!.ReadSummary, StringComparison.Ordinal);
        var suggestions = MatchSuggestion.Parse(entry.Suggestions);
        Assert.NotEmpty(suggestions);
        Assert.Equal("LNC-4410", suggestions[0].CatalogNumber);
        Assert.Contains("barcode", suggestions[0].Agrees);
        Assert.Equal("0756784410015", suggestions[0].Query);
        Assert.Empty(await _queue.UnreadPhotosAsync());
    }

    [Fact]
    public async Task A_failing_reader_is_tried_again_then_given_up_on()
    {
        var id = await _queue.SaveAsync(MatchKind.Photo, null, PhotoLookupTests.Photo("harbour-uk79"), null);
        var reader = Reader(new NoAnswer());

        for (var i = 0; i < MatchQueue.MaxReadAttempts; i++)
        {
            Assert.Single(await _queue.UnreadPhotosAsync());
            Assert.Equal(0, await reader.ReadWaitingAsync(CancellationToken.None));
        }

        var entry = await _queue.GetAsync(id);
        Assert.Equal(MatchQueue.MaxReadAttempts, entry?.ReadAttempts);
        Assert.NotNull(entry?.ReadAt);
        Assert.Null(entry?.Suggestions);
        Assert.Empty(await _queue.UnreadPhotosAsync());
    }

    [Fact]
    public async Task Queue_photos_are_read_the_patient_way_and_the_add_page_is_not()
    {
        await _queue.SaveAsync(MatchKind.Photo, null, PhotoLookupTests.Photo("harbour-uk79"), null, PhotoLookupTests.Photo("none"), null);
        var reader = new Patience();

        await Reader(reader).ReadWaitingAsync(CancellationToken.None);
        Assert.Equal((0, 2), (reader.Watched, reader.Unwatched));

        await new PhotoLookup(_coordinator, reader).FindAsync([new SnapPhoto(PhotoLookupTests.Photo("harbour-uk79"), null)], _ => { });
        Assert.Equal((1, 2), (reader.Watched, reader.Unwatched));
    }

    [Fact]
    public async Task Text_and_barcode_entries_and_resolved_ones_are_left_alone()
    {
        await _queue.SaveAsync(MatchKind.Barcode, "5012345678900", null, null);
        await _queue.SaveAsync(MatchKind.Text, "something", PhotoLookupTests.Photo("salt-lp"), null);
        var done = await _queue.SaveAsync(MatchKind.Photo, null, PhotoLookupTests.Photo("salt-lp"), null);
        await _queue.SetStatusAsync(done, MatchStatus.Resolved);

        Assert.Equal(0, await Reader(new FakeRecordPhotoReader(TimeSpan.Zero)).ReadWaitingAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Without_a_reader_nothing_is_read()
    {
        await _queue.SaveAsync(MatchKind.Photo, null, PhotoLookupTests.Photo("salt-lp"), null);
        Assert.Equal(0, await Reader(new Off()).ReadWaitingAsync(CancellationToken.None));
        Assert.Single(await _queue.UnreadPhotosAsync());
    }

    [Fact]
    public void Suggestions_survive_a_round_trip_and_bad_json_reads_as_none()
    {
        var s = new MatchSuggestion("Discogs:1", "T", "A", "L", "C 1", "UK", 1979, "LP", ["barcode"], "123");
        var back = MatchSuggestion.Parse(MatchSuggestion.Serialize([s]));
        Assert.Equal(s.Key, Assert.Single(back).Key);
        Assert.Equal(["barcode"], back[0].Agrees);
        Assert.Empty(MatchSuggestion.Parse("{oops"));
        Assert.Empty(MatchSuggestion.Parse(null));
    }

    private sealed class NoAnswer : IRecordPhotoReader
    {
        public PhotoReaderState State => PhotoReaderState.Ready;
        public string Name => "no answer";
        public Task<PhotoReading?> ReadAsync(StoredImage photo, PhotoSubject hint, CancellationToken cancellationToken) => Task.FromResult<PhotoReading?>(null);
    }

    private sealed class Patience : IRecordPhotoReader
    {
        public int Watched { get; private set; }
        public int Unwatched { get; private set; }
        public PhotoReaderState State => PhotoReaderState.Ready;
        public string Name => "patience";
        public Task<PhotoReading?> ReadAsync(StoredImage photo, PhotoSubject hint, CancellationToken cancellationToken)
        {
            Watched++;
            return Task.FromResult<PhotoReading?>(null);
        }

        public Task<PhotoReading?> ReadInBackgroundAsync(StoredImage photo, PhotoSubject hint, CancellationToken cancellationToken)
        {
            Unwatched++;
            return Task.FromResult<PhotoReading?>(null);
        }
    }

    private sealed class Off : IRecordPhotoReader
    {
        public PhotoReaderState State => PhotoReaderState.Off;
        public string Name => "off";
        public Task<PhotoReading?> ReadAsync(StoredImage photo, PhotoSubject hint, CancellationToken cancellationToken) => throw new InvalidOperationException();
    }
}
