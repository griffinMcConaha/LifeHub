using System.Globalization;
using System.Text;

namespace LifeHub.Core.LifeOs;

// People, Journal and Study (decision 046): the Command Center's Connections and Decision Log,
// a work wins log and study cards. LifeHub's own tables; nothing derived is stored.

/// <summary>Someone to keep in touch with. Due when the gap since you last talked passes the cadence.</summary>
public class Connection
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>How you know them: "college roommate", "mentor at work".</summary>
    public string? Context { get; set; }
    /// <summary>Reach out at least this often. Null: no reminder, just a record.</summary>
    public int? EveryDays { get; set; }
    public DateOnly? LastContact { get; set; }
    public string? Notes { get; set; }
    public bool Archived { get; set; }
    public DateTime CreatedAt { get; set; }
}

public enum DecisionVerdict { Good, Mixed, Poor }

/// <summary>A decision, why it was made, and (later) how it turned out.</summary>
public class DecisionEntry
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public string Title { get; set; } = "";
    public string? Why { get; set; }
    public string? Expected { get; set; }
    /// <summary>When to look back. Null: no review planned.</summary>
    public DateOnly? ReviewOn { get; set; }
    public string? Outcome { get; set; }
    public DecisionVerdict? Verdict { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>The Command Center record id, when it came from the Decision Log.</summary>
    public string? ImportKey { get; set; }
}

/// <summary>Something that went well at work, kept for reviews and résumés.</summary>
public class WorkWin
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public string Title { get; set; } = "";
    public string? Impact { get; set; }
    public string? Tag { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>A flashcard, reviewed on a Leitner schedule.</summary>
public class StudyCard
{
    public int Id { get; set; }
    public string Deck { get; set; } = "";
    public string Front { get; set; } = "";
    public string Back { get; set; } = "";
    /// <summary>1 to 5: each right answer moves it up a box and spaces the next review further out.</summary>
    public int Box { get; set; } = 1;
    public DateOnly DueOn { get; set; }
    public int Reviews { get; set; }
    public int Lapses { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed record ConnectionView(Connection Connection, int? DaysSince, int? DueInDays, int WaitingCount)
{
    public bool IsDue => DueInDays is <= 0;
}

public sealed record WaitingGroup(string Person, IReadOnlyList<LifeTask> Tasks, Connection? Connection);

/// <summary>Everything People, Journal and Study store, read at once for Today, the bell, the digest and Ask.</summary>
public sealed record LifeOsLogData(
    IReadOnlyList<Connection> People,
    IReadOnlyList<LifeTask> WaitingTasks,
    IReadOnlyList<DecisionEntry> Decisions,
    IReadOnlyList<WorkWin> Wins,
    IReadOnlyList<StudyCard> Cards)
{
    public static readonly LifeOsLogData Empty = new([], [], [], [], []);
}

/// <summary>What People, Journal and Study would like a moment of today.</summary>
public sealed record LogNudges(
    IReadOnlyList<StudyCard> CardsDue,
    IReadOnlyList<ConnectionView> PeopleDue,
    IReadOnlyList<DecisionEntry> DecisionsDue,
    IReadOnlyList<WaitingGroup> Waiting)
{
    public int WaitingTasks => Waiting.Sum(g => g.Tasks.Count);

    public bool Any => CardsDue.Count > 0 || PeopleDue.Count > 0 || DecisionsDue.Count > 0 || Waiting.Count > 0;
}

public static class LifeOsLogs
{
    /// <summary>Days until the next review, by box.</summary>
    public static readonly IReadOnlyList<int> BoxDays = [1, 3, 7, 14, 30];

    public const int MaxBox = 5;

    /// <summary>Choices for "keep in touch".</summary>
    public static readonly IReadOnlyList<(int? Days, string Label)> Cadences =
        [(null, "No reminder"), (14, "Every 2 weeks"), (30, "Every month"), (90, "Every 3 months"), (182, "Every 6 months"), (365, "Every year")];

    public static string CadenceLabel(int? days) => Cadences.FirstOrDefault(c => c.Days == days).Label ?? $"Every {days} days";

    /// <summary>
    /// A right answer moves a card up a box (at most 5) and spaces it out; a miss sends it back to
    /// box 1, due tomorrow. Nothing is lost on a miss except the spacing.
    /// </summary>
    public static void Answer(StudyCard card, bool gotIt, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(card);
        card.Reviews++;
        if (gotIt)
        {
            card.Box = Math.Min(MaxBox, card.Box + 1);
        }
        else
        {
            card.Box = 1;
            card.Lapses++;
        }
        card.DueOn = today.AddDays(BoxDays[card.Box - 1]);
    }

    public static bool IsDue(StudyCard card, DateOnly today) => card.DueOn <= today;

    /// <summary>People to keep in touch with, those due (or most overdue) first, then by name.</summary>
    public static IReadOnlyList<ConnectionView> Connections(IEnumerable<Connection> people, IEnumerable<WaitingGroup> waiting, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(people);
        var groups = waiting.ToList();
        return people
            .Where(p => !p.Archived)
            .Select(p =>
            {
                int? since = p.LastContact is { } last ? today.DayNumber - last.DayNumber : null;
                int? dueIn = p.EveryDays is { } every ? (since is { } s ? every - s : 0) : null;
                var waits = groups.Where(g => SamePerson(g.Person, p.Name)).Sum(g => g.Tasks.Count);
                return new ConnectionView(p, since, dueIn, waits);
            })
            .OrderBy(v => v.IsDue ? 0 : 1)
            .ThenBy(v => v.DueInDays ?? int.MaxValue)
            .ThenBy(v => v.Connection.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Open tasks waiting on someone, grouped by who (the task's Waiting On), longest list first.</summary>
    public static IReadOnlyList<WaitingGroup> Waiting(IEnumerable<LifeTask> tasks, IEnumerable<Connection> people)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        var known = people.Where(p => !p.Archived).ToList();
        return tasks
            .Where(t => t.IsOpen && (t.State == TaskState.Waiting || !string.IsNullOrWhiteSpace(t.WaitingOn)))
            .GroupBy(t => string.IsNullOrWhiteSpace(t.WaitingOn) ? "Someone (not named)" : t.WaitingOn.Trim(), StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new WaitingGroup(g.Key, [.. g.OrderBy(t => t.DueDate ?? DateOnly.MaxValue).ThenBy(t => t.CreatedAt)], known.FirstOrDefault(p => SamePerson(g.Key, p.Name))))
            .OrderByDescending(g => g.Tasks.Count)
            .ThenBy(g => g.Person, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Cards due, people due a catch-up, decisions ready to look back on, and what's waiting on others.</summary>
    public static LogNudges Nudges(LifeOsLogData data, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(data);
        var waiting = Waiting(data.WaitingTasks, data.People);
        return new(
            [.. data.Cards.Where(c => IsDue(c, today)).OrderBy(c => c.DueOn).ThenBy(c => c.Id)],
            [.. Connections(data.People, waiting, today).Where(v => v.IsDue)],
            DueForReview(data.Decisions, today),
            waiting);
    }

    /// <summary>Due cards by deck, biggest first: "Spanish (3) and SQL (2)".</summary>
    public static IReadOnlyList<(string Deck, int Count)> DueByDeck(IEnumerable<StudyCard> due) =>
        [.. due.GroupBy(c => c.Deck, StringComparer.CurrentCultureIgnoreCase).Select(g => (g.Key, g.Count()))
            .OrderByDescending(x => x.Item2).ThenBy(x => x.Key, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>"Dana" matches "Dana Lee": a first name is how most Waiting On notes are written.</summary>
    public static bool SamePerson(string waitingOn, string name)
    {
        var a = waitingOn.Trim();
        var b = name.Trim();
        if (a.Length == 0 || b.Length == 0) return false;
        if (string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase)) return true;
        var first = b.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        return string.Equals(a, first, StringComparison.CurrentCultureIgnoreCase);
    }

    /// <summary>Decisions whose review date has come and that have no outcome yet, oldest first.</summary>
    public static IReadOnlyList<DecisionEntry> DueForReview(IEnumerable<DecisionEntry> decisions, DateOnly today) =>
        [.. decisions.Where(d => d.ReviewedAt is null && d.ReviewOn is { } r && r <= today).OrderBy(d => d.ReviewOn)];

    /// <summary>Wins in a span as plain text for a review or a résumé: newest first, grouped by month.</summary>
    public static string WinsSummary(IEnumerable<WorkWin> wins, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(wins);
        var us = CultureInfo.GetCultureInfo("en-US");
        var list = wins.Where(w => w.Date >= from && w.Date <= to).OrderByDescending(w => w.Date).ThenByDescending(w => w.Id).ToList();
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"Work wins, {from.ToString("MMM d, yyyy", us)} to {to.ToString("MMM d, yyyy", us)}\n");
        if (list.Count == 0) return sb.Append("\nNone logged yet.\n").ToString();
        foreach (var month in list.GroupBy(w => new DateOnly(w.Date.Year, w.Date.Month, 1)))
        {
            sb.Append(CultureInfo.InvariantCulture, $"\n{month.Key.ToString("MMMM yyyy", us)}\n");
            foreach (var w in month)
            {
                sb.Append("- ").Append(w.Title.Trim());
                if (!string.IsNullOrWhiteSpace(w.Impact)) sb.Append(": ").Append(w.Impact.Trim());
                if (!string.IsNullOrWhiteSpace(w.Tag)) sb.Append(" [").Append(w.Tag.Trim()).Append(']');
                sb.Append('\n');
            }
        }
        return sb.ToString();
    }
}
