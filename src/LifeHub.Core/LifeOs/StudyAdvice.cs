using System.Globalization;

namespace LifeHub.Core.LifeOs;

public enum AdviceKind { Review, WeakArea, NewArea, Pace, Calendar }

/// <summary>One thing worth doing next, with the reason in a line and where to do it.</summary>
public sealed record StudyTip(AdviceKind Kind, string Text, string Href, string Action);

/// <summary>
/// What to study next (decision 089): fixed rules over your own history, so the same data always gives
/// the same advice and each tip says why. At most three, most useful first.
/// </summary>
public static class StudyAdvice
{
    public const int MaxTips = 3;
    /// <summary>Misses across an area's cards before it counts as weak.</summary>
    public const int WeakLapses = 3;
    /// <summary>Days without any learning before a nudge.</summary>
    public const int QuietDays = 3;

    public static IReadOnlyList<StudyTip> For(
        IEnumerable<DailySkill> history,
        IEnumerable<LearningSession> sessions,
        IEnumerable<StudyCard> cards,
        IReadOnlyList<SkillLesson> track,
        IReadOnlyList<ReviewDue> reviewsDue,
        bool studySessionsOn,
        DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(reviewsDue);
        var picks = history.ToList();
        var log = sessions.ToList();
        var tips = new List<StudyTip>();

        if (reviewsDue.Count > 0)
        {
            var first = reviewsDue[0];
            tips.Add(new(AdviceKind.Review,
                reviewsDue.Count == 1
                    ? $"Explain {first.Lesson.Title} again from memory. Retelling it now is what makes it stick."
                    : $"{reviewsDue.Count} lessons are ready to explain again, starting with {first.Lesson.Title}.",
                "/lifeos/study#review-title", "Explain it again"));
        }

        // The area whose cards you miss most, from the track's own cards in your deck.
        var areaOfFront = track.SelectMany(l => l.Cards.Select(c => (c.Front, l.Area)))
            .GroupBy(x => x.Front, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Area, StringComparer.Ordinal);
        var weak = cards.Where(c => c.Deck == Learning.TrackDeck && c.Lapses > 0 && areaOfFront.ContainsKey(c.Front))
            .GroupBy(c => areaOfFront[c.Front])
            .Select(g => (Area: g.Key, Lapses: g.Sum(c => c.Lapses), Cards: g.Count()))
            .Where(a => a.Lapses >= WeakLapses)
            .OrderByDescending(a => a.Lapses).ThenBy(a => a.Area, StringComparer.Ordinal)
            .FirstOrDefault();
        if (weak.Area is not null)
        {
            tips.Add(new(AdviceKind.WeakArea,
                $"{weak.Area} is where you miss the most cards ({weak.Lapses.ToString(CultureInfo.InvariantCulture)} {(weak.Lapses == 1 ? "miss" : "misses")} on {Learning.Plural(weak.Cards, "card")}). A quiz on the track deck brings them back.",
                "/lifeos/study?tab=cards", "Quiz the track"));
        }

        // An area you haven't touched, once you've finished something elsewhere.
        var covered = Learning.CoveredKeys(picks);
        if (covered.Count > 0)
        {
            var fresh = track.GroupBy(l => l.Area).FirstOrDefault(g => g.All(l => !covered.Contains(l.Key)) && g.Count() > 1);
            if (fresh is not null)
            {
                tips.Add(new(AdviceKind.NewArea,
                    $"You haven't started {fresh.Key} yet. Its quick check skips the {fresh.Count().ToString(CultureInfo.InvariantCulture)} lessons you already know.",
                    "/lifeos/study#check-title", "Check what you know"));
            }
        }

        var lastDay = log.Select(s => (DateOnly?)s.Date).Max();
        if (lastDay is { } d && today.DayNumber - d.DayNumber >= QuietDays)
        {
            var days = today.DayNumber - d.DayNumber;
            tips.Add(new(AdviceKind.Pace, $"It's been {days.ToString(CultureInfo.InvariantCulture)} days since you last learned something. Today's lesson takes about half an hour.",
                "/lifeos/study", "Open today's lesson"));
        }

        if (!studySessionsOn)
        {
            tips.Add(new(AdviceKind.Calendar, "Put study time on your calendar on the days you pick, and LifeHub keeps the week filled.",
                "/lifeos/study#sessions-title", "Set up study sessions"));
        }

        return [.. tips.Take(MaxTips)];
    }
}
