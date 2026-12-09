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
}
