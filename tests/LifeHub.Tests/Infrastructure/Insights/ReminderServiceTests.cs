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

    [Fact]
    public async Task Completing_month_end_reminders_twice_preserves_the_original_anchor()
    {
        _clock.Now = new DateTime(2027, 1, 31, 12, 0, 0, DateTimeKind.Utc);
        var reminder = await _reminders.AddAsync(new("Month end", new(2027, 1, 31), null, ReminderRepeat.Monthly, null, null));
        await _reminders.DoneAsync(reminder.Id);
        Assert.Equal(new DateOnly(2027, 2, 28), Assert.Single(await _reminders.OpenAsync()).Date);
        _clock.Now = new DateTime(2027, 2, 28, 12, 0, 0, DateTimeKind.Utc);
        await _reminders.DoneAsync(reminder.Id);
        var after = Assert.Single(await _reminders.OpenAsync());
        Assert.Equal(new DateOnly(2027, 3, 31), after.Date);
        Assert.Contains(new DateOnly(2027, 5, 31), ReminderRules.Occurrences(after, new(2027, 5, 1), new(2027, 5, 31)));
    }

    [Fact]
    public async Task Stopping_a_reminder_keeps_it_in_history_but_out_of_delivery_and_calendar()
    {
        var reminder = await _reminders.AddAsync(new("Routine", _reminders.Today, null, ReminderRepeat.Daily, null, null));
        await _reminders.StopAsync(reminder.Id);
        Assert.Empty(await _reminders.OpenAsync());
        var stopped = Assert.Single(await _reminders.ListAsync());
        Assert.Equal(ReminderStatus.Stopped, ReminderRules.Status(stopped, _reminders.NowLocal));
        Assert.Empty(ReminderRules.ToSend([stopped], _reminders.NowLocal, TimeSpan.FromDays(1)));
        Assert.Empty(ReminderRules.Occurrences(stopped, _reminders.Today, _reminders.Today.AddDays(10)));
        await _reminders.DoneAsync(reminder.Id);
        Assert.NotNull(Assert.Single(await _reminders.ListAsync()).StoppedAt);
    }

    [Fact]
    public async Task A_yearly_leap_day_reminder_returns_to_the_29th()
    {
        _clock.Now = new DateTime(2024, 2, 29, 12, 0, 0, DateTimeKind.Utc);
        var reminder = await _reminders.AddAsync(new("Leap day", new(2024, 2, 29), null, ReminderRepeat.Yearly, null, null));
        for (var year = 2024; year <= 2027; year++)
        {
            _clock.Now = new DateTime(year, 2, year == 2024 ? 29 : 28, 12, 0, 0, DateTimeKind.Utc);
            await _reminders.DoneAsync(reminder.Id);
        }
        Assert.Equal(new DateOnly(2028, 2, 29), Assert.Single(await _reminders.OpenAsync()).Date);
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
