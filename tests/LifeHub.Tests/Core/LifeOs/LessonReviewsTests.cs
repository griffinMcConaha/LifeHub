using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.LifeOs;

public sealed class LessonReviewsTests
{
    private static readonly DateOnly Day0 = new(2026, 12, 1);

    private static readonly IReadOnlyList<SkillLesson> Track =
    [
        new("one", "Area A", "Lesson one", "S1", "T1", [new("Front one", "Back one")]),
        new("two", "Area A", "Lesson two", "S2", "T2", [new("Front two", "Back two")]),
        new("three", "Area B", "Lesson three", "S3", "T3", [new("Front three", "Back three"), new("Front three b", "Back three b")]),
        new("four", "Area B", "Lesson four", "S4", "T4", [new("Front four", "Back four")]),
    ];

    private static DailySkill Learned(string key, DateOnly day, string? explanation = "Mine") =>
        new() { Id = day.DayNumber, SkillKey = key, Title = key, Date = day, Status = DailySkillStatus.Learned, Explanation = explanation };

    private static LearningSession Review(string key, DateOnly day, bool good, int id = 0) =>
        new() { Id = id == 0 ? day.DayNumber : id, Kind = LearningKind.Review, SkillKey = key, Topic = key, Date = day, Right = good ? 1 : 0, Total = 1, Note = "Again " + day.Day };

    [Fact]
    public void A_lesson_is_due_a_week_after_you_learn_it()
    {
        DailySkill[] history = [Learned("one", Day0)];
        Assert.Empty(LessonReviews.Due(history, [], Track, Day0.AddDays(6)));
        var r = Assert.Single(LessonReviews.Due(history, [], Track, Day0.AddDays(7)));
        Assert.Equal(("one", Day0, Day0.AddDays(7), "Mine", 0, 30), (r.Lesson.Key, r.LearnedOn, r.DueOn, r.LastExplanation, r.Streak, r.NextGapIfGood));
    }

    [Fact]
    public void Good_reviews_space_out_then_stop()
    {
        DailySkill[] history = [Learned("one", Day0)];
        var first = Review("one", Day0.AddDays(7), true);
        var r = Assert.Single(LessonReviews.Schedule(history, [first], Track));
        Assert.Equal((Day0.AddDays(37), 1, (int?)90, "Again 8"), (r.DueOn, r.Streak, r.NextGapIfGood, r.LastExplanation));

        var second = Review("one", Day0.AddDays(37), true);
        Assert.Equal((Day0.AddDays(127), (int?)null), (LessonReviews.Schedule(history, [first, second], Track)[0].DueOn, LessonReviews.Schedule(history, [first, second], Track)[0].NextGapIfGood));

        var third = Review("one", Day0.AddDays(127), true);
        Assert.Empty(LessonReviews.Schedule(history, [first, second, third], Track));
    }

    [Fact]
    public void A_shaky_review_starts_over_at_a_week()
    {
        DailySkill[] history = [Learned("one", Day0)];
        LearningSession[] reviews = [Review("one", Day0.AddDays(7), true), Review("one", Day0.AddDays(37), false)];
        var r = Assert.Single(LessonReviews.Schedule(history, reviews, Track));
        Assert.Equal((Day0.AddDays(44), 0), (r.DueOn, r.Streak));
    }

    [Fact]
    public void Only_learned_lessons_count_and_oldest_due_comes_first()
    {
        DailySkill[] history =
        [
            Learned("two", Day0.AddDays(2)),
            Learned("one", Day0),
            new() { Id = 9, SkillKey = "three", Title = "three", Date = Day0, Status = DailySkillStatus.Known },
            new() { Id = 10, SkillKey = "four", Title = "four", Date = Day0, Status = DailySkillStatus.Skipped },
            Learned("gone", Day0),
        ];
        Assert.Equal(["one", "two"], LessonReviews.Due(history, [], Track, Day0.AddDays(20)).Select(r => r.Lesson.Key));
    }
}

public sealed class StudyAdviceTests
{
    private static readonly DateOnly Today = new(2026, 12, 21);

    private static readonly IReadOnlyList<SkillLesson> Track =
    [
        new("one", "Area A", "Lesson one", "S1", "T1", [new("Front one", "Back one")]),
        new("two", "Area A", "Lesson two", "S2", "T2", [new("Front two", "Back two")]),
        new("three", "Area B", "Lesson three", "S3", "T3", [new("Front three", "Back three")]),
        new("four", "Area B", "Lesson four", "S4", "T4", [new("Front four", "Back four")]),
    ];

    [Fact]
    public void A_fresh_start_only_offers_the_calendar()
    {
        var tips = StudyAdvice.For([], [], [], Track, [], studySessionsOn: false, Today);
        Assert.Equal([AdviceKind.Calendar], tips.Select(t => t.Kind));
        Assert.Empty(StudyAdvice.For([], [], [], Track, [], studySessionsOn: true, Today));
    }

    [Fact]
    public void Reviews_weak_and_new_areas_come_first_and_stop_at_three()
    {
        DailySkill[] history = [new() { Id = 1, SkillKey = "one", Title = "Lesson one", Date = Today.AddDays(-8), Status = DailySkillStatus.Learned }];
        LearningSession[] log = [new() { Id = 1, Date = Today.AddDays(-5), Topic = "Lesson one", Minutes = 20 }];
        StudyCard[] cards =
        [
            new() { Deck = Learning.TrackDeck, Front = "Front one", Lapses = 2 },
            new() { Deck = Learning.TrackDeck, Front = "Front two", Lapses = 1 },
            new() { Deck = "Mine", Front = "Front three", Lapses = 9 },
        ];
        var due = LessonReviews.Due(history, [], Track, Today);

        var tips = StudyAdvice.For(history, log, cards, Track, due, studySessionsOn: false, Today);

        Assert.Equal([AdviceKind.Review, AdviceKind.WeakArea, AdviceKind.NewArea], tips.Select(t => t.Kind));
        Assert.Contains("Lesson one", tips[0].Text);
        Assert.Contains("Area A is where you miss the most cards (3 misses on 2 cards)", tips[1].Text);
        Assert.Contains("You haven't started Area B", tips[2].Text);
    }

    [Fact]
    public void A_quiet_spell_gets_a_nudge()
    {
        LearningSession[] log = [new() { Id = 1, Date = Today.AddDays(-4), Topic = "x", Minutes = 20 }];
        var tip = Assert.Single(StudyAdvice.For([], log, [], Track, [], studySessionsOn: true, Today));
        Assert.Equal(AdviceKind.Pace, tip.Kind);
        Assert.StartsWith("It's been 4 days", tip.Text);
    }
}
