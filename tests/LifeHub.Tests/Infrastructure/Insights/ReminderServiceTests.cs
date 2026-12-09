using LifeHub.Core.Insights;
using LifeHub.Infrastructure.Insights;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Infrastructure.Insights;

public sealed class ReminderServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc));
    private readonly ReminderService _reminders;

    public ReminderServiceTests() => _reminders = new ReminderService(_db, _clock);

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task One_off_is_done_and_can_come_back()
    {
        var r = await _reminders.AddAsync(new("  Renew passport ", _reminders.Today, null, ReminderRepeat.None, null, null));
        Assert.Equal("Renew passport", r.Title);
        await _reminders.DoneAsync(r.Id);
        Assert.Empty(await _reminders.OpenAsync());
        Assert.Single(await _reminders.ListAsync());
        await _reminders.ReopenAsync(r.Id);
        Assert.Single(await _reminders.OpenAsync());
    }

    [Fact]
    public async Task Repeating_moves_past_today_and_clears_its_snooze()
    {
        var r = await _reminders.AddAsync(new("Water plants", _reminders.Today.AddDays(-10), new TimeOnly(8, 0), ReminderRepeat.Weekly, "/lifeos", null));
        await _reminders.SnoozeAsync(r.Id, SnoozeFor.Hour);
        await _reminders.DoneAsync(r.Id);
        var after = Assert.Single(await _reminders.OpenAsync());
        Assert.Equal(_reminders.Today.AddDays(4), after.Date);
        Assert.Null(after.SnoozedUntil);
        Assert.Null(after.DoneAt);
    }

    [Fact]
    public async Task Unsafe_links_and_empty_titles_are_refused()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _reminders.AddAsync(new("x", _reminders.Today, null, ReminderRepeat.None, "javascript:alert(1)", null)));
        await Assert.ThrowsAsync<ArgumentException>(() => _reminders.AddAsync(new("  ", _reminders.Today, null, ReminderRepeat.None, null, null)));
    }

    [Theory]
    [InlineData(10, SnoozeFor.Hour, "2026-12-09T11:20")]
    [InlineData(10, SnoozeFor.Evening, "2026-12-09T18:00")]
    [InlineData(19, SnoozeFor.Evening, "2026-12-09T20:20")]
    [InlineData(19, SnoozeFor.Tomorrow, "2026-12-10T09:00")]
    public void Snooze_times(int hour, SnoozeFor snooze, string expected) =>
        Assert.Equal(DateTime.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            ReminderService.SnoozeUntil(new DateTime(2026, 12, 9, hour, 20, 45), snooze));
}
