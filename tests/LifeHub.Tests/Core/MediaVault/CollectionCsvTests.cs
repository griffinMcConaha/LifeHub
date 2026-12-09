using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Export;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.MediaVault;

public class CollectionCsvTests
{
    [Fact]
    public void Writes_header_and_one_row_per_copy()
    {
        var release = Build.Release("Salt, Static & \"Smoke\"", "Mira Okafor", discogsId: 4242);
        release.LabelName = "Tidewater";
        release.CatalogNumber = "TW-001";
        var copy = Build.Copy(MediaCondition.VeryGoodPlus, SleeveCondition.Generic, new DateTime(2026, 3, 4));
        copy.Shelf = "Shelf 2";
        copy.PricePaid = 24.5m;
        copy.Release = release;

        var csv = CollectionCsv.Write([copy]);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("Artist,Title,Label,Catalog #,Format,Media grade,Sleeve grade,Shelf,Price paid,Added,Discogs release ID", lines[0]);
        Assert.Equal("Mira Okafor,\"Salt, Static & \"\"Smoke\"\"\",Tidewater,TW-001,Vinyl,VG+,Generic,Shelf 2,24.50,2026-03-04,4242", lines[1]);
    }

    [Fact]
    public void Ungraded_copies_leave_grades_blank()
    {
        var release = Build.Release("X");
        var copy = Build.Copy(null, null);
        copy.Release = release;
        var row = CollectionCsv.Write([copy]).Split("\r\n")[1];
        Assert.Contains("Vinyl,,,", row);
    }

    [Theory]
    [InlineData("=HYPERLINK(\"x\")", "\"'=HYPERLINK(\"\"x\"\")\"")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("-12.50", "-12.50")]
    public void Formula_injection_is_neutralised(string input, string expected) =>
        Assert.Equal(expected, CollectionCsv.Escape(input));
}
