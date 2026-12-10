using LifeHub.Core.Calendar;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.LifeOs;

namespace LifeHub.Infrastructure.Calendar;

/// <summary>Builds the subscribable calendar from the same rows the Calendar page reads.</summary>
public sealed class CalendarFeedService(LifeOsService life, ReminderService reminders, FinanceStore finance, TimeProvider clock)
{
    public TimeZoneInfo Zone => life.Zone;

    public DateOnly Today => life.Today;

    public async Task<string> WriteAsync(string? baseUrl, CancellationToken ct = default)
    {
        var today = life.Today;
        var entries = await EntriesAsync(today.AddDays(-CalendarFeed.DaysBack), today.AddDays(CalendarFeed.DaysAhead), ct);
        return CalendarFeed.Write(entries, life.Zone, clock.GetUtcNow().UtcDateTime, baseUrl);
    }

    /// <summary>Every entry from <paramref name="from"/> to <paramref name="to"/>, as the Calendar page builds them.</summary>
    public async Task<IReadOnlyList<CalendarEntry>> EntriesAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        // Bills only from the owner's own sheet; neither the feed nor the Google sync runs in the demo.
        var money = await finance.OwnAsync(demo: false, ct);
        return CalendarViews.Build(
            await life.BlocksAsync(from, to, ct),
            await life.TasksAsync(0, ct),
            await life.GoalsAsync(ct),
            money?.Bills ?? [],
            life.Zone, from, to,
            await reminders.OpenAsync(ct));
    }
}
