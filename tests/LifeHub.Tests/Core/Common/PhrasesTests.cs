using LifeHub.Core.Common;

namespace LifeHub.Tests.Core.Common;

public class PhrasesTests
{
    [Theory]
    [InlineData(0, "0 tasks")]
    [InlineData(1, "1 task")]
    [InlineData(2, "2 tasks")]
    [InlineData(1240, "1240 tasks")]
    public void Counts_with_a_plural(int n, string text) => Assert.Equal(text, Phrases.Count(n, "task"));

    [Theory]
    [InlineData(1, "1 play")]
    [InlineData(1240, "1,240 plays")]
    public void Groups_thousands_when_asked(int n, string text) => Assert.Equal(text, Phrases.Count(n, "play", grouped: true));

    [Theory]
    [InlineData(1, "once")]
    [InlineData(2, "twice")]
    [InlineData(5, "5 times")]
    public void Says_how_often(int n, string text) => Assert.Equal(text, Phrases.Times(n));

    [Theory]
    [InlineData("", "")]
    [InlineData("a", "a")]
    [InlineData("a b", "a and b")]
    [InlineData("a b c", "a, b and c")]
    [InlineData("a b c d", "a, b, c and d")]
    public void Joins_a_list(string parts, string text) =>
        Assert.Equal(text, Phrases.Join(parts.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

    [Theory]
    [InlineData(1, "1st")]
    [InlineData(2, "2nd")]
    [InlineData(3, "3rd")]
    [InlineData(4, "4th")]
    [InlineData(11, "11th")]
    [InlineData(12, "12th")]
    [InlineData(13, "13th")]
    [InlineData(21, "21st")]
    [InlineData(22, "22nd")]
    [InlineData(31, "31st")]
    public void Ordinals(int n, string text) => Assert.Equal(text, Phrases.Ordinal(n));

    [Theory]
    [InlineData("", "")]
    [InlineData("a", "A")]
    [InlineData("the week", "The week")]
    public void Capitalizes_the_first_letter(string text, string expected) => Assert.Equal(expected, Phrases.Capitalize(text));

    [Fact]
    public void Dollars_carry_a_true_minus_sign()
    {
        Assert.Equal("$1,234.50", Dollars.Exact(1234.5m));
        Assert.Equal("−$5.00", Dollars.Exact(-5m));
        Assert.Equal("$1,235", Dollars.Whole(1234.6m));
        Assert.Equal("−$5", Dollars.Whole(-5.2m));
    }
}
