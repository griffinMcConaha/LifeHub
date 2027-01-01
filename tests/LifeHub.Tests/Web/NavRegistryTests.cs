using System.Reflection;
using LifeHub.Web.Shell;
using Microsoft.AspNetCore.Components;

namespace LifeHub.Tests.Web;

public class NavRegistryTests
{
    [Theory]
    [InlineData("media", "media")]
    [InlineData("media/bulk", "media")]
    [InlineData("finance", "finance")]
    [InlineData("lifeos/today", "lifeos")]
    [InlineData("", null)]
    [InlineData("settings", null)]
    [InlineData("mediavault-not-a-module", null)]
    public void Module_comes_from_the_first_path_segment(string path, string? expected) =>
        Assert.Equal(expected, NavRegistry.ModuleFor(path));

    [Fact]
    public void Breadcrumbs_include_the_module_and_the_sub_page()
    {
        var trail = NavRegistry.TrailFor("media/bulk?tab=discogs");
        Assert.Equal(["MediaVault", "Bulk add"], trail.Select(t => t.Title));
    }

    [Fact]
    public void Every_palette_navigation_command_is_in_a_visible_menu()
    {
        var visible = NavRegistry.Modules.Concat(NavRegistry.Tools)
            .SelectMany(n => n.Children.Prepend(n))
            .Select(n => n.Href)
            .ToHashSet();
        var paletteHrefs = PaletteCommands.All
            .Where(c => c.Group == PaletteCommands.GoToGroup)
            .Select(c => c.Href!);
        Assert.All(paletteHrefs, href => Assert.Contains(href, visible));
    }

    // ---------- Every page has a place in the menus (decision 060) ----------

    /// <summary>Pages that are deliberately not in any menu: sign-in, first-run setup and error pages.</summary>
    private static readonly HashSet<string> OutsideTheMenus = ["/Error", "/account/login", "/setup", "/not-found"];

    private static IEnumerable<NavItem> Everything(IEnumerable<NavItem> items) =>
        items.SelectMany(i => Everything(i.Children).Prepend(i));

    private static IEnumerable<string> Routes() =>
        typeof(NavRegistry).Assembly.GetTypes()
            .SelectMany(t => t.GetCustomAttributes<RouteAttribute>())
            .Select(r => r.Template)
            .Distinct();

    [Fact]
    public void Every_page_without_a_parameter_is_in_the_menus()
    {
        var inMenus = Everything(NavRegistry.Modules.Concat(NavRegistry.Tools)).Select(n => n.Href).ToHashSet();
        var missing = Routes().Where(r => !r.Contains('{') && !OutsideTheMenus.Contains(r) && !inMenus.Contains(r)).ToList();
        Assert.True(missing.Count == 0, "Not in NavRegistry: " + string.Join(", ", missing));
    }

    [Theory]
    [InlineData("media/item/abc-123", "MediaVault,Library")]
    [InlineData("media/tap/42", "MediaVault,Log a play")]
    [InlineData("settings/backups", "Settings,Backups")]
    public void Pages_with_a_parameter_lead_back_to_their_section(string path, string expected) =>
        Assert.Equal(expected.Split(','), NavRegistry.TrailFor(path).Select(t => t.Title));

    [Fact]
    public void Every_page_with_a_parameter_has_a_breadcrumb_trail()
    {
        foreach (var route in Routes().Where(r => r.Contains('{')))
        {
            var path = System.Text.RegularExpressions.Regex.Replace(route, "{[^}]+}", "1");
            if (path.StartsWith("/settings/", StringComparison.Ordinal)) path = "/settings/backups";
            Assert.True(NavRegistry.TrailFor(path).Count >= 2, $"{route} has no trail below its section");
        }
    }

    [Theory]
    [InlineData("media/tags", "MediaVault,NFC tags")]
    [InlineData("media/played?via=nfc", "MediaVault,Log a play")]
    [InlineData("media/bulk/paste", "MediaVault,Bulk add,Paste a list")]
    [InlineData("media/bulk/discogs", "MediaVault,Bulk add,Import from Discogs")]
    [InlineData("media", "MediaVault")]
    [InlineData("lifeos", "LifeOS")]
    [InlineData("insights/year", "Insights,Year in review")]
    [InlineData("calendar", "Calendar")]
    [InlineData("cavs", "Cavs")]
    [InlineData("", "Home")]
    public void Breadcrumbs_follow_the_page_down_every_level(string path, string expected) =>
        Assert.Equal(expected.Split(','), NavRegistry.TrailFor(path).Select(t => t.Title));

    [Theory]
    [InlineData("media", "Library")]
    [InlineData("media?tab=games", "Library")]
    [InlineData("media/item/abc", "Library")]
    [InlineData("media/stats", "Stats")]
    [InlineData("media/bulk/shelf", "Bulk add")]
    [InlineData("media/tap/3", "Log a play")]
    [InlineData("lifeos", "Today")]
    [InlineData("lifeos/board", "Tasks")]
    [InlineData("lifeos/tasks", "Tasks")]
    [InlineData("finance", "Dashboard")]
    [InlineData("finance/recurring", "Recurring")]
    public void Exactly_one_sub_page_is_current(string path, string expected)
    {
        var parent = NavRegistry.TrailFor(path)[0];
        var current = parent.Children.Where(c => NavRegistry.IsChildActive(parent, c, path)).Select(c => c.Title);
        Assert.Equal([expected], current);
    }

    [Fact]
    public void A_record_page_is_not_mistaken_for_another_sub_page()
    {
        // The sidebar used to check /media/release, so no sub-page was highlighted on a record.
        Assert.True(NavRegistry.IsChildActive(NavRegistry.MediaVault, NavRegistry.MediaLibrary, "media/item/xyz"));
        Assert.False(NavRegistry.IsChildActive(NavRegistry.MediaVault, NavRegistry.MediaLibrary, "media/discover"));
    }

    // ---------- Phone tab bar and More ----------

    [Fact]
    public void Every_section_and_sub_page_is_on_the_phone_tab_bar_or_in_More()
    {
        var reachable = NavRegistry.PhoneTabs.Select(t => t.Item)
            .Concat(NavRegistry.MoreShortcuts)
            .Concat(NavRegistry.MoreGroups.SelectMany(g => g.Children))
            .Select(n => n.Href)
            .ToHashSet();
        // Settings' own sections are listed on the Settings page, a tap from the More sheet.
        var expected = NavRegistry.Modules.Concat(NavRegistry.Tools)
            .SelectMany(top => top == NavRegistry.Settings ? [top] : top.Children.Prepend(top));
        Assert.All(expected, n => Assert.Contains(n.Href, reachable));
    }

    [Fact]
    public void Calendar_closet_cavs_insights_and_settings_are_one_tap_into_More()
    {
        Assert.Equal(["Calendar", "Closet", "Cavs", "Insights", "Settings"], NavRegistry.MoreShortcuts.Select(n => n.Title));
        Assert.Contains(NavRegistry.Insights, NavRegistry.MoreGroups);
        Assert.DoesNotContain(NavRegistry.Settings, NavRegistry.MoreGroups);
    }

    [Fact]
    public void The_tab_bar_fits_a_small_phone_with_room_for_a_44px_tap()
    {
        // Tabs and Quick add share the width of a 320 px phone, less 16 px of padding.
        var slots = NavRegistry.PhoneTabs.Count + 1;
        Assert.True((320 - 16) / slots >= 44, $"{slots} slots leave less than 44 px each");
        Assert.InRange(NavRegistry.PhoneTabsBeforeQuickAdd, 0, NavRegistry.PhoneTabs.Count);
    }

    [Fact]
    public void Quick_add_is_in_the_middle_of_the_tab_bar()
    {
        // Decision 071: as many tabs on each side of Quick add.
        Assert.Equal(NavRegistry.PhoneTabsBeforeQuickAdd, NavRegistry.PhoneTabs.Count - NavRegistry.PhoneTabsBeforeQuickAdd);
    }

    [Theory]
    [InlineData("", "Home")]
    [InlineData("lifeos/habits", "LifeOS")]
    [InlineData("media/item/abc", "Media")]
    [InlineData("finance/spending", "Finance")]
    [InlineData("calendar", "More")]
    [InlineData("insights/reminders", "More")]
    [InlineData("settings/appearance", "More")]
    public void One_tab_is_current_for_every_page(string path, string expected)
    {
        var current = NavRegistry.PhoneTabs.Where(t => NavRegistry.IsPhoneTabActive(t, path)).Select(t => t.Label).ToList();
        if (NavRegistry.IsMoreActive(path)) current.Add("More");
        Assert.Equal([expected], current);
    }

    // ---------- Command palette ----------

    [Fact]
    public void The_palette_never_cuts_off_commands_or_sections()
    {
        var rows = Enumerable.Range(0, 50).Select(i => ("Records", $"r{i}"))
            .Concat(PaletteCommands.All.Select(c => (c.Group, c.Id)))
            .Append((PaletteCommands.AskGroup, "ask"))
            .ToList();
        var kept = PaletteCommands.Limit(rows, r => r.Item1);
        Assert.Equal(PaletteCommands.MaxSearchResults, kept.Count(r => r.Item1 == "Records"));
        Assert.Equal(PaletteCommands.All.Count + 1, kept.Count(r => r.Item1 != "Records"));
        Assert.Contains(kept, r => r.Item2 == "nav-/calendar");
        Assert.Contains(kept, r => r.Item2 == "nav-/insights");
    }
}
