using LifeHub.Core.Insights;
using LifeHub.Infrastructure.Insights;
using LifeHub.Web.Shell;
using MudBlazor;

namespace LifeHub.Web.Insights;

/// <summary>Reminders that are due now (not snoozed, not done). The five soonest each get a line.</summary>
public sealed class ReminderNotificationSource(ReminderService reminders) : INotificationSource
{
    public const int MaxLines = 5;

    public async Task<IReadOnlyList<ShellNotification>> GetAsync(CancellationToken cancellationToken) =>
        Build(await reminders.OpenAsync(cancellationToken), reminders.NowLocal);

    public static IReadOnlyList<ShellNotification> Build(IEnumerable<Reminder> open, DateTime nowLocal)
    {
        ArgumentNullException.ThrowIfNull(open);
        var due = open.Where(r => ReminderRules.IsDue(r, nowLocal)).OrderBy(ReminderRules.When).ToList();
        var list = due.Take(MaxLines)
            .Select(r => new ShellNotification(r.Title, Detail(r, nowLocal), Icons.Material.Rounded.NotificationsActive, r.Link is { } l && l.StartsWith('/') ? l : "/insights/reminders"))
            .ToList();
        if (due.Count > MaxLines)
        {
            list.Add(new($"{due.Count - MaxLines} more reminders due", "Mark them done or snooze them on Reminders.", Icons.Material.Rounded.NotificationsActive, "/insights/reminders"));
        }
        return list;
    }

    private static string Detail(Reminder r, DateTime nowLocal)
    {
        var today = DateOnly.FromDateTime(nowLocal);
        var date = DateOnly.FromDateTime(ReminderRules.When(r));
        var when = date == today ? "Due today" : date == today.AddDays(-1) ? "Due yesterday" : $"Due {(today.DayNumber - date.DayNumber)} days ago";
        if (r.Time is { } t && date == today && r.SnoozedUntil is null) when = "Due at " + t.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        return when + ". Mark it done or snooze it on Reminders.";
    }
}
