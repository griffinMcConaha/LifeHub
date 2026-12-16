using LifeHub.Core.MediaVault;
using LifeHub.Web.MediaVault;
using LifeHub.Web.Shell;

namespace LifeHub.Tests.Web;

public sealed class CopyLabelsTests
{
    [Theory]
    [InlineData(ReleaseFormat.Vinyl, "Record grade", "Sleeve grade")]
    [InlineData(ReleaseFormat.CD, "Disc grade", "Case & insert grade")]
    [InlineData(ReleaseFormat.Cassette, "Tape grade", "Case & J-card grade")]
    public void Grades_are_named_for_the_format(ReleaseFormat format, string media, string sleeve)
    {
        var labels = GradeLabels.For(format);
        Assert.Equal((media, sleeve), (labels.MediaGrade, labels.SleeveGrade));
    }

    [Fact]
    public void Only_music_is_graded()
    {
        Assert.True(GradeLabels.Graded(MediaType.Music));
        Assert.False(GradeLabels.Graded(MediaType.Game));
        Assert.False(GradeLabels.Graded(MediaType.Book));
    }

    [Fact]
    public void Inherited_and_unknown_copies_have_no_price()
    {
        Assert.True(AcquisitionText.HasPrice(null));
        Assert.False(AcquisitionText.HasPrice(Acquisition.Inherited));
        Assert.True(AcquisitionText.HasPlaceAndDate(Acquisition.Inherited));
        Assert.False(AcquisitionText.HasPlaceAndDate(Acquisition.Unknown));
        Assert.Equal("From", AcquisitionText.PlaceLabel(Acquisition.Inherited));
        Assert.Equal("Inherited from Grandpa", AcquisitionText.Summary(Acquisition.Inherited, "$0.00", "Grandpa"));
        Assert.Equal("Don't know", AcquisitionText.Summary(Acquisition.Unknown, "—", null));
        Assert.Equal("$12.00 at Amoeba", AcquisitionText.Summary(null, "$12.00", "Amoeba"));
    }

    [Fact]
    public void A_cleared_notification_comes_back_when_its_text_changes()
    {
        var a = new ShellNotification("To review", "4 transactions", "i", "/finance");
        Assert.Equal(a.DismissKey, (a with { Icon = "other" }).DismissKey);
        Assert.NotEqual(a.DismissKey, (a with { Detail = "5 transactions" }).DismissKey);
        Assert.StartsWith("notif:", a.DismissKey, StringComparison.Ordinal);
    }
}
