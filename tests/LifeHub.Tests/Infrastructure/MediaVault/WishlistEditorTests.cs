using LifeHub.Core.MediaVault;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace LifeHub.Tests.Infrastructure.MediaVault;

public sealed class WishlistEditorTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly InMemoryStorage _storage = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 9, 12, 0, 0));
    private readonly LibraryWriter _writer;
    private readonly LibraryEditor _editor;

    public WishlistEditorTests()
    {
        _writer = new LibraryWriter(_db, _storage, new StubImageFetcher(), _clock, NullLogger<LibraryWriter>.Instance);
        _editor = new LibraryEditor(_db, _storage, _clock);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Changing_priority_updates_only_that_entry()
    {
        var a = await _writer.AddToWishlistAsync(Build.Details("Salt & Static", sourceId: "1"), WishlistPriority.Low);
        var b = await _writer.AddToWishlistAsync(Build.Details("Night Ferry", sourceId: "2"), WishlistPriority.Low);

        await _editor.SetWishlistPriorityAsync(a, WishlistPriority.High);

        await using var db = _db.CreateDbContext();
        Assert.Equal(WishlistPriority.High, (await db.WishlistEntries.FindAsync(a))!.Priority);
        Assert.Equal(WishlistPriority.Low, (await db.WishlistEntries.FindAsync(b))!.Priority);
    }

    [Fact]
    public async Task Removing_a_wish_for_a_release_nobody_owns_drops_the_release_too()
    {
        var id = await _writer.AddToWishlistAsync(Build.Details("Salt & Static", sourceId: "1"), WishlistPriority.Medium);

        await _editor.RemoveFromWishlistAsync(id);

        await using var db = _db.CreateDbContext();
        Assert.Equal(0, await db.WishlistEntries.CountAsync());
        Assert.Equal(0, await db.Releases.CountAsync());
    }

    [Fact]
    public async Task Removing_a_wish_keeps_a_release_that_has_copies()
    {
        var details = Build.Details("Salt & Static", sourceId: "1");
        await _writer.AddCopyAsync(details, new CopyDraft());
        var id = await _writer.AddToWishlistAsync(details, WishlistPriority.Medium);

        await _editor.RemoveFromWishlistAsync(id);

        await using var db = _db.CreateDbContext();
        Assert.Equal(1, await db.Releases.CountAsync());
        Assert.Equal(1, await db.Copies.CountAsync());
    }
}
