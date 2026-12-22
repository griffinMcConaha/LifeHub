using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.LifeOs;

/// <summary>Learning (decisions 062 and 069): today's skill, the learning log and quizzes. Each call is its own short unit of work.</summary>
public sealed class LearningService(IDbContextFactory<LifeHubDbContext> dbFactory, TimeProvider clock)
{
    public DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
    private DateTime NowUtc => clock.GetUtcNow().UtcDateTime;

    /// <summary>The built-in lessons. A property so tests can swap in a short track.</summary>
    public IReadOnlyList<SkillLesson> Track { get; init; } = LearningTracks.Default;

    /// <summary>Every built-in lesson that may have been learned, for reviews: the track can drop lessons you learned before.</summary>
    public IReadOnlyList<SkillLesson> AllLessons { get; init; } = [.. FreeRtosPath.Lessons, .. EmbeddedTrack.Lessons];

    private static string Text(string value, int max) { var t = value.Trim(); return t.Length <= max ? t : t[..max]; }
    private static string? Optional(string? value, int max) => string.IsNullOrWhiteSpace(value) ? null : Text(value, max);

    // ---------- Today's skill ----------

    /// <summary>Today's skill, picking one if today has none (or only skipped ones). The pick stays put for the day.</summary>
    public async Task<TodaySkill> TodayAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var history = await db.DailySkills.AsNoTracking().ToListAsync(ct);
        var topics = await db.LearningTopics.AsNoTracking().ToListAsync(ct);
        var current = Learning.Current(history, Today);

        if (Learning.PickForToday(history, topics, Track, Today) is { } pick)
        {
            // An open pick from an earlier day isn't covered, so it comes back first in line.
            current = new DailySkill { Date = Today, SkillKey = pick.SkillKey, TopicId = pick.TopicId, Title = Text(pick.Title, 300), Area = Optional(pick.Area, 100), Status = DailySkillStatus.Open };
            db.DailySkills.Add(current);
            await db.SaveChangesAsync(ct);
            history.Add(current);
        }
        return View(current, history, topics);
    }

    private TodaySkill View(DailySkill? current, IReadOnlyList<DailySkill> history, IReadOnlyList<LearningTopic> topics) => new(
        current,
        current?.SkillKey is { } key ? Track.FirstOrDefault(x => x.Key == key) : null,
        current?.TopicId is { } id ? topics.FirstOrDefault(t => t.Id == id) : null,
        Learning.LeftInTrack(history, Track));

    /// <summary>
    /// The lesson a study session today would be for, without picking one: today's open pick, or what
    /// would come up next. Null when nothing is left.
    /// </summary>
    public async Task<string?> UpcomingTitleAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var history = await db.DailySkills.AsNoTracking().ToListAsync(ct);
        var topics = await db.LearningTopics.AsNoTracking().ToListAsync(ct);
        if (Learning.Current(history, Today) is { Status: DailySkillStatus.Open } open) return open.Title;
        return Learning.Next(history, topics, Track, Today)?.Title;
    }

    /// <summary>You've answered the questions and opened the lesson, so a reload shows the lesson, not the questions again.</summary>
    public async Task ReadAsync(int dailySkillId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var now = NowUtc;
        var n = await db.DailySkills.Where(d => d.Id == dailySkillId && d.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.ReadAt, now), ct);
        if (n == 0 && !await db.DailySkills.AnyAsync(d => d.Id == dailySkillId, ct))
            throw new InvalidOperationException($"Daily skill {dailySkillId} does not exist.");
    }

    /// <summary>
    /// Learned it: keep your explanation, log the minutes and add the lesson's cards to Study
    /// (skipping any already there). Returns how many cards were added.
    /// </summary>
    public async Task<int> LearnedAsync(int dailySkillId, int? minutes, string? explanation, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var pick = await db.DailySkills.FindAsync([dailySkillId], ct) ?? throw new InvalidOperationException($"Daily skill {dailySkillId} does not exist.");
        if (pick.Status == DailySkillStatus.Learned) return 0;
        pick.Status = DailySkillStatus.Learned;
        pick.AnsweredAt = NowUtc;
        pick.ReadAt ??= NowUtc;
        pick.Explanation = Optional(explanation, 4000);
        db.LearningSessions.Add(new LearningSession
        {
            Date = Today, Kind = LearningKind.Skill, Topic = pick.Title, Area = pick.Area,
            Minutes = Math.Clamp(minutes ?? Learning.DefaultSkillMinutes, 1, 600), Note = pick.Explanation, CreatedAt = NowUtc,
        });

        var added = 0;
        if (Track.FirstOrDefault(l => l.Key == pick.SkillKey) is { } lesson)
        {
            var existing = await db.StudyCards.AsNoTracking().Where(c => c.Deck == Learning.TrackDeck).ToListAsync(ct);
            foreach (var c in Learning.NewCards(lesson, existing))
            {
                db.StudyCards.Add(new StudyCard { Deck = Learning.TrackDeck, Front = c.Front, Back = c.Back, Box = 1, DueOn = Today.AddDays(1), CreatedAt = NowUtc });
                added++;
            }
        }
        await db.SaveChangesAsync(ct);
        return added;
    }

    /// <summary>"I know this already": covered, with no cards and no time logged.</summary>
    public Task KnownAsync(int dailySkillId, CancellationToken ct = default) => AnswerAsync(dailySkillId, DailySkillStatus.Known, ct);

    /// <summary>"Not today": it comes back after everything new, and today gets the next skill.</summary>
    public async Task<TodaySkill> SkipAsync(int dailySkillId, CancellationToken ct = default)
    {
        await AnswerAsync(dailySkillId, DailySkillStatus.Skipped, ct);
        return await TodayAsync(ct);
    }

    /// <summary>Another skill today, after the day's one is done.</summary>
    public async Task<TodaySkill> AnotherAsync(CancellationToken ct = default)
    {
        await using (var db = await dbFactory.CreateDbContextAsync(ct))
        {
            var history = await db.DailySkills.AsNoTracking().ToListAsync(ct);
            var topics = await db.LearningTopics.AsNoTracking().ToListAsync(ct);
            var current = Learning.Current(history, Today);
            if (current is null || current.Status == DailySkillStatus.Open) return View(current, history, topics);
            if (Learning.Next(history, topics, Track, Today) is not { } pick) return View(current, history, topics);
            db.DailySkills.Add(new DailySkill { Date = Today, SkillKey = pick.SkillKey, TopicId = pick.TopicId, Title = Text(pick.Title, 300), Area = Optional(pick.Area, 100), Status = DailySkillStatus.Open });
            await db.SaveChangesAsync(ct);
        }
        return await TodayAsync(ct);
    }

    /// <summary>
    /// The lessons you knew in an area check, marked known so they don't come up. If today's skill is
    /// one of them, today moves on to the next one. Returns how many were marked.
    /// </summary>
    public async Task<int> MarkKnownAsync(IEnumerable<string> keys, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var wanted = keys.ToHashSet(StringComparer.Ordinal);
        bool movedOn;
        int marked;
        await using (var db = await dbFactory.CreateDbContextAsync(ct))
        {
            var history = await db.DailySkills.ToListAsync(ct);
            var covered = Learning.CoveredKeys(history);
            var current = Learning.Current(history, Today);
            var now = NowUtc;
            var lessons = Track.Where(l => wanted.Contains(l.Key) && !covered.Contains(l.Key)).ToList();
            foreach (var l in lessons)
            {
                if (current is { Status: DailySkillStatus.Open } && current.SkillKey == l.Key)
                {
                    current.Status = DailySkillStatus.Known;
                    current.AnsweredAt = now;
                    continue;
                }
                db.DailySkills.Add(new DailySkill { Date = Today, SkillKey = l.Key, Title = Text(l.Title, 300), Area = Optional(l.Area, 100), Status = DailySkillStatus.Known, AnsweredAt = now, FromCheck = true });
            }
            await db.SaveChangesAsync(ct);
            movedOn = current?.Status == DailySkillStatus.Known && lessons.Any(l => l.Key == current.SkillKey);
            marked = lessons.Count;
        }
        if (movedOn) await AnotherAsync(ct);
        return marked;
    }

    /// <summary>An area check's questions: one per lesson in the area you haven't covered.</summary>
    public async Task<IReadOnlyList<(SkillLesson Lesson, LessonCard Question)>> AreaCheckAsync(string area, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var history = await db.DailySkills.AsNoTracking().ToListAsync(ct);
        return Learning.AreaCheck(history, Track, area);
    }

    /// <summary>Cards added to the track after you learned a lesson, waiting for you to add them.</summary>
    public async Task<IReadOnlyList<LessonCard>> MissingTrackCardsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var history = await db.DailySkills.AsNoTracking().ToListAsync(ct);
        var cards = await db.StudyCards.AsNoTracking().Where(c => c.Deck == Learning.TrackDeck).ToListAsync(ct);
        return Learning.MissingTrackCards(history, cards, Track);
    }

    /// <summary>Adds the missing track cards, due tomorrow like a newly learned lesson's. Returns how many.</summary>
    public async Task<int> AddMissingTrackCardsAsync(CancellationToken ct = default)
    {
        var missing = await MissingTrackCardsAsync(ct);
        if (missing.Count == 0) return 0;
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        foreach (var c in missing)
            db.StudyCards.Add(new StudyCard { Deck = Learning.TrackDeck, Front = c.Front, Back = c.Back, Box = 1, DueOn = Today.AddDays(1), CreatedAt = NowUtc });
        await db.SaveChangesAsync(ct);
        return missing.Count;
    }

    private async Task AnswerAsync(int dailySkillId, DailySkillStatus status, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var now = NowUtc;
        var n = await db.DailySkills.Where(d => d.Id == dailySkillId)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, status).SetProperty(d => d.AnsweredAt, now), ct);
        if (n == 0) throw new InvalidOperationException($"Daily skill {dailySkillId} does not exist.");
    }

    public async Task<List<DailySkill>> HistoryAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.DailySkills.AsNoTracking().Where(d => !d.FromCheck).OrderByDescending(d => d.Date).ThenByDescending(d => d.Id).ToListAsync(ct);
    }

    // ---------- Explain it again (decision 089) ----------

    /// <summary>Learned lessons due to be explained again, oldest due first.</summary>
    public async Task<IReadOnlyList<ReviewDue>> ReviewsDueAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var history = await db.DailySkills.AsNoTracking().ToListAsync(ct);
        var sessions = await db.LearningSessions.AsNoTracking().Where(s => s.Kind == LearningKind.Review).ToListAsync(ct);
        return LessonReviews.Due(history, sessions, AllLessons, Today);
    }

    /// <summary>
    /// Logs a review: your explanation, and whether you remembered it well. A shaky one brings the
    /// lesson's cards back tomorrow. Returns how many cards were brought back.
    /// </summary>
    public async Task<int> ReviewedAsync(string skillKey, string? explanation, bool good, int? minutes = null, CancellationToken ct = default)
    {
        var lesson = AllLessons.FirstOrDefault(l => l.Key == skillKey) ?? throw new InvalidOperationException($"No lesson {skillKey}.");
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.LearningSessions.Add(new LearningSession
        {
            Date = Today, Kind = LearningKind.Review, SkillKey = lesson.Key, Topic = Text(lesson.Title, 300), Area = Optional(lesson.Area, 100),
            Minutes = Math.Clamp(minutes ?? LessonReviews.DefaultMinutes, 1, 600), Note = Optional(explanation, 4000),
            Right = good ? 1 : 0, Total = 1, CreatedAt = NowUtc,
        });
        var back = 0;
        if (!good)
        {
            var fronts = lesson.Cards.Select(c => c.Front).ToHashSet(StringComparer.Ordinal);
            var cards = await db.StudyCards.Where(c => c.Deck == Learning.TrackDeck).ToListAsync(ct);
            foreach (var c in cards.Where(c => fronts.Contains(c.Front)))
            {
                c.Box = 1;
                c.DueOn = Today.AddDays(1);
                back++;
            }
        }
        await db.SaveChangesAsync(ct);
        return back;
    }

    /// <summary>What to study next, from your history, cards and reviews (decision 089).</summary>
    public async Task<IReadOnlyList<StudyTip>> TipsAsync(bool studySessionsOn, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var history = await db.DailySkills.AsNoTracking().ToListAsync(ct);
        var sessions = await db.LearningSessions.AsNoTracking().ToListAsync(ct);
        var cards = await db.StudyCards.AsNoTracking().Where(c => c.Deck == Learning.TrackDeck).ToListAsync(ct);
        var due = LessonReviews.Due(history, sessions, AllLessons, Today);
        return StudyAdvice.For(history, sessions, cards, Track, due, studySessionsOn, Today);
    }

    // ---------- Your own topics ----------

    public async Task<List<LearningTopic>> TopicsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.LearningTopics.AsNoTracking().Where(t => !t.Archived).OrderBy(t => t.CreatedAt).ThenBy(t => t.Id).ToListAsync(ct);
    }

    public async Task<LearningTopic> AddTopicAsync(string title, string? area, string? notes, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var t = new LearningTopic { Title = Text(title, 300), Area = Optional(area, 100), Notes = Optional(notes, 4000), CreatedAt = NowUtc };
        db.LearningTopics.Add(t);
        await db.SaveChangesAsync(ct);
        return t;
    }

    /// <summary>Takes a topic out of the rotation. Its history stays.</summary>
    public async Task ArchiveTopicAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.LearningTopics.Where(t => t.Id == id).ExecuteUpdateAsync(s => s.SetProperty(t => t.Archived, true), ct);
    }

    // ---------- The log ----------

    public async Task<List<LearningSession>> SessionsAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.LearningSessions.AsNoTracking().OrderByDescending(s => s.Date).ThenByDescending(s => s.Id).ToListAsync(ct);
    }

    public async Task<LearningSession> LogAsync(LearningKind kind, string topic, string? area, int minutes, string? note,
        int? right = null, int? total = null, DateOnly? date = null, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var s = new LearningSession
        {
            Date = date ?? Today, Kind = kind, Topic = Text(topic, 300), Area = Optional(area, 100), Minutes = Math.Clamp(minutes, 1, 600),
            Note = Optional(note, 4000), Right = right, Total = total, CreatedAt = NowUtc,
        };
        db.LearningSessions.Add(s);
        await db.SaveChangesAsync(ct);
        return s;
    }

    public async Task DeleteSessionAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.LearningSessions.Where(s => s.Id == id).ExecuteDeleteAsync(ct);
    }

    public async Task<LearningProgress> ProgressAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var from = Today.AddDays(-29) < Learning.WeekStart(Today) ? Today.AddDays(-29) : Learning.WeekStart(Today);
        var sessions = await db.LearningSessions.AsNoTracking().Where(s => s.Date >= from).ToListAsync(ct);
        var history = await db.DailySkills.AsNoTracking().ToListAsync(ct);
        var cards = await db.StudyCards.AsNoTracking().ToListAsync(ct);
        return Learning.Progress(sessions, history, cards, Track, Today);
    }

    // ---------- Quiz ----------

    public async Task<StudyCard> QuizAnswerAsync(int cardId, bool gotIt, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var card = await db.StudyCards.FindAsync([cardId], ct) ?? throw new InvalidOperationException($"Card {cardId} does not exist.");
        Learning.QuizAnswer(card, gotIt, Today);
        await db.SaveChangesAsync(ct);
        return card;
    }

    /// <summary>Saves cards you kept, skipping any already in the deck. Returns how many were added.</summary>
    public async Task<int> AddCardsAsync(string deck, IEnumerable<LessonCard> cards, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cards);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var existing = await db.StudyCards.AsNoTracking().ToListAsync(ct);
        // Join a deck that's already there under its own spelling, so "rust" and "Rust" stay one deck.
        var typed = Text(deck, 100);
        var name = existing.Select(c => c.Deck).FirstOrDefault(d => string.Equals(d, typed, StringComparison.CurrentCultureIgnoreCase)) ?? typed;
        var fresh = Learning.NewCards(new SkillLesson("", "", "", "", "", [.. cards.Where(c => !string.IsNullOrWhiteSpace(c.Front) && !string.IsNullOrWhiteSpace(c.Back))]), existing, name);
        foreach (var c in fresh)
            db.StudyCards.Add(new StudyCard { Deck = name, Front = Text(c.Front, 2000), Back = Text(c.Back, 4000), Box = 1, DueOn = Today, CreatedAt = NowUtc });
        await db.SaveChangesAsync(ct);
        return fresh.Count;
    }
}
