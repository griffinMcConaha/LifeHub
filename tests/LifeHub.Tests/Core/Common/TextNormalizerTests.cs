using LifeHub.Core.Common;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.Common;

/// <summary>An emoji (two UTF-16 chars) in a title used to throw, which broke search, matching and syncing.</summary>
public sealed class TextNormalizerTests
{
    [Theory]
    [InlineData("Café 💿", "CAFE 💿")]
    [InlineData("🎸 Björk", "🎸 BJORK")]
    [InlineData("👩‍👩‍👧 Family", "👩‍👩‍👧 FAMILY")]
    public void Fold_keeps_emoji_and_still_strips_accents(string input, string expected)
    {
        var folded = TextNormalizer.Fold(input);
        Assert.Equal(expected, folded);
        Assert.Equal(input.Length, folded.Length);
    }

    [Fact]
    public void Fold_does_not_throw_on_a_lone_half_of_an_emoji()
    {
        var broken = "Bad " + "💿"[0];
        Assert.Equal("BAD " + "💿"[0], TextNormalizer.Fold(broken));
    }

    [Fact]
    public void Loose_keys_ignore_emoji_like_other_symbols()
    {
        Assert.Equal(TextNormalizer.LooseKey("Café Tacvba"), TextNormalizer.LooseKey("Café Tacvba 💿"));
    }

    [Fact]
    public void Search_finds_a_title_with_an_emoji()
    {
        Assert.NotNull(FuzzyMatcher.Match("road", "Abbey Road 🍎"));
        Assert.NotNull(FuzzyMatcher.Match("🍎", "Abbey Road 🍎"));
    }

    [Fact]
    public void Streaming_matches_an_owned_album_with_an_emoji_in_its_title()
    {
        var release = Build.Release("Blue Hours 🌙", "Ada Brightwater Quartet");
        release.MediaType = MediaType.Music;
        release.Copies.Add(Build.Copy());
        var tiles = LibraryTiles.Build([release]);

        Assert.NotNull(StreamingMatch.FindAlbum(tiles, "Blue Hours 🌙", "Ada Brightwater Quartet"));
    }
}
