using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Tests.Core.MediaVault;

public class ListParserTests
{
    [Theory]
    [InlineData("The Lantern Choir – Harbour Lights", "The Lantern Choir", "Harbour Lights")]   // en dash
    [InlineData("The Lantern Choir — Harbour Lights", "The Lantern Choir", "Harbour Lights")]   // em dash
    [InlineData("The Lantern Choir - Harbour Lights", "The Lantern Choir", "Harbour Lights")]   // spaced hyphen
    [InlineData("The Lantern Choir–Harbour Lights", "The Lantern Choir", "Harbour Lights")]     // unspaced en dash
    [InlineData("Jay-Z - The Blueprint", "Jay-Z", "The Blueprint")]                             // hyphen inside a name
    [InlineData("1. Mira Okafor – Salt & Static", "Mira Okafor", "Salt & Static")]              // numbered list
    [InlineData("• Mira Okafor – “Salt & Static”", "Mira Okafor", "Salt & Static")]             // bullet + quotes
    [InlineData("Low Orbit - Lift-Off - Deluxe", "Low Orbit", "Lift-Off - Deluxe")]             // only the first separator splits
    public void Lines_split_into_artist_and_title(string line, string artist, string title)
    {
        var parsed = ListParser.ParseLine(1, line);
        Assert.True(parsed.IsValid);
        Assert.Equal(artist, parsed.Artist);
        Assert.Equal(title, parsed.Title);
    }

    [Theory]
    [InlineData("Jay-Z The Blueprint")]
    [InlineData("Harbour Lights")]
    [InlineData(" – Harbour Lights")]
    public void Lines_without_a_separator_are_flagged(string line)
    {
        var parsed = ListParser.ParseLine(3, line);
        Assert.False(parsed.IsValid);
        Assert.NotNull(parsed.Error);
        Assert.Equal(3, parsed.LineNumber);
    }

    [Fact]
    public void Blank_lines_and_comments_are_skipped_and_line_numbers_kept()
    {
        var lines = ListParser.Parse("# shelf 2\r\nA – B\r\n\r\nC — D\n");
        Assert.Equal(2, lines.Count);
        Assert.Equal(2, lines[0].LineNumber);
        Assert.Equal(4, lines[1].LineNumber);
    }
}
