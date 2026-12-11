using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.MediaVault;

public sealed class ShelfMapTests
{
    private static int _ids;

    private static Release On(string shelf, string title, string sortArtist, int? year)
    {
        var r = Build.Release(title, sortArtist);
        r.Year = year;
        r.Copies.Add(new Copy { Id = ++_ids, Shelf = shelf });
        return r;
    }

    [Fact]
    public void Shelves_sort_naturally_records_file_by_artist_then_year_and_unshelved_come_last()
    {
        var releases = new[]
        {
            On("Shelf 10", "Late", "Zed", 2001),
            On("Shelf 2", "Second", "Okafor, Mira", 2018),
            On("Shelf 2", "First", "Okafor, Mira", 2016),
            On("Shelf 2", "Ada", "Brightwater, Ada", null),
            On("  ", "Loose", "Vale, Juniper", 1971),
        };

        var map = ShelfMap.Build(releases);

        Assert.Equal(["Shelf 2", "Shelf 10", "Not on a shelf"], map.Select(g => g.Label));
        Assert.Equal(["Ada", "First", "Second"], map[0].Entries.Select(e => e.Title));
        Assert.Equal("B–O", map[0].Range);
        Assert.True(map[^1].IsUnshelved);
    }

    [Theory]
    [InlineData("Émile", "E")]
    [InlineData("10cc", "#")]
    [InlineData("okafor", "O")]
    public void Divider_letters_ignore_accents_and_put_numbers_under_hash(string sort, string letter) =>
        Assert.Equal(letter, ShelfMap.Letter(sort));
}
