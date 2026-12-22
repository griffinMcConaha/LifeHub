namespace LifeHub.Core.LifeOs;

/// <summary>A learned lesson that's due to be explained again from memory.</summary>
public sealed record ReviewDue(SkillLesson Lesson, DateOnly LearnedOn, DateOnly LastOn, DateOnly DueOn, string? LastExplanation, int Streak)
{
    /// <summary>Days until the next review if this one goes well, or null when it would be the last.</summary>
    public int? NextGapIfGood => Streak + 1 < LessonReviews.Gaps.Count ? LessonReviews.Gaps[Streak + 1] : null;
}

/// <summary>
/// Explain it again (decision 089): a week after you learn a lesson, then a month after that, then three
/// months, you explain it from memory. Remembering it well moves it to the next gap; a shaky one starts
/// over at a week and its cards come back tomorrow. After three good ones it's done.
/// </summary>
public static class LessonReviews
{
    /// <summary>Days to the next review, by how many good ones in a row came before.</summary>
    public static IReadOnlyList<int> Gaps { get; } = [7, 30, 90];

    public const int DefaultMinutes = 10;

    /// <summary>Every learned lesson whose next review is due by <paramref name="today"/>, oldest due first.</summary>
    public static IReadOnlyList<ReviewDue> Due(IEnumerable<DailySkill> history, IEnumerable<LearningSession> sessions,
        IReadOnlyList<SkillLesson> lessons, DateOnly today) =>
        [.. Schedule(history, sessions, lessons).Where(r => r.DueOn <= today).OrderBy(r => r.DueOn).ThenBy(r => r.LearnedOn)];

    /// <summary>When each learned lesson is next due, done ones left out.</summary>
    public static IReadOnlyList<ReviewDue> Schedule(IEnumerable<DailySkill> history, IEnumerable<LearningSession> sessions, IReadOnlyList<SkillLesson> lessons)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(lessons);
        var byKey = lessons.GroupBy(l => l.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var learned = Learning.LearnedKeys(history);
        var reviews = sessions.Where(s => s.Kind == LearningKind.Review && s.SkillKey is not null)
            .GroupBy(s => s.SkillKey!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderBy(s => s.Date).ThenBy(s => s.Id).ToList(), StringComparer.Ordinal);

        var list = new List<ReviewDue>();
        foreach (var key in learned)
        {
            if (!byKey.TryGetValue(key, out var lesson)) continue;
            var row = history.Where(d => d.SkillKey == key && d.Status == DailySkillStatus.Learned)
                .OrderBy(d => d.Date).ThenBy(d => d.Id).Last();
            var done = reviews.GetValueOrDefault(key) ?? [];
            var good = 0;
            for (var i = done.Count - 1; i >= 0 && IsGood(done[i]); i--) good++;
            if (good >= Gaps.Count) continue;
            var last = done.Count > 0 ? done[^1] : null;
            var lastOn = last?.Date ?? row.Date;
            list.Add(new ReviewDue(lesson, row.Date, lastOn, lastOn.AddDays(Gaps[good]),
                last?.Note ?? row.Explanation, good));
        }
        return list;
    }

    /// <summary>A review you said went well.</summary>
    public static bool IsGood(LearningSession review) => review.Right is > 0;
}
