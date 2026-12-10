using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Tests.Core.MediaVault;

public sealed class PlayTimeTests
{
    [Theory]
    [InlineData(5, "5 min")]
    [InlineData(59, "59 min")]
    [InlineData(60, "1 h")]
    [InlineData(200, "3 h 20 min")]
    [InlineData(1440, "24 h")]
    public void Lengths_read_naturally(int minutes, string expected) => Assert.Equal(expected, PlayTime.Format(minutes));

    [Theory]
    [InlineData(0, false)]
    [InlineData(-5, false)]
    [InlineData(1, true)]
    [InlineData(1440, true)]
    [InlineData(1441, false)]
    public void A_session_is_one_minute_to_a_day(int minutes, bool valid) => Assert.Equal(valid, PlayTime.IsValid(minutes));

    [Fact]
    public void Plays_without_a_length_add_nothing() =>
        Assert.Equal(75, PlayTime.Total([new Play { Minutes = 30 }, new Play(), new Play { Minutes = 45 }]));
}
