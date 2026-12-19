namespace LifeHub.Tests.Web;

/// <summary>The phone tab bar, More and the breadcrumbs as the server renders them (decisions 060 and 071).</summary>
public sealed partial class WebSecurityTests
{
    [Fact]
    public async Task More_is_in_the_top_bar_and_is_current_on_pages_without_a_tab()
    {
        var client = await SignedInClientAsync();

        var settings = await client.GetStringAsync("/settings");
        Assert.Contains("aria-label=\"More, Settings is open\"", settings, StringComparison.Ordinal);
        Assert.Contains("aria-haspopup=\"dialog\" aria-expanded=\"false\"", settings, StringComparison.Ordinal);

        var home = await client.GetStringAsync("/");
        Assert.Contains("aria-label=\"More\"", home, StringComparison.Ordinal);
        Assert.Matches("<a href=\"/\" class=\"tab-link active\" aria-current=\"page\"", home);
    }

    [Fact]
    public async Task New_pages_are_in_the_sidebar_and_their_breadcrumb_is_the_page()
    {
        var client = await SignedInClientAsync();
        var tags = await client.GetStringAsync("/media/tags");
        Assert.Contains("href=\"/media/played\"", tags, StringComparison.Ordinal);
        Assert.Contains("<span aria-current=\"page\">NFC tags</span>", tags, StringComparison.Ordinal);
    }
}
