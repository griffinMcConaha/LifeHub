using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using LifeHub.Core.Calendar;
using LifeHub.Infrastructure.Finance;

namespace LifeHub.Infrastructure.Calendar;

public sealed class GoogleCalendarException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

/// <summary>
/// The few Google Calendar v3 calls the sync needs, as the service account: read the calendar's
/// name, list LifeHub's own events, and insert, update and delete them. No Google SDK, like the
/// Sheets client.
/// </summary>
public sealed class GoogleCalendarClient(HttpClient http, GoogleTokenSource tokens)
{
    public const string Base = "https://www.googleapis.com/calendar/v3/calendars/";
    /// <summary>Events to write, and read-only for the calendar's name. Reach is limited to calendars shared with the service account.</summary>
    public const string Scope = "https://www.googleapis.com/auth/calendar.events https://www.googleapis.com/auth/calendar.readonly";
    /// <summary>The private property that marks an event as LifeHub's. Nothing else is ever touched.</summary>
    public const string OwnerProperty = "lifehub";
    public const string HashProperty = "lhhash";

    public string ServiceAccountEmail => tokens.ServiceAccountEmail;

    /// <summary>The calendar's name, which also proves the service account can see it.</summary>
    public async Task<string> NameAsync(string calendarId, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Get, Calendar(calendarId) + "?fields=summary", null, ct);
        var body = await response.Content.ReadFromJsonAsync<CalendarResource>(ct);
        return body?.Summary ?? calendarId;
    }

    /// <summary>LifeHub's events overlapping the window, with the hash each was written with.</summary>
    public async Task<IReadOnlyList<SyncedEvent>> ListOwnAsync(string calendarId, DateTime fromUtc, DateTime toUtc, CancellationToken ct)
    {
        var result = new List<SyncedEvent>();
        string? page = null;
        do
        {
            var url = Calendar(calendarId) + "/events?maxResults=2500&showDeleted=false"
                + "&privateExtendedProperty=" + Uri.EscapeDataString($"{OwnerProperty}=1")
                + "&timeMin=" + Uri.EscapeDataString(fromUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture))
                + "&timeMax=" + Uri.EscapeDataString(toUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture))
                + "&fields=" + Uri.EscapeDataString("items(id,extendedProperties),nextPageToken")
                + (page is null ? "" : "&pageToken=" + Uri.EscapeDataString(page));
            using var response = await SendAsync(HttpMethod.Get, url, null, ct);
            var body = await response.Content.ReadFromJsonAsync<EventList>(ct);
            foreach (var item in body?.Items ?? [])
            {
                if (item.Id is null) continue;
                string? hash = null;
                item.ExtendedProperties?.Private?.TryGetValue(HashProperty, out hash);
                result.Add(new SyncedEvent(item.Id, hash));
            }
            page = body?.NextPageToken;
        }
        while (page is not null);
        return result;
    }

    /// <summary>
    /// Adds an event under its own id. Google keeps deleted events, so an id used before answers 409;
    /// then the old event is brought back with the new content.
    /// </summary>
    public async Task InsertAsync(string calendarId, SyncEvent e, string zone, CancellationToken ct)
    {
        try
        {
            using var _ = await SendAsync(HttpMethod.Post, Calendar(calendarId) + "/events", JsonContent.Create(Body(e, zone)), ct);
        }
        catch (GoogleCalendarException ex) when (ex.Status == (int)HttpStatusCode.Conflict)
        {
            await UpdateAsync(calendarId, e, zone, ct);
        }
    }

    public async Task UpdateAsync(string calendarId, SyncEvent e, string zone, CancellationToken ct)
    {
        using var _ = await SendAsync(HttpMethod.Put, Calendar(calendarId) + "/events/" + Uri.EscapeDataString(e.Id), JsonContent.Create(Body(e, zone)), ct);
    }

    /// <summary>Gone already (404, 410) counts as deleted.</summary>
    public async Task DeleteAsync(string calendarId, string eventId, CancellationToken ct)
    {
        try
        {
            using var _ = await SendAsync(HttpMethod.Delete, Calendar(calendarId) + "/events/" + Uri.EscapeDataString(eventId), null, ct);
        }
        catch (GoogleCalendarException ex) when (ex.Status is 404 or 410)
        {
        }
    }

    internal static EventBody Body(SyncEvent e, string zone) => new(
        e.Id,
        e.Summary,
        e.Url is null ? "From LifeHub." : $"From LifeHub: {e.Url}",
        e.AllDay ? new When(Day(e.Date!.Value), null, null) : new When(null, Stamp(e.StartUtc!.Value), zone),
        e.AllDay ? new When(Day(e.Date!.Value.AddDays(1)), null, null) : new When(null, Stamp(e.EndUtc!.Value), zone),
        e.AllDay ? "transparent" : "opaque",
        "confirmed",
        new Properties(new Dictionary<string, string> { [OwnerProperty] = "1", [HashProperty] = e.Hash }));

    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Stamp(DateTime utc) => utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string Calendar(string calendarId) => Base + Uri.EscapeDataString(calendarId);

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, HttpContent? content, CancellationToken ct)
    {
        string token;
        try
        {
            token = await tokens.TokenAsync(ct);
        }
        catch (SheetsException ex)
        {
            throw new GoogleCalendarException(ex.Status, ex.Message);
        }
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await http.SendAsync(request, ct);
        if (response.IsSuccessStatusCode) return response;
        var status = (int)response.StatusCode;
        response.Dispose();
        throw new GoogleCalendarException(status, status switch
        {
            403 or 404 => $"Google can't open that calendar for LifeHub. Share it with {tokens.ServiceAccountEmail} (Make changes to events), and check GoogleCalendar:CalendarId.",
            401 => "Google didn't accept LifeHub's sign-in. Check the service-account key.",
            409 => "That event already exists.",
            429 => "Google asked LifeHub to slow down. It will try again later.",
            _ => $"Google Calendar answered {status}.",
        });
    }

    internal sealed record EventBody(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("summary")] string Summary,
        [property: JsonPropertyName("description")] string Description,
        [property: JsonPropertyName("start")] When Start,
        [property: JsonPropertyName("end")] When End,
        [property: JsonPropertyName("transparency")] string Transparency,
        [property: JsonPropertyName("status")] string Status,
        [property: JsonPropertyName("extendedProperties")] Properties ExtendedProperties);

    internal sealed record When(
        [property: JsonPropertyName("date"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Date,
        [property: JsonPropertyName("dateTime"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DateTime,
        [property: JsonPropertyName("timeZone"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TimeZone);

    internal sealed record Properties([property: JsonPropertyName("private")] Dictionary<string, string>? Private);

    private sealed record CalendarResource([property: JsonPropertyName("summary")] string? Summary);

    private sealed record EventList(
        [property: JsonPropertyName("items")] List<EventItem>? Items,
        [property: JsonPropertyName("nextPageToken")] string? NextPageToken);

    private sealed record EventItem(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("extendedProperties")] Properties? ExtendedProperties);
}
