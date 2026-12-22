using System.Globalization;
using LifeHub.Core.Common;
using LifeHub.Core.Insights;
using LifeHub.Infrastructure.Insights;
using LifeHub.Web.Shell;
using MudBlazor;

namespace LifeHub.Web.Insights;

/// <summary>
/// Finds open reminders, and always offers to send what was typed to Ask, so a question can be
/// asked from any page.
/// </summary>
public sealed class InsightsPaletteProvider(ReminderService reminders) : IPaletteProvider
{
    public const string RemindersGroup = "Reminders";
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    public async Task<IReadOnlyList<PaletteItem>> SearchAsync(string query, CancellationToken cancellationToken) =>
        Find(await reminders.OpenAsync(cancellationToken), reminders.NowLocal, query);

    public static IReadOnlyList<PaletteItem> Find(IEnumerable<Reminder> open, DateTime nowLocal, string query)
    {
        var words = PaletteSearch.Words(query);
        if (words.Length == 0) return [];
        var items = open.Where(r => PaletteSearch.Matches(PaletteSearch.Hay(r.Title, r.Notes), words))
            .OrderBy(ReminderRules.When).Take(5)
            .Select(r => new PaletteItem($"rem-{r.Id}", RemindersGroup, r.Title, Icons.Material.Rounded.NotificationsActive,
                Href: "/insights/reminders", Subtitle: When(r, nowLocal), Keywords: r.Notes))
            .ToList();
        var q = string.Join(' ', words);
        if (q.Length >= 3)
            items.Add(new("ask", PaletteCommands.AskGroup, $"Ask “{q}”", Icons.Material.Rounded.QuestionAnswer,
                Href: "/insights/ask?q=" + Uri.EscapeDataString(q), Subtitle: "Answered from your own data", Keywords: q));
        return items;
    }

    private static string When(Reminder r, DateTime nowLocal)
    {
        var status = ReminderRules.Status(r, nowLocal);
        var day = r.Date == DateOnly.FromDateTime(nowLocal) ? "today" : r.Date.ToString("ddd MMM d", Us);
        var time = r.Time is { } t ? " at " + Clocks.Time(t) : "";
        return status switch
        {
            ReminderStatus.Due => "Due now",
            ReminderStatus.Snoozed => $"Snoozed until {r.SnoozedUntil!.Value.ToString("ddd h:mm tt", Us)}",
            _ => $"Coming up {day}{time}",
        };
    }
}
