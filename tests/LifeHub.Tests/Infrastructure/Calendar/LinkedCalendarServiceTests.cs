using System.Net;
using System.Text;
using LifeHub.Infrastructure.Calendar;
using LifeHub.Infrastructure.Options;
using LifeHub.Tests.TestSupport;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.Calendar;

/// <summary>Linking, reading and removing Google and Apple calendars (decision 075).</summary>
public sealed class LinkedCalendarServiceTests : IDisposable
{
    private const string GoogleLink = "https://calendar.google.com/calendar/ical/me%40gmail.com/private-abc123/basic.ics";
    private readonly TestDb _db = new();
    private readonly StubHttp _http = new();
    // Monday, Dec 21 2026, 3 PM UTC.
    private readonly ZonedClock _clock = new(new DateTime(2026, 12, 21, 15, 0, 0, DateTimeKind.Utc), TimeZoneInfo.Utc);
    private string _body = Cal("UID:a\nSUMMARY:Dentist\nDTSTART:20261222T150000Z\nDTEND:20261222T160000Z");
    private HttpStatusCode _status = HttpStatusCode.OK;

    public LinkedCalendarServiceTests() =>
        _http.Respond(_ => true, () => new HttpResponseMessage(_status) { Content = new StringContent(_body, Encoding.UTF8, "text/calendar") });

    public void Dispose()
    {
        _db.Dispose();
        _http.Dispose();
    }

    private LinkedCalendarService Service(bool demo = false) => new(_db, new Factory(_http), new EphemeralDataProtectionProvider(),
        Options.Create(new LifeHubOptions { Demo = demo }), _clock, NullLogger<LinkedCalendarService>.Instance);

    private static string Cal(params string[] events) =>
        "BEGIN:VCALENDAR\r\nVERSION:2.0\r\n"
        + string.Concat(events.Select(e => "BEGIN:VEVENT\r\n" + e.Replace("\n", "\r\n", StringComparison.Ordinal) + "\r\nEND:VEVENT\r\n"))
        + "END:VCALENDAR\r\n";

    [Fact]
    public async Task Linking_reads_the_events_and_keeps_the_link_encrypted()
    {
        var service = Service();
        var (made, problem) = await service.AddAsync(null, GoogleLink.Replace("https://", "webcal://", StringComparison.Ordinal));
        Assert.Null(problem);
        Assert.NotNull(made);
        Assert.Equal("Google Calendar", made.Name);
        Assert.Equal("calendar.google.com", made.Host);
        Assert.Equal(1, made.EventCount);
        Assert.Equal(GoogleLink, _http.Requests.Single().RequestUri!.AbsoluteUri);

        await using var db = _db.CreateDbContext();
        var row = await db.LinkedCalendars.SingleAsync();
        Assert.DoesNotContain("private-abc123", row.ProtectedUrl, StringComparison.Ordinal);

        var events = await service.EventsAsync(new DateOnly(2026, 12, 22), new DateOnly(2026, 12, 22));
        var e = Assert.Single(events);
        Assert.Equal("Dentist", e.Title);
        Assert.Equal("Google Calendar", e.Calendar!.Name);
        Assert.Empty(await service.EventsAsync(new DateOnly(2026, 12, 23), new DateOnly(2026, 12, 30)));
        Assert.Equal([(e.StartUtc, e.EndUtc)], await service.BusyAsync(new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 27)));
    }

    [Fact]
    public async Task A_link_that_isnt_a_calendar_is_not_kept()
    {
        var service = Service();
        _body = "<html>Sign in</html>";
        var (made, problem) = await service.AddAsync("Work", GoogleLink);
        Assert.Null(made);
        Assert.Contains("web page", problem, StringComparison.Ordinal);

        _status = HttpStatusCode.NotFound;
        (made, problem) = await service.AddAsync("Work", GoogleLink);
        Assert.Null(made);
        Assert.Contains("doesn't exist", problem, StringComparison.Ordinal);

        (made, problem) = await service.AddAsync("Work", "http://example.com/cal.ics");
        Assert.Null(made);
        Assert.Contains("https", problem, StringComparison.Ordinal);
        Assert.Empty(await service.ListAsync());
    }

    [Fact]
    public async Task Reading_again_replaces_the_events_and_a_failure_keeps_the_last_ones()
    {
        var service = Service();
        var (made, _) = await service.AddAsync("Google", GoogleLink);

        _body = Cal(
            "UID:b\nSUMMARY:Gym\nDTSTART:20261223T220000Z\nDTEND:20261223T230000Z",
            "UID:c\nSUMMARY:Trip\nDTSTART;VALUE=DATE:20261226\nDTEND;VALUE=DATE:20261228");
        Assert.Null(await service.RefreshAsync(made!.Id));
        var events = await service.EventsAsync(new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 31));
        Assert.Equal(["Gym", "Trip"], events.Select(e => e.Title));

        _status = HttpStatusCode.InternalServerError;
        var problem = await service.RefreshAsync(made.Id);
        Assert.Contains("500", problem, StringComparison.Ordinal);
        Assert.Equal(2, (await service.EventsAsync(new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 31))).Count);
        var view = Assert.Single(await service.ListAsync());
        Assert.Equal(problem, view.Problem);

        _status = HttpStatusCode.OK;
        await service.RefreshAllAsync();
        Assert.Null(Assert.Single(await service.ListAsync()).Problem);
    }

    [Fact]
    public async Task Removing_a_calendar_takes_its_events_with_it()
    {
        var service = Service();
        var (made, _) = await service.AddAsync("Google", GoogleLink);
        var changed = 0;
        service.Changed += () => changed++;
        await service.RemoveAsync(made!.Id);
        Assert.Empty(await service.ListAsync());
        await using var db = _db.CreateDbContext();
        Assert.Equal(0, await db.LinkedEvents.CountAsync());
        Assert.Equal(1, changed);
    }

    [Fact]
    public async Task The_demo_never_reads_a_calendar()
    {
        var service = Service(demo: true);
        Assert.False(service.Available);
        var (made, problem) = await service.AddAsync("Google", GoogleLink);
        Assert.Null(made);
        Assert.NotNull(problem);
        Assert.Empty(_http.Requests);
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class ZonedClock(DateTime utcNow, TimeZoneInfo zone) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => zone;
    }
}
