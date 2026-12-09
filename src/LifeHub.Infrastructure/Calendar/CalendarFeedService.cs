using LifeHub.Core.Calendar;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.LifeOs;

namespace LifeHub.Infrastructure.Calendar;

/// <summary>Builds the subscribable calendar from the same rows the Calendar page reads.</summary>
public sealed class CalendarFeedService(LifeOsService life, ReminderService reminders, FinanceStore finance, TimeProvider clock)
{
    public async Task<string> WriteAsync(string? baseUrl, CancellationToken ct = default)
    {
        var today = life.Today;
        var from = today.AddDays(-CalendarFeed.DaysBack);
        var to = today.AddDays(CalendarFeed.DaysAhead);
        // Bills only from the owner's own sheet; the feed is never served in the demo.
        var money = await finance.OwnAsync(demo: false, ct);
        var entries = CalendarViews.Build(
            await life.BlocksAsync(from, to, ct),
            await life.TasksAsync(0, ct),
            await life.GoalsAsync(ct),
            money?.Bills ?? [],
            life.Zone, from, to,
            await reminders.OpenAsync(ct));
        return CalendarFeed.Write(entries, life.Zone, clock.GetUtcNow().UtcDateTime, baseUrl);
    }
}
