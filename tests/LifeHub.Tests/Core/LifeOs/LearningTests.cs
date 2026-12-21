using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.LifeOs;

public sealed class LearningTests
{
    private static readonly DateOnly Today = new(2026, 12, 16); // a Wednesday

    private static SkillLesson Lesson(string key, string area = "A") =>
        new(key, area, $"Lesson {key}", "Summary", "Try", [new LessonCard($"Q {key}", $"A {key}")]);

    private static readonly IReadOnlyList<SkillLesson> Track = [Lesson("a"), Lesson("b"), Lesson("c", "B")];

    private static int _id;

    private static DailySkill Pick(string? key, DailySkillStatus status, DateOnly date, int? topicId = null) =>
        new() { Id = ++_id, Date = date, SkillKey = key, TopicId = topicId, Title = key ?? "topic", Status = status };

    [Fact]
    public void The_track_runs_in_order_and_leaves_out_what_is_learned_or_known()
    {
        Assert.Equal("a", Learning.Next([], [], Track, Today)!.SkillKey);

        var history = new[] { Pick("a", DailySkillStatus.Learned, Today.AddDays(-2)), Pick("b", DailySkillStatus.Known, Today.AddDays(-1)) };
        Assert.Equal("c", Learning.Next(history, [], Track, Today)!.SkillKey);

        var all = history.Append(Pick("c", DailySkillStatus.Learned, Today)).ToList();
        Assert.Null(Learning.Next(all, [], Track, Today));
        Assert.Equal(0, Learning.LeftInTrack(all, Track));
    }

    [Fact]
    public void Your_own_topics_come_first_oldest_first_and_archived_ones_drop_out()
    {
        var topics = new[]
        {
            new LearningTopic { Id = 7, Title = "Zephyr", CreatedAt = new DateTime(2026, 12, 2) },
            new LearningTopic { Id = 3, Title = "Rust", CreatedAt = new DateTime(2026, 12, 1) },
            new LearningTopic { Id = 9, Title = "Old", CreatedAt = new DateTime(2026, 11, 1), Archived = true },
        };
        var first = Learning.Next([], topics, Track, Today)!;
        Assert.Equal(3, first.TopicId);
        Assert.Null(first.SkillKey);

        var next = Learning.Next([Pick(null, DailySkillStatus.Learned, Today.AddDays(-1), topicId: 3)], topics, Track, Today)!;
        Assert.Equal(7, next.TopicId);
    }

    [Fact]
    public void Skipped_skills_come_back_after_everything_new_but_not_on_the_day_they_were_skipped()
    {
        var history = new List<DailySkill> { Pick("a", DailySkillStatus.Skipped, Today) };
        Assert.Equal("b", Learning.Next(history, [], Track, Today)!.SkillKey);

        history.Add(Pick("b", DailySkillStatus.Learned, Today));
        history.Add(Pick("c", DailySkillStatus.Learned, Today));
        Assert.Null(Learning.Next(history, [], Track, Today));
        Assert.Equal("a", Learning.Next(history, [], Track, Today.AddDays(1))!.SkillKey);
    }

    [Fact]
    public void The_longest_skipped_comes_back_first_and_a_later_answer_wins()
    {
        var history = new List<DailySkill>
        {
            Pick("b", DailySkillStatus.Skipped, Today.AddDays(-3)),
            Pick("a", DailySkillStatus.Skipped, Today.AddDays(-2)),
            Pick("c", DailySkillStatus.Learned, Today.AddDays(-1)),
        };
        Assert.Equal("b", Learning.Next(history, [], Track, Today)!.SkillKey);

        history.Add(Pick("b", DailySkillStatus.Learned, Today.AddDays(-1)));
        Assert.Equal("a", Learning.Next(history, [], Track, Today)!.SkillKey);
        Assert.Equal(1, Learning.LeftInTrack(history, Track));
    }

    [Fact]
    public void Today_keeps_its_pick_until_it_is_skipped_and_an_open_one_from_yesterday_comes_back()
    {
        var open = Pick("a", DailySkillStatus.Open, Today);
        Assert.Null(Learning.PickForToday([open], [], Track, Today));

        var learned = Pick("a", DailySkillStatus.Learned, Today);
        Assert.Null(Learning.PickForToday([learned], [], Track, Today));

        var skipped = Pick("a", DailySkillStatus.Skipped, Today);
        Assert.Equal("b", Learning.PickForToday([skipped], [], Track, Today)!.SkillKey);

        var yesterday = Pick("a", DailySkillStatus.Open, Today.AddDays(-1));
        Assert.Equal("a", Learning.PickForToday([yesterday], [], Track, Today)!.SkillKey);
    }

    [Fact]
    public void A_quiz_takes_the_shakiest_cards_first_due_or_not()
    {
        var cards = new[]
        {
            new StudyCard { Id = 1, Deck = "Embedded", Box = 3, DueOn = Today.AddDays(5) },
            new StudyCard { Id = 2, Deck = "Embedded", Box = 1, Lapses = 0, DueOn = Today.AddDays(1) },
            new StudyCard { Id = 3, Deck = "Embedded", Box = 1, Lapses = 2, DueOn = Today.AddDays(3) },
            new StudyCard { Id = 4, Deck = "Spanish", Box = 1, DueOn = Today },
        };
        Assert.Equal([3, 4, 2, 1], Learning.QuizCards(cards).Select(c => c.Id));
        Assert.Equal([3, 2], Learning.QuizCards(cards, "embedded", 2).Select(c => c.Id));
        Assert.Equal(10, Learning.QuizCards(Enumerable.Range(1, 30).Select(i => new StudyCard { Id = i, Deck = "D" })).Count);
    }

    [Fact]
    public void A_right_quiz_answer_keeps_the_schedule_and_a_miss_brings_the_card_back_tomorrow()
    {
        var card = new StudyCard { Box = 4, DueOn = Today.AddDays(10) };
        Learning.QuizAnswer(card, gotIt: true, Today);
        Assert.Equal((4, Today.AddDays(10), 1, 0), (card.Box, card.DueOn, card.Reviews, card.Lapses));

        Learning.QuizAnswer(card, gotIt: false, Today);
        Assert.Equal((1, Today.AddDays(1), 2, 1), (card.Box, card.DueOn, card.Reviews, card.Lapses));
    }

    [Fact]
    public void Weeks_start_on_monday()
    {
        Assert.Equal(new DateOnly(2026, 12, 14), Learning.WeekStart(Today));
        Assert.Equal(new DateOnly(2026, 12, 14), Learning.WeekStart(new DateOnly(2026, 12, 20))); // Sunday
        Assert.Equal(new DateOnly(2026, 12, 14), Learning.WeekStart(new DateOnly(2026, 12, 14)));
    }

    [Fact]
    public void Progress_counts_days_minutes_areas_and_solid_cards_without_a_streak()
    {
        LearningSession S(int daysAgo, int minutes) => new() { Date = Today.AddDays(-daysAgo), Minutes = minutes, Topic = "x" };
        var sessions = new[] { S(0, 10), S(0, 5), S(1, 20), S(2, 15), S(29, 30), S(30, 99), S(40, 99) };
        var history = new[]
        {
            Pick("a", DailySkillStatus.Learned, Today.AddDays(-2)),
            Pick("b", DailySkillStatus.Known, Today.AddDays(-1)),
            Pick("c", DailySkillStatus.Skipped, Today),
            Pick(null, DailySkillStatus.Learned, Today, topicId: 5),
        };
        var cards = new[] { new StudyCard { Box = 4 }, new StudyCard { Box = 5 }, new StudyCard { Box = 1 } };

        var p = Learning.Progress(sessions, history, cards, Track, Today);

        Assert.Equal(4, p.DaysLearnedLast30); // today, 1, 2 and 29 days ago; 30 and 40 are outside
        Assert.Equal(50, p.MinutesThisWeek); // Monday to today
        Assert.Equal(80, p.MinutesLast30);
        Assert.Equal(7, p.Week.Count);
        Assert.Equal(new DateOnly(2026, 12, 14), p.Week[0].Date);
        Assert.True(p.Week[2].Learned);
        Assert.Equal(15, p.Week[2].Minutes);
        Assert.False(p.Week[3].Learned);
        Assert.Equal([new AreaProgress("A", 2, 2), new AreaProgress("B", 0, 1)], p.Areas);
        Assert.Equal(2, p.SkillsLearned); // lesson a and topic 5; known doesn't count as learned
        Assert.Equal((3, 2), (p.CardsTotal, p.CardsSolid));
    }

    [Fact]
    public void New_cards_skip_ones_already_in_the_deck_ignoring_case_and_spacing()
    {
        var lesson = new SkillLesson("k", "A", "T", "S", "T", [new("What is  ARR?", "x"), new("Another", "y"), new("another", "z")]);
        var existing = new[] { new StudyCard { Deck = "embedded", Front = "what is ARR?" }, new StudyCard { Deck = "Other", Front = "Another" } };
        var fresh = Learning.NewCards(lesson, existing);
        Assert.Equal(["Another"], fresh.Select(c => c.Front));
    }

    [Fact]
    public void The_built_in_track_is_well_formed()
    {
        var lessons = EmbeddedTrack.Lessons;
        Assert.True(lessons.Count >= 40);
        Assert.Equal(lessons.Count, lessons.Select(l => l.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.All(lessons, l =>
        {
            Assert.Matches("^[a-z0-9-]+$", l.Key);
            Assert.True(l.Key.Length <= 80);
            Assert.False(string.IsNullOrWhiteSpace(l.Title));
            Assert.True(l.Title.Length <= 300);
            Assert.False(string.IsNullOrWhiteSpace(l.Summary));
            Assert.False(string.IsNullOrWhiteSpace(l.TryIt));
            // Enough cards for the questions first, and the why and when ones besides (decision 069).
            Assert.InRange(l.Cards.Count, Learning.QuestionsFirst + 1, 6);
            Assert.All(l.Cards, c => Assert.False(string.IsNullOrWhiteSpace(c.Front) || string.IsNullOrWhiteSpace(c.Back)));
        });
        // Every card front is unique across the track, so learning one lesson never blocks another's cards.
        var fronts = lessons.SelectMany(l => l.Cards).Select(c => c.Front.ToLowerInvariant()).ToList();
        Assert.Equal(fronts.Count, fronts.Distinct().Count());
        Assert.Equal("c-volatile", EmbeddedTrack.Lessons[0].Key);
        Assert.Same(EmbeddedTrack.Lessons[1], EmbeddedTrack.Find("c-memory-map"));
        Assert.Null(EmbeddedTrack.Find("nope"));
    }

    [Fact]
    public void The_freertos_path_is_short_deep_and_comes_first()
    {
        var path = FreeRtosPath.Lessons;
        Assert.InRange(path.Count, 6, 10);
        Assert.All(path, l =>
        {
            Assert.Matches("^frt-[a-z0-9-]+$", l.Key);
            Assert.Equal(FreeRtosPath.Area, l.Area);
            Assert.Equal(FreeRtosPath.LessonMinutes, l.Minutes);
            Assert.True(l.Sections is { Count: >= 3 }, $"{l.Key} needs at least 3 sections");
            Assert.StartsWith("Project step", l.TryIt, StringComparison.Ordinal);
            Assert.Equal(5, l.Cards.Count);
            Assert.Contains(l.Sections![0].Text, l.FullText, StringComparison.Ordinal);
        });

        var track = LearningTracks.Default;
        Assert.Equal(path, track.Take(path.Count));
        Assert.DoesNotContain(track, l => l.Area == EmbeddedTrack.Rtos);
        Assert.Equal(track.Count, track.Select(l => l.Key).Distinct(StringComparer.Ordinal).Count());
        // Card fronts stay unique across the path and the survey, so no lesson blocks another's cards.
        var fronts = path.Concat(EmbeddedTrack.Lessons).SelectMany(l => l.Cards).Select(c => c.Front.ToLowerInvariant()).ToList();
        Assert.Equal(fronts.Count, fronts.Distinct().Count());
        Assert.Same(path[1], FreeRtosPath.Find("frt-timing"));
    }

    [Fact]
    public void Questions_first_are_the_lessons_first_cards_and_an_explanation_needs_a_sentence()
    {
        var lesson = new SkillLesson("k", "A", "T", "S", "Try", [new("1", "a"), new("2", "b"), new("3", "c"), new("4", "d")]);
        Assert.Equal(["1", "2", "3"], Learning.Questions(lesson).Select(c => c.Front));
        Assert.Equal(["Q a"], Learning.Questions(Lesson("a")).Select(c => c.Front));

        Assert.False(Learning.Explained(null));
        Assert.False(Learning.Explained("   it stores bits    "));
        Assert.True(Learning.Explained("It keeps the reads in, so the loop sees the flag."));
    }

    [Fact]
    public void An_area_check_asks_one_question_per_lesson_not_yet_covered()
    {
        var track = new[] { Lesson("a"), Lesson("b"), Lesson("c", "B"), Lesson("d") };
        var history = new[] { Pick("b", DailySkillStatus.Learned, Today.AddDays(-1)) };

        var check = Learning.AreaCheck(history, track, "A");
        Assert.Equal(["a", "d"], check.Select(q => q.Lesson.Key));
        Assert.Equal("Q a", check[0].Question.Front);
        Assert.Empty(Learning.AreaCheck(history, track, "Nope"));
    }

    [Fact]
    public void Lessons_skipped_in_an_area_check_are_covered_but_never_today_s_skill()
    {
        var open = Pick("a", DailySkillStatus.Open, Today);
        var known = Pick("b", DailySkillStatus.Known, Today);
        known.FromCheck = true;
        var history = new[] { open, known };

        Assert.Same(open, Learning.Current(history, Today));
        Assert.Contains("b", Learning.CoveredKeys(history));
        Assert.Null(Learning.PickForToday(history, [], Track, Today));
        Assert.Equal(2, Learning.LeftInTrack(history, Track));
    }

    [Fact]
    public void Missing_track_cards_are_offered_only_for_learned_lessons()
    {
        var a = new SkillLesson("a", "A", "T", "S", "Try", [new("Q1", "A1"), new("Q2", "A2")]);
        var b = new SkillLesson("b", "A", "T", "S", "Try", [new("Q3", "A3")]);
        var history = new[] { Pick("a", DailySkillStatus.Learned, Today), Pick("b", DailySkillStatus.Known, Today) };
        var cards = new[] { new StudyCard { Deck = "embedded", Front = " q1 " }, new StudyCard { Deck = "Rust", Front = "Q2" } };

        var missing = Learning.MissingTrackCards(history, cards, [a, b]);
        Assert.Equal(["Q2"], missing.Select(c => c.Front));
        Assert.Equal(["a"], Learning.LearnedKeys(history));
    }
}
