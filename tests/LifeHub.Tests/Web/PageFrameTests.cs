using System.Net;
using System.Text.RegularExpressions;
using LifeHub.Core.Common;
using LifeHub.Web.Shell;

namespace LifeHub.Tests.Web;

/// <summary>One frame on every page (decision 068): one heading, one title format, at most one primary button.</summary>
public sealed partial class WebSecurityTests
{
    private static readonly string[] FramedPages =
    [
        "/", "/calendar", "/closet", "/closet/wear", "/closet/gaps", "/settings", "/settings/reminders", "/not-found",
        "/lifeos/home", "/lifeos/study/labs", "/finance", "/finance/review", "/lifeos/health", "/finance/cashflow", "/finance/recurring", "/finance/spending", "/finance/transactions",
        "/insights", "/insights/ask", "/insights/reminders", "/insights/week", "/insights/year",
        "/lifeos", "/lifeos/board", "/lifeos/goals", "/lifeos/habits", "/lifeos/journal", "/lifeos/people",
        "/lifeos/review", "/lifeos/study", "/lifeos/timeline", "/lifeos/week",
        "/media/add", "/media/bulk", "/media/bulk/discogs", "/media/bulk/paste", "/media/bulk/shelf",
        "/media/discover", "/media/loans", "/media/match-later", "/media/played", "/media/shelves",
        "/media/stats", "/media/streaming", "/media", "/media/wishlist", "/media/price-watch", "/media/tags", "/media/item/not-a-record",
    ];

    [Fact]
    public async Task Every_page_has_one_frame_one_heading_and_one_title_format()
    {
        var client = await SignedInClientAsync();
        var problems = new List<string>();
        foreach (var path in FramedPages)
        {
            var response = await client.GetAsync(path);
            if (response.StatusCode != HttpStatusCode.OK) { problems.Add($"{path}: {response.StatusCode}"); continue; }
            var html = await response.Content.ReadAsStringAsync();

            if (!html.Contains("page-frame", StringComparison.Ordinal)) problems.Add($"{path}: no frame");
            if (html.Contains("page-broken", StringComparison.Ordinal)) problems.Add($"{path}: the page broke while rendering");
            var headings = Regex.Matches(html, "<h1[ >]").Count;
            if (headings != 1) problems.Add($"{path}: {headings} level-one headings");
            var title = WebUtility.HtmlDecode(Regex.Match(html, "<title>([^<]*)</title>").Groups[1].Value);
            if (!title.EndsWith(" · LifeHub", StringComparison.Ordinal)) problems.Add($"{path}: title \"{title}\"");
            foreach (Match header in Regex.Matches(html, "<header class=\"page-header[^\"]*\">(.*?)</header>", RegexOptions.Singleline))
            {
                if (Regex.Matches(header.Groups[1].Value, "btn-primary").Count > 1) problems.Add($"{path}: more than one primary button in the header");
            }
        }
        Assert.Empty(problems);
    }

    [Fact]
    public async Task MediaVault_pages_share_one_tab_row_with_the_seven_browsing_pages()
    {
        var client = await SignedInClientAsync();
        var html = await client.GetStringAsync("/media/discover");

        var nav = Regex.Match(html, "<nav class=\"page-tabs[^\"]*\" aria-label=\"MediaVault pages\">(.*?)</nav>", RegexOptions.Singleline);
        Assert.True(nav.Success, "No MediaVault tab row");
        var tabs = Regex.Matches(nav.Groups[1].Value, "class=\"page-tab\"");
        Assert.Equal(7, tabs.Count);
        Assert.Matches("aria-current=\"page\"[^>]*href=\"/media/discover\"|href=\"/media/discover\"[^>]*aria-current=\"page\"", nav.Groups[1].Value);
        Assert.DoesNotContain("href=\"/media/add\"", nav.Groups[1].Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Home_is_called_Home()
    {
        var client = await SignedInClientAsync();
        var html = await client.GetStringAsync("/");
        Assert.Equal("Home · LifeHub", WebUtility.HtmlDecode(Regex.Match(html, "<title>([^<]*)</title>").Groups[1].Value));
    }
}

public class PageTitleTests
{
    [Theory]
    [InlineData("Spending", "Finance", "Spending · Finance · LifeHub")]
    [InlineData("Finance", "Finance", "Finance · LifeHub")]
    [InlineData("Home", "Home", "Home · LifeHub")]
    [InlineData("LifeHub", null, "LifeHub")]
    [InlineData("Not found", null, "Not found · LifeHub")]
    public void Titles_read_page_then_section_then_LifeHub(string page, string? section, string expected)
    {
        var sec = section is null ? null : NavRegistry.Modules.Concat(NavRegistry.Tools).Single(m => m.Title == section);
        Assert.Equal(expected, PageTitles.For(page, sec));
    }

    [Fact]
    public void MediaVault_tabs_are_the_seven_browsing_pages_and_settings_has_none()
    {
        var media = NavRegistry.SectionFor("media/stats");
        Assert.NotNull(media);
        Assert.Equal(["Library", "Discover", "Stats", "Spotify & Steam", "Shelf map", "Lent out", "Wishlist"],
            NavRegistry.TabsFor(media).Select(t => t.Title));
        Assert.Empty(NavRegistry.TabsFor(NavRegistry.SectionFor("settings/reminders")!));
    }

    [Theory]
    [InlineData(9, 5, "9:05 AM")]
    [InlineData(13, 0, "1:00 PM")]
    [InlineData(0, 30, "12:30 AM")]
    public void Times_are_shown_on_a_12_hour_clock(int hour, int minute, string expected) =>
        Assert.Equal(expected, Clocks.Time(new TimeOnly(hour, minute)));

    [Fact]
    public void A_range_reads_from_to()
    {
        Assert.Equal("9:00 AM to 10:30 AM", Clocks.Range(new TimeOnly(9, 0), new TimeOnly(10, 30)));
        Assert.Equal("9:00 AM", Clocks.Range(new TimeOnly(9, 0), new TimeOnly(9, 0)));
    }
}
