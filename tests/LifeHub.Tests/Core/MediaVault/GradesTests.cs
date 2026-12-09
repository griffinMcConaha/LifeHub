using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Tests.Core.MediaVault;

public class GradesTests
{
    [Fact]
    public void Display_shows_abbreviation_and_full_name()
    {
        Assert.Equal("VG+ · Very Good Plus", Grades.Display(MediaCondition.VeryGoodPlus));
        Assert.Equal("Needs grading", Grades.Display((MediaCondition?)null));
        Assert.Equal("No cover", Grades.Display(SleeveCondition.NoCover));
    }

    [Theory]
    [InlineData("Very Good Plus (VG+)", MediaCondition.VeryGoodPlus)]
    [InlineData("Very Good (VG)", MediaCondition.VeryGood)]
    [InlineData("Near Mint (NM or M-)", MediaCondition.NearMint)]
    [InlineData("Mint (M)", MediaCondition.Mint)]
    [InlineData("Good Plus (G+)", MediaCondition.GoodPlus)]
    [InlineData("Poor (P)", MediaCondition.Poor)]
    public void Discogs_condition_strings_parse(string value, MediaCondition expected) =>
        Assert.Equal(expected, Grades.ParseDiscogsMedia(value));

    [Theory]
    [InlineData("Generic", SleeveCondition.Generic)]
    [InlineData("Not Graded", SleeveCondition.NotGraded)]
    [InlineData("No Cover", SleeveCondition.NoCover)]
    [InlineData("Fair (F)", SleeveCondition.Fair)]
    public void Sleeve_only_values_parse(string value, SleeveCondition expected) =>
        Assert.Equal(expected, Grades.ParseDiscogsSleeve(value));

    [Fact]
    public void Media_cannot_be_generic_and_blank_is_ungraded()
    {
        Assert.Null(Grades.ParseDiscogsMedia("Generic"));
        Assert.Null(Grades.ParseDiscogsMedia(""));
    }

    [Fact]
    public void Every_grade_has_a_guide()
    {
        foreach (var g in Grades.MediaScale)
        {
            Assert.False(string.IsNullOrWhiteSpace(Grades.Info(g).MediaGuide));
            Assert.False(string.IsNullOrWhiteSpace(Grades.Info(g).SleeveGuide));
        }
    }

    [Fact]
    public void Writes_back_in_discogs_format() => Assert.Equal("Near Mint (NM or M-)", Grades.ToDiscogs(MediaCondition.NearMint));
}
