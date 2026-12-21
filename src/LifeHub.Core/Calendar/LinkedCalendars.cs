namespace LifeHub.Core.Calendar;

/// <summary>
/// A calendar LifeHub reads from (decision 075): Google Calendar's secret address or an iCloud
/// calendar's public link. The link is a secret, so it is kept encrypted and only its host is shown.
/// </summary>
public class LinkedCalendar
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>The link, encrypted with the app's key ring. Never shown again after it's added.</summary>
    public string ProtectedUrl { get; set; } = "";
    /// <summary>The link's host, to tell links apart in Settings without showing the secret part.</summary>
    public string Host { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    /// <summary>The last time LifeHub tried to read it.</summary>
    public DateTime? CheckedAt { get; set; }
    /// <summary>The last time it was read without a problem.</summary>
    public DateTime? ReadAt { get; set; }
    /// <summary>What went wrong last time, in words for the owner; null when the last read worked.</summary>
    public string? Problem { get; set; }
    public int EventCount { get; set; }
    public List<LinkedEvent> Events { get; set; } = [];
}

/// <summary>
/// One occurrence read from a linked calendar, with repeats already worked out. Only the title and the
/// times are kept: no notes, places or guests.
/// </summary>
public class LinkedEvent
{
    public int Id { get; set; }
    public int CalendarId { get; set; }
    public LinkedCalendar? Calendar { get; set; }
    /// <summary>The event's UID, plus the original start for one copy of a repeating event.</summary>
    public string Uid { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>For an all-day event, midnight at the start of <see cref="StartDate"/> in LifeHub's time zone.</summary>
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public bool AllDay { get; set; }
    /// <summary>The local day it starts.</summary>
    public DateOnly StartDate { get; set; }
    /// <summary>The local day after it ends, so a one-day event runs from StartDate up to EndDate.</summary>
    public DateOnly EndDate { get; set; }
    /// <summary>False when the calendar marks it free ("Show as available").</summary>
    public bool Busy { get; set; } = true;

    public bool OnDay(DateOnly day) => day >= StartDate && day < EndDate;
}

/// <summary>Checks and names a link before it's saved.</summary>
public static class LinkedCalendarRules
{
    public const int MaxLinks = 10;
    public const int MaxUrlLength = 2000;
    public const int MaxNameLength = 60;
    public const int DaysBack = 7;
    public const int DaysAhead = 120;
    /// <summary>Kept per calendar, soonest first, so one huge calendar can't fill the database.</summary>
    public const int MaxEvents = 2000;
    /// <summary>A bigger answer than this isn't read.</summary>
    public const int MaxBytes = 10 * 1024 * 1024;

    /// <summary>
    /// The link as LifeHub fetches it: webcal:// becomes https://, and only https is taken, since the link
    /// carries a secret. Null with a reason when it can't be used.
    /// </summary>
    public static Uri? Normalise(string? text, out string? problem)
    {
        problem = null;
        var raw = (text ?? "").Trim();
        if (raw.Length == 0) { problem = "Paste the calendar's link."; return null; }
        if (raw.Length > MaxUrlLength) { problem = "That link is too long."; return null; }
        if (raw.StartsWith("webcals://", StringComparison.OrdinalIgnoreCase)) raw = "https://" + raw["webcals://".Length..];
        else if (raw.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) raw = "https://" + raw["webcal://".Length..];
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
        {
            problem = "That isn't a web link. It should start with https:// or webcal://.";
            return null;
        }
        if (uri.Scheme != Uri.UriSchemeHttps)
        {
            problem = "Use the https:// or webcal:// link. Plain http would send the calendar's secret unencrypted.";
            return null;
        }
        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            problem = "Use a link without a name and password in it.";
            return null;
        }
        return uri;
    }

    /// <summary>A name for a link added without one.</summary>
    public static string DefaultName(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        var host = uri.Host.ToLowerInvariant();
        if (host == "calendar.google.com" || host.EndsWith(".google.com", StringComparison.Ordinal)) return "Google Calendar";
        if (host == "icloud.com" || host.EndsWith(".icloud.com", StringComparison.Ordinal)) return "Apple Calendar";
        if (host.Contains("outlook", StringComparison.Ordinal) || host.EndsWith("office365.com", StringComparison.Ordinal)) return "Outlook";
        return host;
    }

    public static string CleanName(string? name, Uri uri)
    {
        var n = (name ?? "").Trim();
        if (n.Length == 0) n = DefaultName(uri);
        return n.Length > MaxNameLength ? n[..MaxNameLength].TrimEnd() : n;
    }

    /// <summary>LifeHub's own feed (decision 030) marks its events this way; reading them back would show everything twice.</summary>
    public static bool IsLifeHubOwn(string uid) => uid.EndsWith("@lifehub", StringComparison.OrdinalIgnoreCase);
}
