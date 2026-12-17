namespace LifeHub.Web.Shell;

/// <summary>A destination in the sidebar, tab bar, breadcrumbs and command palette.</summary>
public sealed record NavItem(
    string Title,
    string Href,
    string Icon,
    string? Module = null,
    IReadOnlyList<NavItem>? Children = null,
    string? Keywords = null)
{
    public IReadOnlyList<NavItem> Children { get; init; } = Children ?? [];

    /// <summary>
    /// Other paths that belong to this destination, such as a record page (/media/item/…) under the library.
    /// The item is active there, and breadcrumbs lead back to it.
    /// </summary>
    public IReadOnlyList<string> AlsoUnder { get; init; } = [];
}

/// <summary>A tab in the phone's tab bar: a destination with the short name and icon the tab shows.</summary>
public sealed record PhoneTab(NavItem Item, string Label, string Icon);
