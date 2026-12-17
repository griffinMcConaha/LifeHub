namespace LifeHub.Web.Shell;

/// <summary>
/// The browser-tab title for a page: the page, then its section, then LifeHub, with a part left out when it
/// repeats the one before ("Spending · Finance · LifeHub", "Calendar · LifeHub"). Decision 065.
/// </summary>
public static class PageTitles
{
    public const string App = "LifeHub";
    public const string Separator = " · ";

    public static string For(string? page, NavItem? section)
    {
        var parts = new List<string>(3);
        foreach (var part in new[] { page, section?.Title, App })
        {
            var text = part?.Trim();
            if (string.IsNullOrEmpty(text)) continue;
            if (parts.Count > 0 && string.Equals(parts[^1], text, StringComparison.OrdinalIgnoreCase)) continue;
            parts.Add(text);
        }
        return string.Join(Separator, parts);
    }
}
