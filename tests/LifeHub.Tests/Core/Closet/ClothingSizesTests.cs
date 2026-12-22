using LifeHub.Core.Closet;

namespace LifeHub.Tests.Core.Closet;

public class ClothingSizesTests
{
    [Theory]
    [InlineData("M", "M")]
    [InlineData(" size:  medium ", "M")]
    [InlineData("X-Large", "XL")]
    [InlineData("2XL", "XXL")]
    [InlineData("XXXL", "3XL")]
    [InlineData("LT", "LT")]
    [InlineData("S/M", "S/M")]
    [InlineData("32 x 30", "32x30")]
    [InlineData("W32 L30", "32x30")]
    [InlineData("32/30", "32x30")]
    [InlineData("US 10.5", "10.5")]
    [InlineData("9 EE", "9 EE")]
    [InlineData("34", "34")]
    [InlineData("15.5 32/33", "15.5 32/33")]
    [InlineData("EU 43", "EU 43")]
    [InlineData("OSFA", "One size")]
    public void Writes_a_tag_size_one_way(string tag, string size) => Assert.Equal(size, ClothingSizes.Clean(tag));

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("100% COTTON")]
    [InlineData("WASH COLD")]
    [InlineData("STYLE 501")]
    [InlineData("40°C")]
    [InlineData("0193")]
    [InlineData("MADE IN VIETNAM")]
    public void Anything_else_on_a_tag_is_not_a_size(string? tag) => Assert.Null(ClothingSizes.Clean(tag));
}
