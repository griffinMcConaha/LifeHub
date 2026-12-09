using LifeHub.Core.MediaVault.Services;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.MediaVault;

public class LengthsTests
{
    [Fact]
    public void Header_reads_like_the_tracklist_summary()
    {
        // 2 × LP, 4 sides, 13 tracks, 58:33 in total.
        var release = Build.Release("Harbour Lights");
        release.Media.Add(Build.Medium(1, "LP", ("A1", 270), ("A2", 245), ("A3", 260), ("B1", 300), ("B2", 280), ("B3", 255)));
        release.Media.Add(Build.Medium(2, "LP", ("C1", 240), ("C2", 290), ("C3", 250), ("D1", 310), ("D2", 260), ("D3", 233), ("D4", 320)));

        var summary = Lengths.Summarize(release);

        Assert.Equal(3513, summary.Total.Seconds);
        Assert.Equal("58:33 · 13 tracks · 2 × LP · 4 sides", summary.HeaderDisplay);
    }

    [Fact]
    public void Side_and_disc_lengths_are_summed_separately()
    {
        var release = Build.Release("Sides");
        release.Media.Add(Build.Medium(1, "LP", ("A1", 100), ("A2", 50), ("B1", 200)));
        release.Media.Add(Build.Medium(2, "LP", ("C1", 30), ("D1", 40)));

        var summary = Lengths.Summarize(release);

        Assert.Equal([150, 200], summary.Media[0].Sides.Select(s => s.Length.Seconds));
        Assert.Equal(["A", "B"], summary.Media[0].Sides.Select(s => s.Name));
        Assert.Equal(350, summary.Media[0].Length.Seconds);
        Assert.Equal(70, summary.Media[1].Length.Seconds);
    }

    [Fact]
    public void Tracks_without_a_length_are_excluded_and_the_total_says_at_least()
    {
        var release = Build.Release("Unknown lengths");
        release.Media.Add(Build.Medium(1, "LP", ("A1", 200), ("A2", null), ("B1", 100)));

        var summary = Lengths.Summarize(release);

        Assert.Equal(300, summary.Total.Seconds);
        Assert.True(summary.Total.IsMinimum);
        Assert.Equal("at least 5:00", summary.Total.Display);
        Assert.Equal("at least 3:20", summary.Media[0].Sides[0].Length.Display);
        Assert.Equal("1:40", summary.Media[0].Sides[1].Length.Display);
        Assert.Equal("—", Lengths.Format(null));
    }

    [Fact]
    public void A_release_with_no_known_lengths_shows_a_dash_not_zero()
    {
        var release = Build.Release("Nothing known");
        release.Media.Add(Build.Medium(1, "CD", ("1", null), ("2", null)));
        var summary = Lengths.Summarize(release);
        Assert.Equal("—", summary.Total.Display);
        Assert.Equal("2 tracks · CD", summary.HeaderDisplay);
    }

    [Theory]
    [InlineData(65, "1:05")]
    [InlineData(3513, "58:33")]
    [InlineData(3729, "1:02:09")]
    public void Lengths_format_as_minutes_and_seconds(int seconds, string expected) =>
        Assert.Equal(expected, Lengths.Format(seconds));

    [Theory]
    [InlineData("4:05", 245)]
    [InlineData("1:02:09", 3729)]
    [InlineData("245", 245)]
    [InlineData("", null)]
    [InlineData("abc", null)]
    public void Lengths_parse_from_text(string text, int? expected) => Assert.Equal(expected, Lengths.Parse(text));
}
