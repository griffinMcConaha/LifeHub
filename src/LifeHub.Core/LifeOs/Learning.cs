using System.Globalization;

namespace LifeHub.Core.LifeOs;

// Learning (decision 062): a skill a day, a log of what you studied, and quizzes on the Study cards.
// Three small tables; progress is counted from them, never stored. No streaks (decision 046).
// Decision 069: questions before each lesson, explaining it back, and area checks to skip what you know.
// Decision 085: explaining a lesson again from memory, a week, a month and three months later.

/// <summary>Something you want to learn, added by you. Your topics take the next free days, ahead of the built-in track.</summary>
public class LearningTopic
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string? Area { get; set; }
    public string? Notes { get; set; }
    public bool Archived { get; set; }
    public DateTime CreatedAt { get; set; }
}

public enum DailySkillStatus
{
    /// <summary>Picked for the day and not answered yet. An open skill from an earlier day comes back.</summary>
    Open,
    Learned,
    /// <summary>"I know this already": counts as covered, adds no cards and no learning day.</summary>
    Known,
    /// <summary>"Not today": comes back after everything you haven't seen yet.</summary>
    Skipped,
}

/// <summary>One pick of the day's skill. A day can hold several when you skip one or ask for another.</summary>
public class DailySkill
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>The built-in lesson's key, or null for one of your own topics.</summary>
    public string? SkillKey { get; set; }
    public int? TopicId { get; set; }
    /// <summary>The title when it was picked, so history reads the same if a lesson is reworded later.</summary>
    public string Title { get; set; } = "";
    public string? Area { get; set; }
    public DailySkillStatus Status { get; set; }
    public DateTime? AnsweredAt { get; set; }
    /// <summary>When you answered the questions and opened the lesson, so a reload doesn't ask them again.</summary>
    public DateTime? ReadAt { get; set; }
    /// <summary>The lesson in your own words, written before you marked it learned.</summary>
    public string? Explanation { get; set; }
    /// <summary>Marked known in an area check, not picked for the day. Never today's skill.</summary>
    public bool FromCheck { get; set; }
}

/// <summary>Review is explaining a lesson again from memory, a week or more after learning it (decision 085).</summary>
public enum LearningKind { Skill, Study, Quiz, Other, Review }

/// <summary>A stretch of learning: the day's skill, a round of cards, a quiz, or anything you log by hand.</summary>
public class LearningSession
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public LearningKind Kind { get; set; }
    public string Topic { get; set; } = "";
    public string? Area { get; set; }
    public int Minutes { get; set; }
    public string? Note { get; set; }
    /// <summary>For a review: the built-in lesson it was for.</summary>
    public string? SkillKey { get; set; }
    /// <summary>For a round of cards or a quiz: how many were right, of how many.</summary>
    public int? Right { get; set; }
    public int? Total { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// A built-in lesson: what it is, a small thing to try, and cards that join Study when you learn it.
/// Path lessons (decision 073) add longer sections, often with code, and take longer.
/// </summary>
public sealed record SkillLesson(string Key, string Area, string Title, string Summary, string TryIt, IReadOnlyList<LessonCard> Cards,
    IReadOnlyList<LessonSection>? Sections = null, int Minutes = Learning.DefaultSkillMinutes)
{
    /// <summary>The whole lesson as text: the summary, then each section, for checking an explanation against.</summary>
    public string FullText => Sections is not { Count: > 0 } sections
        ? Summary
        : Summary + "\n\n" + string.Join("\n\n", sections.Select(s => s.Heading + ": " + s.Text + (s.Code is { } c ? "\n" + c : "")));
}

/// <summary>One part of a longer lesson: a heading, a paragraph and an optional code example.</summary>
public sealed record LessonSection(string Heading, string Text, string? Code = null);

public sealed record LessonCard(string Front, string Back);

/// <summary>The day's skill, from the track or your own topics.</summary>
public sealed record SkillPick(string? SkillKey, int? TopicId, string Title, string? Area)
{
    public static SkillPick From(SkillLesson lesson) => new(lesson.Key, null, lesson.Title, lesson.Area);
    public static SkillPick From(LearningTopic topic) => new(null, topic.Id, topic.Title, topic.Area);
}

/// <summary>Where today's skill stands: the current pick (null once the track and your topics are all covered) and whether it's done.</summary>
public sealed record TodaySkill(DailySkill? Current, SkillLesson? Lesson, LearningTopic? Topic, int LeftInTrack)
{
    public bool Done => Current?.Status is DailySkillStatus.Learned or DailySkillStatus.Known;
}

public sealed record AreaProgress(string Area, int Covered, int Total);

public sealed record DayActivity(DateOnly Date, int Minutes, bool Learned);

/// <summary>Counted from the log, the day's picks and the cards. Nothing here resets.</summary>
public sealed record LearningProgress(
    int DaysLearnedLast30,
    int MinutesThisWeek,
    int MinutesLast30,
    IReadOnlyList<DayActivity> Week,
    IReadOnlyList<AreaProgress> Areas,
    int SkillsLearned,
    int CardsTotal,
    int CardsSolid);

public static class Learning
{
    /// <summary>The deck that cards from the built-in track join.</summary>
    public const string TrackDeck = "Embedded";

    /// <summary>How many cards a quiz asks.</summary>
    public const int QuizSize = 10;

    /// <summary>A card in this box or above has been answered right at least three times in a row.</summary>
    public const int SolidBox = 4;

    /// <summary>Minutes logged for a learned skill unless you say otherwise.</summary>
    public const int DefaultSkillMinutes = 15;

    /// <summary>How many of a lesson's cards are asked before you read it.</summary>
    public const int QuestionsFirst = 3;

    /// <summary>The shortest explanation that counts: about a sentence.</summary>
    public const int MinExplanation = 20;

    /// <summary>
    /// The questions asked before a lesson: its first cards. Answering, even with a guess, before
    /// reading makes the lesson stick better than reading alone (decision 069).
    /// </summary>
    public static IReadOnlyList<LessonCard> Questions(SkillLesson lesson)
    {
        ArgumentNullException.ThrowIfNull(lesson);
        return [.. lesson.Cards.Take(QuestionsFirst)];
    }

    /// <summary>Whether an explanation is long enough to count. Blank or a few words isn't.</summary>
    public static bool Explained(string? text) => !string.IsNullOrWhiteSpace(text) && text.Trim().Length >= MinExplanation;

    /// <summary>
    /// An area check: one question for each lesson in the area you haven't learned or marked known,
    /// in track order. The question is the lesson's first card.
    /// </summary>
    public static IReadOnlyList<(SkillLesson Lesson, LessonCard Question)> AreaCheck(IEnumerable<DailySkill> history, IReadOnlyList<SkillLesson> track, string area)
    {
        ArgumentNullException.ThrowIfNull(track);
        var covered = CoveredKeys(history);
        return [.. track.Where(l => l.Area == area && !covered.Contains(l.Key) && l.Cards.Count > 0).Select(l => (l, l.Cards[0]))];
    }

    private static bool Covered(DailySkillStatus s) => s is DailySkillStatus.Learned or DailySkillStatus.Known;

    private static string ItemKey(DailySkill d) => d.SkillKey is { } k ? "s:" + k : "t:" + d.TopicId?.ToString(CultureInfo.InvariantCulture);
    private static string ItemKey(SkillPick p) => p.SkillKey is { } k ? "s:" + k : "t:" + p.TopicId?.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The next skill to learn. Your own topics come first, oldest first; then the track in order;
    /// then anything you skipped, the longest-skipped first. Anything learned or known is left out,
    /// and so is anything skipped today. An item's latest answer is the one that counts.
    /// </summary>
    public static SkillPick? Next(IEnumerable<DailySkill> history, IEnumerable<LearningTopic> topics, IReadOnlyList<SkillLesson> track, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(topics);
        ArgumentNullException.ThrowIfNull(track);

        var latest = history.Where(d => d.Status != DailySkillStatus.Open)
            .GroupBy(ItemKey)
            .ToDictionary(g => g.Key, g => g.OrderBy(d => d.Date).ThenBy(d => d.Id).Last());

        var candidates = topics.Where(t => !t.Archived).OrderBy(t => t.CreatedAt).ThenBy(t => t.Id).Select(SkillPick.From)
            .Concat(track.Select(SkillPick.From))
            .ToList();

        SkillPick? skippedPick = null;
        DailySkill? skippedRow = null;
        foreach (var c in candidates)
        {
            if (!latest.TryGetValue(ItemKey(c), out var last)) return c;
            if (last.Status != DailySkillStatus.Skipped || last.Date == today) continue;
            if (skippedRow is null || (last.Date, last.Id).CompareTo((skippedRow.Date, skippedRow.Id)) < 0)
            {
                skippedRow = last;
                skippedPick = c;
            }
        }
        return skippedPick;
    }

    /// <summary>Today's latest pick, or null when nothing has been picked today.</summary>
    public static DailySkill? Current(IEnumerable<DailySkill> history, DateOnly today) =>
        history.Where(d => d.Date == today && !d.FromCheck).OrderBy(d => d.Id).LastOrDefault();

    /// <summary>
    /// What today's pick should be: keep today's latest unless it was skipped; carry over an open pick
    /// from an earlier day; otherwise pick fresh. Null means keep what's there (or nothing is left).
    /// </summary>
    public static SkillPick? PickForToday(IReadOnlyList<DailySkill> history, IEnumerable<LearningTopic> topics, IReadOnlyList<SkillLesson> track, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(history);
        var current = Current(history, today);
        if (current is not null && current.Status != DailySkillStatus.Skipped) return null;
        return Next(history, topics, track, today);
    }

    /// <summary>Built-in lessons not yet learned or marked known.</summary>
    public static int LeftInTrack(IEnumerable<DailySkill> history, IReadOnlyList<SkillLesson> track)
    {
        ArgumentNullException.ThrowIfNull(track);
        var covered = CoveredKeys(history);
        return track.Count(l => !covered.Contains(l.Key));
    }

    /// <summary>Built-in lessons whose latest answer is learned or known.</summary>
    public static HashSet<string> CoveredKeys(IEnumerable<DailySkill> history)
    {
        ArgumentNullException.ThrowIfNull(history);
        return history.Where(d => d.SkillKey is not null && d.Status != DailySkillStatus.Open)
            .GroupBy(d => d.SkillKey!)
            .Where(g => Covered(g.OrderBy(d => d.Date).ThenBy(d => d.Id).Last().Status))
            .Select(g => g.Key)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Built-in lessons whose latest answer is learned (not just known).</summary>
    public static HashSet<string> LearnedKeys(IEnumerable<DailySkill> history)
    {
        ArgumentNullException.ThrowIfNull(history);
        return history.Where(d => d.SkillKey is not null && d.Status != DailySkillStatus.Open)
            .GroupBy(d => d.SkillKey!)
            .Where(g => g.OrderBy(d => d.Date).ThenBy(d => d.Id).Last().Status == DailySkillStatus.Learned)
            .Select(g => g.Key)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Track cards for lessons you've learned that aren't in your deck: new cards added to a lesson
    /// after you learned it. Offered, never added by themselves, so a card you deleted stays deleted
    /// unless you ask.
    /// </summary>
    public static IReadOnlyList<LessonCard> MissingTrackCards(IEnumerable<DailySkill> history, IEnumerable<StudyCard> cards, IReadOnlyList<SkillLesson> track)
    {
        ArgumentNullException.ThrowIfNull(track);
        var learned = LearnedKeys(history);
        var have = cards.ToList();
        var missing = new List<LessonCard>();
        foreach (var lesson in track.Where(l => learned.Contains(l.Key)))
        {
            foreach (var c in NewCards(lesson, have.Concat(missing.Select(m => new StudyCard { Deck = TrackDeck, Front = m.Front }))))
                missing.Add(c);
        }
        return missing;
    }

    /// <summary>
    /// Cards for a quiz: the shakiest first (lowest box, then most misses, then soonest due), due or not.
    /// </summary>
    public static IReadOnlyList<StudyCard> QuizCards(IEnumerable<StudyCard> cards, string? deck = null, int count = QuizSize)
    {
        ArgumentNullException.ThrowIfNull(cards);
        return [.. cards.Where(c => deck is null || string.Equals(c.Deck, deck, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(c => c.Box).ThenByDescending(c => c.Lapses).ThenBy(c => c.DueOn).ThenBy(c => c.Id)
            .Take(Math.Max(0, count))];
    }

    /// <summary>
    /// A quiz answer. A quiz is extra practice, so a right answer leaves the spacing alone; a miss
    /// sends the card back to box 1, due tomorrow, as it would in a review.
    /// </summary>
    public static void QuizAnswer(StudyCard card, bool gotIt, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(card);
        card.Reviews++;
        if (gotIt) return;
        card.Box = 1;
        card.Lapses++;
        card.DueOn = today.AddDays(1);
    }

    /// <summary>Monday of the week that holds the day.</summary>
    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    public static LearningProgress Progress(
        IEnumerable<LearningSession> sessions, IEnumerable<DailySkill> history, IEnumerable<StudyCard> cards,
        IReadOnlyList<SkillLesson> track, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(track);

        var logged = sessions.ToList();
        var picks = history.ToList();
        var learnedDays = logged.Select(s => s.Date).ToHashSet();

        var from30 = today.AddDays(-29);
        var weekStart = WeekStart(today);
        var week = Enumerable.Range(0, 7).Select(i => weekStart.AddDays(i))
            .Select(d => new DayActivity(d, logged.Where(s => s.Date == d).Sum(s => s.Minutes), learnedDays.Contains(d)))
            .ToList();

        var coveredKeys = CoveredKeys(picks);

        var areas = track.GroupBy(l => l.Area)
            .Select(g => new AreaProgress(g.Key, g.Count(l => coveredKeys.Contains(l.Key)), g.Count()))
            .ToList();

        var allCards = cards.ToList();
        return new LearningProgress(
            learnedDays.Count(d => d >= from30 && d <= today),
            week.Where(d => d.Date <= today).Sum(d => d.Minutes),
            logged.Where(s => s.Date >= from30 && s.Date <= today).Sum(s => s.Minutes),
            week,
            areas,
            picks.Where(d => d.Status == DailySkillStatus.Learned).Select(ItemKey).Distinct(StringComparer.Ordinal).Count(),
            allCards.Count,
            allCards.Count(c => c.Box >= SolidBox));
    }

    /// <summary>Cards from a lesson that aren't already in the deck (matched on the front, ignoring case and spacing).</summary>
    public static IReadOnlyList<LessonCard> NewCards(SkillLesson lesson, IEnumerable<StudyCard> existing, string deck = TrackDeck)
    {
        ArgumentNullException.ThrowIfNull(lesson);
        var have = existing.Where(c => string.Equals(c.Deck, deck, StringComparison.CurrentCultureIgnoreCase))
            .Select(c => Normalize(c.Front)).ToHashSet(StringComparer.Ordinal);
        return [.. lesson.Cards.Where(c => have.Add(Normalize(c.Front)))];
    }

    private static string Normalize(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    public static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n.ToString(CultureInfo.InvariantCulture)} {word}s";
}
