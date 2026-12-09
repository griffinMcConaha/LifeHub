using LifeHub.Web.Shell;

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
}
