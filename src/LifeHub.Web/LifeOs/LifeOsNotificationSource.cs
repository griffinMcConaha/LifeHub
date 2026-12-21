using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Web.Shell;
using MudBlazor;

namespace LifeHub.Web.LifeOs;

/// <summary>Open tasks that are due or overdue, and the weekly review once the week is over.</summary>
public sealed class LifeOsNotificationSource(LifeOsService life) : INotificationSource
{
    public async Task<IReadOnlyList<ShellNotification>> GetAsync(CancellationToken cancellationToken)
    {
        var today = life.Today;
        var tasks = await life.TasksAsync(cancellationToken);
        var review = await life.ReviewAsync(LifeOsViews.ReviewWeek(today), cancellationToken);
        return Build(tasks, review, today);
    }

    public static IReadOnlyList<ShellNotification> Build(IReadOnlyList<LifeTask> tasks, WeeklyReview? review, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        var list = new List<ShellNotification>();

        var late = tasks.Count(t => t.IsOpen && t.DueDate < today);
        var dueToday = tasks.Count(t => t.IsOpen && t.DueDate == today);
        if (late + dueToday > 0)
        {
            var title = late > 0
                ? (late == 1 ? "1 task overdue" : $"{late} tasks overdue")
                : (dueToday == 1 ? "1 task due today" : $"{dueToday} tasks due today");
            var detail = late > 0 && dueToday > 0 ? $"And {dueToday} due today. Plan or drop them on the board." : late + dueToday == 1 ? "Plan it for today or move it on the board." : "Plan them for today or move them on the board.";
            list.Add(new(title, detail, Icons.Material.Rounded.EventBusy, "/lifeos/board"));
        }

        // Saturday to Monday, until the past week is reviewed or skipped. A fresh install has nothing to review.
        var reviewDays = today.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday or DayOfWeek.Monday;
        if (reviewDays && review is null && tasks.Count > 0)
        {
            // It opens the Sunday review (decision 075), which leads into the five-minute review.
            list.Add(new("Your Sunday review is ready", "Sleep, exercise, what you learned, new adds and the week ahead, then next week's top three.",
                Icons.Material.Rounded.EventRepeat, "/insights/week"));
        }
        return list;
    }
}
