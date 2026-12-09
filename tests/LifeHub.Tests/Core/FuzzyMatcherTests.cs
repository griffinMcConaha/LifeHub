using LifeHub.Core.Common;

namespace LifeHub.Tests.Core;

public class FuzzyMatcherTests
{
    [Fact]
    public void Empty_query_matches_everything_with_zero_score()
    {
        var match = FuzzyMatcher.Match("", "Library");
        Assert.NotNull(match);
        Assert.Equal(0, match.Score);
    }

    [Fact]
    public void Characters_must_appear_in_order()
    {
        Assert.NotNull(FuzzyMatcher.Match("lbr", "Library"));
        Assert.Null(FuzzyMatcher.Match("rbl", "Library"));
    }

    [Fact]
    public void Matching_ignores_case_and_accents()
    {
        Assert.NotNull(FuzzyMatcher.Match("bjork", "Björk – Homogenic"));
        Assert.NotNull(FuzzyMatcher.Match("HOMO", "Björk – Homogenic"));
    }

    [Fact]
    public void Exact_substring_ranks_above_scattered_match()
    {
        var exact = FuzzyMatcher.Match("wish", "MediaVault › Wishlist")!;
        var scattered = FuzzyMatcher.Match("wish", "Was it something heavy")!;
        Assert.True(exact.Score > scattered.Score);
    }

    [Fact]
    public void Word_starts_rank_above_mid_word_hits()
    {
        var wordStarts = FuzzyMatcher.Match("ba", "Bulk add")!;
        var midWord = FuzzyMatcher.Match("ba", "Cabaret")!;
        Assert.True(wordStarts.Score > midWord.Score);
    }

    [Fact]
    public void Matched_indices_point_at_the_matched_characters()
    {
        var match = FuzzyMatcher.Match("bd", "Bulk add")!;
        Assert.Equal('B', "Bulk add"[match.MatchedIndices[0]]);
        Assert.Equal('d', "Bulk add"[match.MatchedIndices[1]]);
    }
}
