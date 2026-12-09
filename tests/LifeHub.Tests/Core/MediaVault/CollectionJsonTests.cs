using System.Text.Json;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Export;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.MediaVault;

public class CollectionJsonTests
{
    [Fact]
    public void Exports_stored_facts_with_readable_enums_and_no_derived_values()
    {
        var r = Build.Release("Harbour Lights", "The Lantern Choir");
        r.Id = 7;
        var copy = Build.Copy();
        copy.Id = 3;
        copy.PricePaid = 32m;
        r.Copies.Add(copy);
        var track = new Track { Id = 99, Position = "A1", Title = "Tide", LengthSeconds = 200 };
        r.Media.Add(new Medium { Number = 1, Format = "Vinyl", Tracks = [track] });
        r.Plays.Add(new Play { PlayedAt = new DateTime(2026, 12, 1, 20, 0, 0), Source = PlaySource.NfcTag, CopyId = 3 });

        var json = CollectionJson.Write([r], new HashSet<int> { 99 }, new DateTime(2026, 12, 9));
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal(CollectionJson.FormatName, root.GetProperty("format").GetString());
        var release = root.GetProperty("releases")[0];
        Assert.Equal("Harbour Lights", release.GetProperty("title").GetString());
        Assert.Equal("NfcTag", release.GetProperty("plays")[0].GetProperty("source").GetString());
        Assert.Equal(32m, release.GetProperty("copies")[0].GetProperty("pricePaid").GetDecimal());
        Assert.True(release.GetProperty("media")[0].GetProperty("tracks")[0].GetProperty("favorite").GetBoolean());
        // Counts and "last played" are derived, so they are not written.
        Assert.False(release.TryGetProperty("playCount", out _));
        Assert.DoesNotContain("lastPlayed", json, StringComparison.OrdinalIgnoreCase);
    }
}
