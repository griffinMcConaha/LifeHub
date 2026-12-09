using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.MediaVault;

public sealed class LibraryWriterTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly StubImageFetcher _images = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 9, 12, 0, 0));
    private readonly LibraryWriter _writer;

    public LibraryWriterTests() =>
        _writer = new LibraryWriter(_db, new InMemoryStorage(), _images, _clock, NullLogger<LibraryWriter>.Instance);

    public void Dispose() => _db.Dispose();

    [Theory]
    [InlineData(CopySource.Scan)]
    [InlineData(CopySource.DiscogsImport)]
    [InlineData(CopySource.List)]
    [InlineData(CopySource.Manual)]
    public async Task Adding_an_owned_release_again_adds_a_copy_whatever_the_method(CopySource secondMethod)
    {
        var details = Build.Details("Harbour Lights");
        var first = await _writer.AddCopyAsync(details, new CopyDraft { Source = CopySource.Scan });
        var second = await _writer.AddCopyAsync(details, new CopyDraft { Source = secondMethod });

        Assert.False(first.AddedAnotherCopy);
        Assert.True(second.AddedAnotherCopy);
        Assert.Equal(first.ReleaseId, second.ReleaseId);
        await using var db = _db.CreateDbContext();
        Assert.Equal(1, await db.Releases.CountAsync());
        Assert.Equal(2, await db.Copies.CountAsync());
    }

    [Fact]
    public async Task Another_pressing_of_an_owned_album_shares_its_tile()
    {
        await _writer.AddCopyAsync(Build.Details("Harbour Lights", sourceId: "1001"), new CopyDraft());
        var repress = await _writer.AddCopyAsync(Build.Details("Harbour Lights", sourceId: "2002"), new CopyDraft { Source = CopySource.List });

        Assert.Equal(OwnershipKind.SameGroup, repress.Kind);
        Assert.True(repress.AddedAnotherCopy);
        await using var db = _db.CreateDbContext();
        var releases = await db.Releases.Include(r => r.Copies).Include(r => r.Media).ToListAsync();
        Assert.Equal(2, releases.Count);
        var tile = Assert.Single(LibraryTiles.Build(releases));
        Assert.Equal("2 copies", tile.CopiesBadge);
    }

    [Fact]
    public async Task A_musicbrainz_scan_and_a_discogs_import_of_one_album_roll_up_through_the_group()
    {
        // MusicBrainz releases whose release group links a Discogs master use that master as GroupId.
        var mb = Build.Details("Harbour Lights", source: LookupSource.MusicBrainz, sourceId: Guid.NewGuid().ToString());
        await _writer.AddCopyAsync(mb, new CopyDraft { Source = CopySource.Scan });
        var discogs = await _writer.AddCopyAsync(Build.Details("Harbour Lights", sourceId: "3003"), new CopyDraft { Source = CopySource.DiscogsImport });

        Assert.True(discogs.AddedAnotherCopy);
        await using var db = _db.CreateDbContext();
        Assert.Single(LibraryTiles.Build(await db.Releases.Include(r => r.Copies).Include(r => r.Media).ToListAsync()));
        Assert.Equal(1, await db.Artists.CountAsync()); // the artist is reused, not duplicated
    }

    [Fact]
    public async Task Buying_a_wishlist_release_marks_it_bought_without_retyping()
    {
        var details = Build.Details("Salt & Static", sourceId: "4004", groupId: "discogs-master:9");
        await _writer.AddToWishlistAsync(details, WishlistPriority.High);
        _clock.Now = _clock.Now.AddDays(3);

        var added = await _writer.AddCopyAsync(details, new CopyDraft { PricePaid = 28m });

        Assert.False(added.AddedAnotherCopy);
        await using var db = _db.CreateDbContext();
        var entry = await db.WishlistEntries.SingleAsync();
        Assert.Equal(_clock.Now, entry.BoughtAt);
        Assert.Equal(1, await db.Releases.CountAsync());
    }

    [Fact]
    public async Task Release_details_create_media_tracks_sides_identifiers_and_cover()
    {
        var details = Build.Details("Harbour Lights", identifiers: [new IdentifierInfo(IdentifierType.MatrixRunout, "ST-A-791234-A1", "Side A")]);
        var result = await _writer.AddCopyAsync(details, new CopyDraft { RunoutReadings = [new RunoutReading("A", "st a 791234 a1")] });

        await using var db = _db.CreateDbContext();
        var release = await db.Releases.Include(r => r.Media).ThenInclude(m => m.Tracks).Include(r => r.Identifiers).SingleAsync();
        Assert.Equal("A,B", release.Media[0].SideNames);
        Assert.Equal(["A", "B"], release.Media[0].Tracks.OrderBy(t => t.Sequence).Select(t => t.Side));
        Assert.NotNull(release.CoverPath);
        Assert.Equal(1, _images.Calls);

        var reading = await db.CopyRunoutReadings.SingleAsync(r => r.CopyId == result.CopyId);
        Assert.Equal(release.Identifiers[0].Id, reading.MatchedIdentifierId);
    }

    [Fact]
    public async Task Covers_are_downloaded_once_per_release()
    {
        var details = Build.Details("Harbour Lights");
        await _writer.AddCopyAsync(details, new CopyDraft());
        await _writer.AddCopyAsync(details, new CopyDraft());
        Assert.Equal(1, _images.Calls);
    }

    [Fact]
    public async Task Undo_removes_the_copy_and_an_orphaned_release()
    {
        var result = await _writer.AddCopyAsync(Build.Details("Harbour Lights"), new CopyDraft());
        await _writer.UndoAddAsync(result.CopyId);
        await using var db = _db.CreateDbContext();
        Assert.Equal(0, await db.Releases.CountAsync());
    }

    [Fact]
    public async Task Undo_reopens_the_wishlist_entry_it_closed()
    {
        var details = Build.Details("Salt & Static", sourceId: "4004");
        await _writer.AddToWishlistAsync(details, WishlistPriority.Medium);
        var added = await _writer.AddCopyAsync(details, new CopyDraft());
        await _writer.UndoAddAsync(added.CopyId);
        await using var db = _db.CreateDbContext();
        Assert.Null((await db.WishlistEntries.SingleAsync()).BoughtAt);
    }
}
