using LifeHub.Web.Shell;

namespace LifeHub.Tests.Web;

public class SettingsSectionsTests
{
    /// <summary>Every anchor the one-page Settings had; bookmarks and old notes may still use them.</summary>
    [Theory]
    [InlineData("#backups", "/settings/backups")]
    [InlineData("#export", "/settings/export")]
    [InlineData("#discogs", "/settings/discogs")]
    [InlineData("#appearance", "/settings/appearance")]
    [InlineData("#streaming", "/settings/streaming")]
    [InlineData("#finance", "/settings/finance")]
    [InlineData("#lifeos", "/settings/lifeos")]
    [InlineData("#reminders", "/settings/reminders")]
    [InlineData("#digest", "/settings/reminders")]
    [InlineData("#ask", "/settings/ask")]
    [InlineData("#photo-reader", "/settings/ask")]
    [InlineData("#calendar-feed", "/settings/calendar")]
    [InlineData("#google-calendar", "/settings/calendar")]
    [InlineData("#tokens", "/settings/tokens")]
    public void Old_one_page_links_still_open_the_right_page(string anchor, string expected) =>
        Assert.Equal(expected, SettingsSections.ForAnchor(anchor)?.Href);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("#nothing-here")]
    public void Anything_else_stays_on_the_list(string? anchor) =>
        Assert.Null(SettingsSections.ForAnchor(anchor));

    [Fact]
    public void Keys_and_anchors_are_unique()
    {
        var all = SettingsSections.All.SelectMany(s => s.Anchors.Prepend(s.Key)).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
    }

    [Fact]
    public void Breadcrumbs_name_the_section() =>
        Assert.Equal(["Settings", "Backups"], NavRegistry.TrailFor("settings/backups").Select(t => t.Title));
}
