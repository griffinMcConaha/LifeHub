using LifeHub.Core.MediaVault.Entities;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Infrastructure.MediaVault;

/// <summary>Collection stickers (decision 064): what a sticker's code opens, and changing it later.</summary>
public sealed class CollectionTagTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 17, 16, 0, 0));
    private readonly CollectionTagService _tags;

    public CollectionTagTests() => _tags = new CollectionTagService(_db, _clock);

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_new_sticker_gets_a_short_readable_code_and_is_named_for_its_collection()
    {
        var tag = await _tags.CreateAsync(TagCollection.Vinyl);

        Assert.Equal(CollectionTag.NewCodeLength, tag.Code.Length);
        Assert.True(CollectionTag.IsValidCode(tag.Code));
        Assert.DoesNotContain(tag.Code, c => "01ilo".Contains(c, StringComparison.Ordinal));
        Assert.Equal("Vinyl", tag.Name);
        Assert.Equal(_clock.Now, tag.CreatedAt);
        Assert.Null(tag.LastTappedAt);
    }

    [Fact]
    public async Task Codes_dont_repeat()
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < 40; i++) Assert.True(codes.Add((await _tags.CreateAsync(TagCollection.Books)).Code));
    }

    [Fact]
    public async Task The_starter_set_is_vinyl_cds_movies_games_and_books_once_each()
    {
        await _tags.CreateAsync(TagCollection.Cds, "Living room CDs");

        var made = await _tags.CreateStarterSetAsync();
        Assert.Equal([TagCollection.Vinyl, TagCollection.Movies, TagCollection.Games, TagCollection.Books], made.Select(t => t.Collection));

        Assert.Empty(await _tags.CreateStarterSetAsync());
        var all = await _tags.ListAsync();
        Assert.Equal(5, all.Count);
        Assert.Equal(["Vinyl", "Living room CDs", "Movies & TV", "Games", "Books"], all.Select(t => t.Name));
    }

    [Fact]
    public async Task A_tap_returns_what_the_sticker_opens_and_notes_when()
    {
        var tag = await _tags.CreateAsync(TagCollection.Games);
        _clock.Now = _clock.Now.AddHours(2);

        var tapped = await _tags.TapAsync(tag.Code.ToUpperInvariant());

        Assert.NotNull(tapped);
        Assert.Equal(TagCollection.Games, tapped.Collection);
        Assert.Equal(_clock.Now, (await _tags.FindAsync(tag.Code))!.LastTappedAt);
    }

    [Theory]
    [InlineData("zzzzzz")]
    [InlineData("abc")]
    [InlineData("has space")]
    [InlineData("../../etc")]
    [InlineData("")]
    public async Task A_code_that_isnt_set_up_or_isnt_a_code_opens_nothing(string code) =>
        Assert.Null(await _tags.TapAsync(code));

    [Fact]
    public async Task Pointing_a_sticker_elsewhere_keeps_its_code_and_a_name_that_echoed_the_old_collection_follows()
    {
        var tag = await _tags.CreateAsync(TagCollection.Vinyl);
        var named = await _tags.CreateAsync(TagCollection.Vinyl, "Shelf 2");

        Assert.True(await _tags.UpdateAsync(tag.Id, TagCollection.Cds, tag.Name));
        Assert.True(await _tags.UpdateAsync(named.Id, TagCollection.Cassettes, named.Name));

        var moved = await _tags.FindAsync(tag.Code);
        Assert.Equal(TagCollection.Cds, moved!.Collection);
        Assert.Equal("CDs", moved.Name);
        Assert.Equal("Shelf 2", (await _tags.FindAsync(named.Code))!.Name);
        Assert.False(await _tags.UpdateAsync(9999, TagCollection.Books, null));
    }

    [Fact]
    public async Task A_sticker_written_before_can_be_set_up_with_its_own_code_but_only_once()
    {
        var tag = await _tags.CreateAsync(TagCollection.Books, code: "ABCD23");
        Assert.Equal("abcd23", tag.Code);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _tags.CreateAsync(TagCollection.Games, code: "abcd23"));
        await Assert.ThrowsAsync<ArgumentException>(() => _tags.CreateAsync(TagCollection.Games, code: "no/slashes"));
    }

    [Fact]
    public async Task Removing_a_sticker_frees_its_code_to_be_set_up_again()
    {
        var tag = await _tags.CreateAsync(TagCollection.Movies);
        await _tags.DeleteAsync(tag.Id);

        Assert.Null(await _tags.TapAsync(tag.Code));
        var again = await _tags.CreateAsync(TagCollection.Wishlist, code: tag.Code);
        Assert.Equal(TagCollection.Wishlist, again.Collection);
    }

    [Fact]
    public async Task Names_are_trimmed_and_capped()
    {
        var tag = await _tags.CreateAsync(TagCollection.Music, "  " + new string('x', 100) + "  ");
        Assert.Equal(CollectionTag.MaxNameLength, tag.Name.Length);
        Assert.Equal("All music", (await _tags.CreateAsync(TagCollection.Music, "   ")).Name);
    }

    [Fact]
    public void Tapping_a_sticker_never_drops_the_shared_library_snapshot() =>
        Assert.False(LibraryCacheInterceptor.IsLibraryWrite("UPDATE \"collection_tags\" SET \"LastTappedAt\" = @p0 WHERE \"Id\" = @p1;"));
}
