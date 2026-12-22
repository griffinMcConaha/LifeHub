using MudBlazor;

namespace LifeHub.Web.Shell;

/// <summary>One page under Settings. <paramref name="Anchors"/> are the old one-page links that now open it.</summary>
public sealed record SettingsSection(string Key, string Group, string Title, string Note, string Icon, string Keywords, params string[] Anchors)
{
    public string Href => "/settings/" + Key;
}

/// <summary>The Settings list (decision 056): what each page is called, what it's for and which group it sits in.</summary>
public static class SettingsSections
{
    public const string Everyday = "Everyday";
    public const string Connections = "Connections";
    public const string Data = "Your data";
    public const string Server = "On your server";

    public static IReadOnlyList<SettingsSection> All { get; } =
    [
        new("account", Everyday, "Account", "Password and signing out everywhere", Icons.Material.Rounded.ManageAccounts, "password change sign out everywhere devices security login"),
        new("appearance", Everyday, "Appearance", "Light, dark or match this device", Icons.Material.Rounded.Contrast, "theme dark light mode"),
        new("reminders", Everyday, "Reminders & digest", "Phone push, email and the weekly digest", Icons.Material.Rounded.NotificationsActive, "ntfy push email weekly digest test", "digest"),
        new("lifeos", Everyday, "Daily plan", "Hours you can plan, and Apple Health", Icons.Material.Rounded.TaskAlt, "lifeos capacity hours import command center apple health sleep exercise check-in", "health"),
        new("collection", Everyday, "Collection", "Your cataloguing target", Icons.Material.Rounded.LibraryMusic, "target sample data records"),

        new("finance", Connections, "Budget sheet", "Where Finance gets its numbers", Icons.Material.Rounded.AccountBalanceWallet, "finance google sheets spreadsheet"),
        new("calendar", Connections, "Calendar", "Read Google and Apple calendars, and show LifeHub in them", Icons.Material.Rounded.EditCalendar, "google apple icloud calendar link read feed subscribe ics", "linked-calendars", "calendar-feed", "google-calendar"),
        new("weather", Connections, "Weather", "Your rough area, for outfit ideas", Icons.Material.Rounded.Thermostat, "forecast area location temperature closet outfit"),
        new("streaming", Connections, "Spotify & Steam", "What you stream and play", Icons.Material.Rounded.Headphones, "spotify steam connect sync"),
        new("discogs", Connections, "Discogs", "Record prices and covers", Icons.Material.Rounded.Album, "prices covers token"),
        new("tokens", Connections, "iPhone Shortcuts", "Tokens for Siri and NFC stickers", Icons.Material.Rounded.Key, "shortcuts siri token nfc api"),

        new("backups", Data, "Backups", "Nightly copies kept off the server", Icons.Material.Rounded.Backup, "backup restore"),
        new("export", Data, "Export", "Download everything as CSV or JSON", Icons.Material.Rounded.Download, "csv json download"),

        new("ask", Server, "Ask & photo reader", "The models that run on your server", Icons.Material.Rounded.QuestionAnswer, "ask model ollama photo reader vision ai", "photo-reader"),
    ];

    public static SettingsSection? Find(string? key) =>
        All.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>The page an old link such as /settings#tokens or /settings#digest meant.</summary>
    public static SettingsSection? ForAnchor(string? fragment)
    {
        var anchor = fragment?.TrimStart('#');
        return string.IsNullOrEmpty(anchor)
            ? null
            : All.FirstOrDefault(s => s.Key == anchor || s.Anchors.Contains(anchor));
    }
}
