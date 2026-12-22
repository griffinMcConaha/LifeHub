using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using LifeHub.Core.Common;

namespace LifeHub.Core.Calendar;

/// <summary>
/// One event as LifeHub wants it in Google Calendar. All-day events have <see cref="Date"/>; timed
/// ones have <see cref="StartUtc"/> and <see cref="EndUtc"/>. <see cref="Hash"/> covers everything
/// written, so an unchanged event is left alone.
/// </summary>
public sealed record SyncEvent(string Id, string Summary, DateOnly? Date, DateTime? StartUtc, DateTime? EndUtc, string? Url)
{
    public bool AllDay => Date is not null;

    public string Hash
    {
        get
        {
            var key = string.Join('|', Summary, Date?.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
                StartUtc?.ToString("O", CultureInfo.InvariantCulture), EndUtc?.ToString("O", CultureInfo.InvariantCulture), Url);
            return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..16];
        }
    }
}

/// <summary>An event LifeHub wrote earlier, as Google lists it: its id and the hash it was written with.</summary>
public sealed record SyncedEvent(string Id, string? Hash);

public sealed record SyncPlan(IReadOnlyList<SyncEvent> Insert, IReadOnlyList<SyncEvent> Update, IReadOnlyList<string> Delete)
{
    public int Changes => Insert.Count + Update.Count + Delete.Count;
}

/// <summary>
/// One-way sync from LifeHub's calendar to a Google calendar: the same entries the Calendar page and
/// the feed show, written as events LifeHub owns. Each event's id is derived from the item, so
/// writing again updates rather than duplicates, and only events LifeHub wrote (marked with a private
/// property) are ever changed or deleted.
/// </summary>
public static class GoogleCalendarSync
{
    public const int DaysBack = 14;
    public const int DaysAhead = 120;

    /// <summary>Google event ids may use a–v and 0–9; hex is a subset. "lh" marks LifeHub's own.</summary>
    public static string EventId(CalendarEntry e) => "lh" + CalendarFeed.ItemHash(e);

    /// <summary>The events that should exist: open items only, titled like the feed, without amounts or notes.</summary>
    public static IReadOnlyList<SyncEvent> Desired(IEnumerable<CalendarEntry> entries, TimeZoneInfo zone, string? baseUrl)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(zone);
        Uri? root = baseUrl is not null && Uri.TryCreate(baseUrl, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps ? u : null;
        var result = new List<SyncEvent>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in entries.Where(e => !e.Done))
        {
            var id = EventId(e);
            if (!seen.Add(id)) continue;
            var summary = $"{CalendarFeed.Label(e.Kind)}: {e.Title}";
            var url = root is null ? null : new Uri(root, e.Href).ToString();
            if (e.Start is { } start)
            {
                var from = LocalTime.ToUtc(e.Date.ToDateTime(start), zone);
                var to = e.End is { } end && end > start ? LocalTime.ToUtc(e.Date.ToDateTime(end), zone) : from + CalendarFeed.ReminderLength;
                result.Add(new SyncEvent(id, summary, null, from, to, url));
            }
            else
            {
                result.Add(new SyncEvent(id, summary, e.Date, null, null, url));
            }
        }
        return result;
    }

    /// <summary>What to write: new ids inserted, changed ones updated, LifeHub's events no longer wanted deleted.</summary>
    public static SyncPlan Plan(IReadOnlyList<SyncEvent> desired, IEnumerable<SyncedEvent> existing)
    {
        ArgumentNullException.ThrowIfNull(desired);
        ArgumentNullException.ThrowIfNull(existing);
        var have = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var e in existing) have[e.Id] = e.Hash;
        var wanted = desired.Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
        return new SyncPlan(
            [.. desired.Where(d => !have.ContainsKey(d.Id))],
            [.. desired.Where(d => have.TryGetValue(d.Id, out var hash) && hash != d.Hash)],
            [.. have.Keys.Where(id => !wanted.Contains(id)).Order(StringComparer.Ordinal)]);
    }
}
