using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Web.Shell;
using MudBlazor;

namespace LifeHub.Web.LifeOs;

/// <summary>
/// People, Journal and Study in the bell: someone due a catch-up, a decision ready to look back on,
/// and study cards due. What you're waiting on stays on Today and People; it has no due moment.
/// </summary>
public sealed class LifeOsLogsNotificationSource(LifeOsLogsService logs) : INotificationSource
{
    public async Task<IReadOnlyList<ShellNotification>> GetAsync(CancellationToken cancellationToken) =>
        Build(await logs.NudgesAsync(cancellationToken));

    public static IReadOnlyList<ShellNotification> Build(LogNudges nudges)
    {
        ArgumentNullException.ThrowIfNull(nudges);
        var list = new List<ShellNotification>();

        var people = nudges.PeopleDue;
        if (people.Count > 0)
        {
            var title = people.Count == 1 ? $"Time to reach out to {people[0].Connection.Name}" : $"{people.Count} people to reach out to";
            var detail = people.Count == 1
                ? people[0].DaysSince is { } d ? $"Last talked {d} {(d == 1 ? "day" : "days")} ago." : "You haven't noted a chat yet."
                : string.Join(", ", people.Take(3).Select(v => v.Connection.Name)) + (people.Count > 3 ? " and others." : ".");
            list.Add(new(title, detail, Icons.Material.Rounded.People, "/lifeos/people"));
        }

        var decisions = nudges.DecisionsDue;
        if (decisions.Count > 0)
        {
            list.Add(new(decisions.Count == 1 ? "A decision to look back on" : $"{decisions.Count} decisions to look back on",
                decisions.Count == 1 ? $"{decisions[0].Title}. How did it turn out?" : "See how they turned out, or ask again in a month.",
                Icons.Material.Rounded.AltRoute, "/lifeos/journal"));
        }

        var cards = nudges.CardsDue.Count;
        if (cards > 0)
        {
            var decks = LifeOsLogs.DueByDeck(nudges.CardsDue);
            list.Add(new(cards == 1 ? "1 study card due" : $"{cards} study cards due",
                decks.Count == 1 ? $"In {decks[0].Deck}. A couple of minutes." : $"In {string.Join(", ", decks.Take(3).Select(d => d.Deck))}.",
                Icons.Material.Rounded.School, "/lifeos/study"));
        }
        return list;
    }
}
