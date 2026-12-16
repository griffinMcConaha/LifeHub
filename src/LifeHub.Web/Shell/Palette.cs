namespace LifeHub.Web.Shell;

/// <summary>One row in the command palette.</summary>
public sealed record PaletteItem(
    string Id,
    string Group,
    string Title,
    string Icon,
    string? Href = null,
    string? Subtitle = null,
    string? Shortcut = null,
    string? ImageUrl = null,
    string? Keywords = null,
    ShellOverlay? OpensOverlay = null);

/// <summary>Supplies searchable items beyond the static commands (e.g. MediaVault releases).</summary>
public interface IPaletteProvider
{
    Task<IReadOnlyList<PaletteItem>> SearchAsync(string query, CancellationToken cancellationToken);
}

public static class PaletteCommands
{
    public const string CommandsGroup = "Commands";
    public const string GoToGroup = "Go to";
    /// <summary>The "Ask about this" row, always last.</summary>
    public const string AskGroup = "Ask";

    /// <summary>
    /// Every command here is also reachable from a visible menu: navigation lives in the sidebar
    /// and tab bar, actions live in the quick-add menu and page headers.
    /// </summary>
    public static IReadOnlyList<PaletteItem> All { get; } = Build();

    /// <summary>The most search results (records, people, tasks…) the palette lists at once.</summary>
    public const int MaxSearchResults = 30;

    /// <summary>
    /// Trims a ranked list for display. Commands, "Go to" rows and Ask are always kept, so no section can fall off
    /// the end of the list (decision 005); only search results from providers are cut, to <see cref="MaxSearchResults"/>.
    /// </summary>
    public static List<T> Limit<T>(IEnumerable<T> ranked, Func<T, string> groupOf)
    {
        var kept = new List<T>();
        var results = 0;
        foreach (var row in ranked)
        {
            var isFixed = groupOf(row) is CommandsGroup or GoToGroup or AskGroup;
            if (isFixed || results++ < MaxSearchResults) kept.Add(row);
        }
        return kept;
    }

    private static List<PaletteItem> Build()
    {
        var items = new List<PaletteItem>
        {
            new("cmd-scan", CommandsGroup, "Scan or add an album", MudBlazor.Icons.Material.Rounded.QrCodeScanner, "/media/add", "MediaVault", Keywords: "barcode add record new"),
            new("cmd-played", CommandsGroup, "Played this…", MudBlazor.Icons.Material.Rounded.PlayCircleOutline, Subtitle: "Log what's on the turntable", Shortcut: "Alt P", Keywords: "log play spin", OpensOverlay: ShellOverlay.PlayedThis),
            new("cmd-quickadd", CommandsGroup, "Quick add", MudBlazor.Icons.Material.Rounded.Add, Shortcut: "Alt N", Keywords: "new create", OpensOverlay: ShellOverlay.QuickAdd),
            new("cmd-bulk", CommandsGroup, "Bulk add records", MudBlazor.Icons.Material.Rounded.LibraryAdd, "/media/bulk", "Discogs import, shelf session or pasted list", Keywords: "import discogs shelf session paste"),
            new("cmd-export", CommandsGroup, "Export your data", MudBlazor.Icons.Material.Rounded.Download, "/settings/export", "Collection, LifeOS and reminders as CSV or JSON", Keywords: "csv json download collection tasks backup"),
            new("cmd-backup", CommandsGroup, "Back up now", MudBlazor.Icons.Material.Rounded.Backup, "/settings/backups", "Settings › Backups", Keywords: "backup"),
            new("cmd-signout", CommandsGroup, "Sign out", MudBlazor.Icons.Material.Rounded.Logout, "/settings", "At the bottom of Settings", Keywords: "logout log out"),
        };

        foreach (var top in NavRegistry.Modules.Concat(NavRegistry.Tools))
        {
            items.Add(new($"nav-{top.Href}", GoToGroup, top.Title, top.Icon, top.Href, Keywords: top.Keywords));
            foreach (var child in top.Children)
            {
                items.Add(new($"nav-{child.Href}-{child.Title}", GoToGroup, $"{top.Title} › {child.Title}", child.Icon, child.Href, Keywords: child.Keywords));
            }
        }
        return items;
    }
}
