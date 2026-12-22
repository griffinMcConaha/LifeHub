using LifeHub.Core.Common;

namespace LifeHub.Tests.Core.Common;

public class TypedTextTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("  shelf 2 ", "shelf 2")]
    public void Blank_is_nothing_and_the_rest_is_trimmed(string? typed, string? kept)
    {
        Assert.Equal(kept, TypedText.OrNull(typed));
        Assert.Equal(kept, TypedText.OrNull(typed, 100));
    }

    [Theory]
    [InlineData("  abcdef ", 4, "abcd")]
    [InlineData("  abcd ", 4, "abcd")]
    [InlineData("  ", 4, "")]
    public void Cuts_to_the_limit_after_trimming(string typed, int max, string kept) => Assert.Equal(kept, TypedText.Trimmed(typed, max));
}
