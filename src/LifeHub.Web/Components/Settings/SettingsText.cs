using System.Globalization;

namespace LifeHub.Web.Components.Settings;

/// <summary>How dates and sizes read across the Settings pages.</summary>
internal static class SettingsText
{
    public static string When(DateTime utc)
    {
        var local = utc.ToLocalTime();
        var today = DateTime.Now.Date;
        var time = local.ToString("h:mm tt", CultureInfo.InvariantCulture);
        if (local.Date == today) return "today " + time;
        if (local.Date == today.AddDays(-1)) return "yesterday " + time;
        return local.ToString("MMM d", CultureInfo.InvariantCulture) + " " + time;
    }

    public static string Size(long bytes) => bytes switch
    {
        >= 1024 * 1024 * 1024 => $"{bytes / (1024d * 1024 * 1024):0.0} GB",
        >= 1024 * 1024 => $"{bytes / (1024d * 1024):0.0} MB",
        >= 1024 => $"{bytes / 1024d:0} KB",
        _ => $"{bytes} B",
    };
}
