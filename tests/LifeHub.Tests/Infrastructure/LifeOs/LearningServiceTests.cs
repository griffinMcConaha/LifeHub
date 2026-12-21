using System.Net;
using System.Text;
using System.Text.Json;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Insights.Ask;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.LifeOs;

public sealed class LearningServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 16, 15, 0, 0, DateTimeKind.Utc));
    private readonly LearningService _learn;

    private static readonly IReadOnlyList<SkillLesson> ShortTrack =
    [
        new("one", "Area A", "Lesson one", "S1", "T1", [new("Front one", "Back one"), new("Front one b", "Back one b")]),
        new("two", "Area A", "Lesson two", "S2", "T2", [new("Front two", "Back two")]),
        new("three", "Area B", "Lesson three", "S3", "T3", [new("Front three", "Back three")]),
    ];

    public LearningServiceTests() => _learn = new LearningService(_db, _clock) { Track = ShortTrack };

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Today_picks_one_skill_and_keeps_it_for_the_day()
    {
        var first = await _learn.TodayAsync();
        var again = await _learn.TodayAsync();

        Assert.Equal("one", first.Current!.SkillKey);
        Assert.Equal(first.Current.Id, again.Current!.Id);
        Assert.Same(ShortTrack[0], first.Lesson);
        Assert.Equal(3, first.LeftInTrack);
        Assert.False(first.Done);
        Assert.Single(await _learn.HistoryAsync());
    }

    [Fact]
    public async Task Learning_a_skill_logs_the_time_and_adds_its_cards_once()
    {
        var today = await _learn.TodayAsync();
        var added = await _learn.LearnedAsync(today.Current!.Id, 25, "  read the datasheet  ");
        Assert.Equal(2, added);
        Assert.Equal(0, await _learn.LearnedAsync(today.Current.Id, 25, null));

        var session = Assert.Single(await _learn.SessionsAsync());
        Assert.Equal((LearningKind.Skill, "Lesson one", "Area A", 25, "read the datasheet"), (session.Kind, session.Topic, session.Area, session.Minutes, session.Note));

        await using var db = _db.CreateDbContext();
        var cards = db.StudyCards.OrderBy(c => c.Id).ToList();
        Assert.Equal(["Front one", "Front one b"], cards.Select(c => c.Front));
        Assert.All(cards, c => Assert.Equal((Learning.TrackDeck, 1, _learn.Today.AddDays(1)), (c.Deck, c.Box, c.DueOn)));

        var after = await _learn.TodayAsync();
        Assert.True(after.Done);
        Assert.Equal(2, after.LeftInTrack);
    }

    [Fact]
    public async Task Known_counts_as_covered_without_time_or_cards()
    {
        var today = await _learn.TodayAsync();
        await _learn.KnownAsync(today.Current!.Id);

        Assert.Empty(await _learn.SessionsAsync());
        var after = await _learn.TodayAsync();
        Assert.Equal(DailySkillStatus.Known, after.Current!.Status);
        Assert.Equal(2, after.LeftInTrack);
        Assert.Equal(0, (await _learn.ProgressAsync()).SkillsLearned);
    }

    [Fact]
    public async Task Not_today_moves_on_and_the_skipped_skill_comes_back_on_a_later_day()
    {
        var today = await _learn.TodayAsync();
        var next = await _learn.SkipAsync(today.Current!.Id);
        Assert.Equal("two", next.Current!.SkillKey);

        await _learn.LearnedAsync(next.Current.Id, null, null);
        var more = await _learn.AnotherAsync();
        Assert.Equal("three", more.Current!.SkillKey);
        await _learn.LearnedAsync(more.Current.Id, null, null);

        var none = await _learn.AnotherAsync();
        Assert.Equal("three", none.Current!.SkillKey); // nothing left today, so it stays on the last one

        _clock.Now = _clock.Now.AddDays(1);
        var tomorrow = await _learn.TodayAsync();
        Assert.Equal("one", tomorrow.Current!.SkillKey);
        Assert.Equal(_learn.Today, tomorrow.Current.Date);
    }

    [Fact]
    public async Task Another_waits_until_the_days_skill_is_answered()
    {
        var today = await _learn.TodayAsync();
        var same = await _learn.AnotherAsync();
        Assert.Equal(today.Current!.Id, same.Current!.Id);
        Assert.Single(await _learn.HistoryAsync());
    }

    [Fact]
    public async Task An_open_skill_carries_over_to_the_next_day()
    {
        var today = await _learn.TodayAsync();
        _clock.Now = _clock.Now.AddDays(1);
        var tomorrow = await _learn.TodayAsync();
        Assert.Equal("one", tomorrow.Current!.SkillKey);
        Assert.NotEqual(today.Current!.Id, tomorrow.Current.Id);
        Assert.Equal(_learn.Today, tomorrow.Current.Date);
    }

    [Fact]
    public async Task Your_own_topics_come_before_the_track_and_archived_ones_drop_out()
    {
        var rust = await _learn.AddTopicAsync("  Rust on a microcontroller ", "Languages", "Start with embassy");
        _clock.Now = _clock.Now.AddMinutes(1);
        var zephyr = await _learn.AddTopicAsync("Zephyr", null, " ");
        Assert.Null(zephyr.Notes);

        var today = await _learn.TodayAsync();
        Assert.Equal(rust.Id, today.Current!.TopicId);
        Assert.Equal("Rust on a microcontroller", today.Topic!.Title);
        Assert.Null(today.Lesson);

        Assert.Equal(0, await _learn.LearnedAsync(today.Current.Id, 30, null)); // no built-in cards for your own topics
        await _learn.ArchiveTopicAsync(zephyr.Id);
        Assert.Equal([rust.Id], (await _learn.TopicsAsync()).Select(t => t.Id));

        var next = await _learn.AnotherAsync();
        Assert.Equal("one", next.Current!.SkillKey);
    }

    [Fact]
    public async Task The_log_takes_quizzes_and_other_learning_and_feeds_progress()
    {
        await _learn.LogAsync(LearningKind.Quiz, "Embedded", null, 12, null, right: 7, total: 10);
        var old = await _learn.LogAsync(LearningKind.Other, "Read a chapter", "Books", 40, "DMA", date: _learn.Today.AddDays(-40));
        await _learn.LogAsync(LearningKind.Other, "Too long", null, 5000, null);

        var log = await _learn.SessionsAsync();
        Assert.Equal(3, log.Count);
        Assert.Equal(600, log.Single(s => s.Topic == "Too long").Minutes);
        var quiz = log.Single(s => s.Kind == LearningKind.Quiz);
        Assert.Equal((7, 10), (quiz.Right, quiz.Total));

        var progress = await _learn.ProgressAsync();
        Assert.Equal(1, progress.DaysLearnedLast30);
        Assert.Equal(612, progress.MinutesThisWeek);
        Assert.Equal(612, progress.MinutesLast30);

        await _learn.DeleteSessionAsync(old.Id);
        Assert.Equal(2, (await _learn.SessionsAsync()).Count);
    }

    [Fact]
    public async Task A_quiz_miss_brings_a_card_back_tomorrow()
    {
        await _learn.AddCardsAsync("Embedded", [new("What does volatile do?", "Stops the compiler caching a value")]);
        await using (var db = _db.CreateDbContext())
        {
            var c = db.StudyCards.Single();
            c.Box = 4;
            c.DueOn = _learn.Today.AddDays(9);
            await db.SaveChangesAsync();
        }
        var kept = await _learn.QuizAnswerAsync(1, gotIt: true);
        Assert.Equal((4, _learn.Today.AddDays(9)), (kept.Box, kept.DueOn));
        var missed = await _learn.QuizAnswerAsync(1, gotIt: false);
        Assert.Equal((1, _learn.Today.AddDays(1), 1, 2), (missed.Box, missed.DueOn, missed.Lapses, missed.Reviews));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _learn.QuizAnswerAsync(99, true));
    }

    [Fact]
    public async Task Kept_cards_join_the_deck_without_repeats_or_blanks()
    {
        var added = await _learn.AddCardsAsync(" Rust ", [new("What is a borrow?", "A reference"), new("what  is a BORROW?", "dup"), new(" ", "blank"), new("Ownership?", "One owner")]);
        Assert.Equal(2, added);
        Assert.Equal(0, await _learn.AddCardsAsync("rust", [new("Ownership?", "again")]));

        await using var db = _db.CreateDbContext();
        Assert.All(db.StudyCards, c => Assert.Equal(("Rust", _learn.Today), (c.Deck, c.DueOn)));
    }

    [Fact]
    public async Task Opening_the_lesson_is_remembered_and_the_explanation_is_kept()
    {
        var today = await _learn.TodayAsync();
        Assert.Null(today.Current!.ReadAt);

        await _learn.ReadAsync(today.Current.Id);
        var read = (await _learn.TodayAsync()).Current!.ReadAt;
        Assert.Equal(_clock.Now, read);
        _clock.Now = _clock.Now.AddMinutes(5);
        await _learn.ReadAsync(today.Current.Id);
        Assert.Equal(read, (await _learn.TodayAsync()).Current!.ReadAt); // the first time counts
        await Assert.ThrowsAsync<InvalidOperationException>(() => _learn.ReadAsync(99));

        await _learn.LearnedAsync(today.Current.Id, 20, "  It keeps every read, so the loop sees the flag.  ");
        var learned = (await _learn.TodayAsync()).Current!;
        Assert.Equal("It keeps every read, so the loop sees the flag.", learned.Explanation);
        Assert.Equal("It keeps every read, so the loop sees the flag.", Assert.Single(await _learn.SessionsAsync()).Note);
    }

    [Fact]
    public async Task Lessons_you_knew_in_an_area_check_drop_out_and_today_moves_on()
    {
        var today = await _learn.TodayAsync();
        Assert.Equal("one", today.Current!.SkillKey);

        var check = await _learn.AreaCheckAsync("Area A");
        Assert.Equal(["one", "two"], check.Select(q => q.Lesson.Key));
        Assert.Equal("Front one", check[0].Question.Front);

        Assert.Equal(2, await _learn.MarkKnownAsync(["one", "two", "nope"]));
        var after = await _learn.TodayAsync();
        Assert.Equal("three", after.Current!.SkillKey);
        Assert.Equal(DailySkillStatus.Open, after.Current.Status);
        Assert.Equal(1, after.LeftInTrack);
        Assert.Empty(await _learn.AreaCheckAsync("Area A"));
        Assert.Empty(await _learn.SessionsAsync());

        // The checked lesson shows in history as the day's known pick; the other isn't a pick at all.
        var history = await _learn.HistoryAsync();
        Assert.Equal(["three", "one"], history.Select(d => d.SkillKey));
        Assert.Equal(0, await _learn.MarkKnownAsync(["one"]));
    }

    [Fact]
    public async Task An_area_check_leaves_today_alone_when_its_skill_is_not_among_them()
    {
        var today = await _learn.TodayAsync();
        Assert.Equal(1, await _learn.MarkKnownAsync(["three"]));
        var after = await _learn.TodayAsync();
        Assert.Equal(today.Current!.Id, after.Current!.Id);
        Assert.Equal(DailySkillStatus.Open, after.Current.Status);
        Assert.Equal(2, after.LeftInTrack);
    }

    [Fact]
    public async Task Cards_added_to_a_lesson_after_you_learned_it_are_offered_once()
    {
        var today = await _learn.TodayAsync();
        await _learn.LearnedAsync(today.Current!.Id, null, null);
        Assert.Empty(await _learn.MissingTrackCardsAsync());

        var grown = new LearningService(_db, _clock)
        {
            Track = [new("one", "Area A", "Lesson one", "S1", "T1", [new("Front one", "Back one"), new("Front one b", "Back one b"), new("Why one?", "Because")]), ShortTrack[1], ShortTrack[2]],
        };
        Assert.Equal(["Why one?"], (await grown.MissingTrackCardsAsync()).Select(c => c.Front));
        Assert.Equal(1, await grown.AddMissingTrackCardsAsync());
        Assert.Equal(0, await grown.AddMissingTrackCardsAsync());

        await using var db = _db.CreateDbContext();
        var added = db.StudyCards.Single(c => c.Front == "Why one?");
        Assert.Equal((Learning.TrackDeck, 1, _learn.Today.AddDays(1)), (added.Deck, added.Box, added.DueOn));
    }

    [Fact]
    public async Task The_export_holds_topics_daily_skills_and_the_log()
    {
        await _learn.AddTopicAsync("Rust", null, null);
        var today = await _learn.TodayAsync();
        await _learn.LearnedAsync(today.Current!.Id, 20, "My own words about lesson one.");
        await _learn.MarkKnownAsync(["two"]);

        var life = new LifeOsService(_db, new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock), _clock);
        var data = await life.ExportAsync();
        Assert.Single(data.LearningTopics);
        Assert.Equal(2, data.DailySkills.Count);
        Assert.Single(data.LearningSessions);

        var json = LifeOsExport.Json(data, _clock.Now);
        Assert.Contains("\"explanation\": \"My own words about lesson one.\"", json);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(json, "\"fromCheck\": true"));
        Assert.Contains("\"learningTopics\"", json);
        Assert.Contains("\"dailySkills\"", json);
        Assert.Contains("\"learningLog\"", json);
    }
}

public sealed class CardDrafterTests
{
    [Fact]
    public void Model_replies_are_trimmed_deduped_and_capped()
    {
        var json = """
            {"cards":[
              {"front":"  Why use DMA? ","back":"Frees the CPU during transfers"},
              {"front":"why use dma?","back":"repeat"},
              {"front":"","back":"no front"},
              {"front":"No back"},
              {"front":3,"back":"not text"},
              {"front":"A","back":"1"},{"front":"B","back":"2"},{"front":"C","back":"3"},{"front":"D","back":"4"},{"front":"E","back":"5"},{"front":"F","back":"6"}
            ]}
            """;
        var cards = CardDrafter.Read(json);
        Assert.Equal(CardDrafter.MaxCards, cards.Count);
        Assert.Equal(new LessonCard("Why use DMA?", "Frees the CPU during transfers"), cards[0]);
        Assert.Equal(["Why use DMA?", "A", "B", "C", "D", "E"], cards.Select(c => c.Front));

        Assert.Empty(CardDrafter.Read(null));
        Assert.Empty(CardDrafter.Read("not json"));
        Assert.Empty(CardDrafter.Read("""{"other":[]}"""));
        Assert.Equal(300, Assert.Single(CardDrafter.Read($$"""{"cards":[{"front":"{{new string('x', 400)}}","back":"b"}]}""")).Front.Length);
    }

    [Fact]
    public async Task Without_a_model_it_says_so_and_sends_nothing()
    {
        var model = new Model();
        var drafter = Build(model, null);
        Assert.False(drafter.IsConfigured);
        var result = await drafter.DraftAsync("DMA", "Some notes");
        Assert.Empty(result.Cards);
        Assert.Equal("The local model isn't set up.", result.Problem);
        Assert.Empty(model.Bodies);
    }

    [Fact]
    public async Task Empty_notes_are_turned_away_before_asking_the_model()
    {
        var model = new Model();
        var result = await Build(model, "http://ollama:11434").DraftAsync("DMA", "   ");
        Assert.Equal("Add some notes to make cards from.", result.Problem);
        Assert.Empty(model.Bodies);
    }

    [Fact]
    public async Task The_model_gets_the_notes_with_a_schema_and_its_cards_come_back_as_drafts()
    {
        var model = new Model { Reply = """{"cards":[{"front":"What does DMA move?","back":"Data between memory and peripherals"}]}""" };
        var drafter = Build(model, "http://ollama:11434");
        var result = await drafter.DraftAsync(" DMA ", new string('n', CardDrafter.MaxSourceLength + 500));

        Assert.Null(result.Problem);
        Assert.Equal("What does DMA move?", Assert.Single(result.Cards).Front);
        Assert.Equal("http://ollama:11434/api/chat", Assert.Single(model.Uris).ToString());

        using var body = JsonDocument.Parse(Assert.Single(model.Bodies));
        Assert.Equal("test-model", body.RootElement.GetProperty("model").GetString());
        Assert.Equal(JsonValueKind.Object, body.RootElement.GetProperty("format").ValueKind);
        Assert.Equal(-1, body.RootElement.GetProperty("keep_alive").GetInt32());
        Assert.False(body.RootElement.GetProperty("think").GetBoolean());
        var user = body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!;
        Assert.StartsWith("Topic: DMA\n", user, StringComparison.Ordinal);
        Assert.Equal(CardDrafter.MaxSourceLength, user.Count(ch => ch == 'n'));
    }

    [Fact]
    public async Task A_failing_or_empty_model_reply_is_a_problem_not_cards()
    {
        var down = await Build(new Model { Status = HttpStatusCode.InternalServerError }, "http://ollama:11434").DraftAsync("DMA", "notes");
        Assert.Equal("The local model didn't answer. Try again in a minute.", down.Problem);

        var empty = await Build(new Model { Reply = """{"cards":[]}""" }, "http://ollama:11434").DraftAsync("DMA", "notes");
        Assert.Equal("The model didn't come back with any usable cards.", empty.Problem);
    }

    private static CardDrafter Build(Model model, string? url) =>
        new(new Factory(model), Options.Create(new AskOptions { OllamaUrl = url, Model = "test-model" }), NullLogger<CardDrafter>.Instance);

    internal sealed class Model : HttpMessageHandler
    {
        public string Reply { get; set; } = """{"cards":[]}""";
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public List<string> Bodies { get; } = [];
        public List<Uri> Uris { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Uris.Add(request.RequestUri!);
            Bodies.Add(await request.Content!.ReadAsStringAsync(ct));
            var json = JsonSerializer.Serialize(new { message = new { role = "assistant", content = Reply } });
            return new HttpResponseMessage(Status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    internal sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}

public sealed class ExplanationCheckerTests
{
    private static readonly SkillLesson Volatile = new("c-volatile", "C", "What volatile does", "volatile keeps every read and write.", "Try it",
        [new("What does volatile guarantee?", "Every access happens."), new("Is counter++ safe?", "No.")]);

    private const string Words = "It makes the compiler read the flag every time.";

    [Fact]
    public void Model_replies_are_trimmed_deduped_and_capped_per_list()
    {
        var feedback = ExplanationChecker.Read("""
            {"covered":[" every read is kept ","Every read is kept",""],
             "missing":["It isn't atomic.","Not a critical section.","Ordering.","Fourth"],
             "wrong":[3]}
            """);
        Assert.Equal(["every read is kept"], feedback.Covered);
        Assert.Equal(ExplanationChecker.MaxPoints, feedback.Missing.Count);
        Assert.Empty(feedback.Wrong);
        Assert.Null(feedback.Problem);

        Assert.Empty(ExplanationChecker.Read("not json").Missing);
        Assert.Empty(ExplanationChecker.Read(null).Covered);
    }

    [Fact]
    public async Task Without_a_model_or_with_too_little_written_nothing_is_sent()
    {
        var model = new CardDrafterTests.Model();
        var off = await Build(model, null).CheckAsync(Volatile, Words);
        Assert.Equal("The local model isn't set up.", off.Problem);

        var shortOne = await Build(model, "http://ollama:11434").CheckAsync(Volatile, "keeps reads");
        Assert.Equal("Write a sentence or two first.", shortOne.Problem);
        Assert.Empty(model.Bodies);
    }

    [Fact]
    public async Task The_model_gets_the_lesson_its_key_points_and_your_words()
    {
        var model = new CardDrafterTests.Model { Reply = """{"covered":["Every read is kept"],"missing":["It isn't atomic"],"wrong":[]}""" };
        var feedback = await Build(model, "http://ollama:11434").CheckAsync(Volatile, "  " + Words + "  ");

        Assert.Null(feedback.Problem);
        Assert.Equal(["It isn't atomic"], feedback.Missing);

        using var body = JsonDocument.Parse(Assert.Single(model.Bodies));
        Assert.False(body.RootElement.GetProperty("think").GetBoolean());
        Assert.Equal(JsonValueKind.Object, body.RootElement.GetProperty("format").ValueKind);
        var user = body.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!;
        Assert.StartsWith("Lesson: What volatile does\n", user, StringComparison.Ordinal);
        Assert.Contains("- Is counter++ safe? No.", user, StringComparison.Ordinal);
        Assert.EndsWith("Learner's explanation:\n" + Words, user, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failing_or_empty_reply_is_a_problem()
    {
        var down = await Build(new CardDrafterTests.Model { Status = HttpStatusCode.BadGateway }, "http://ollama:11434").CheckAsync(Volatile, Words);
        Assert.Equal("The local model didn't answer. Try again in a minute.", down.Problem);

        var empty = await Build(new CardDrafterTests.Model { Reply = """{"covered":[],"missing":[],"wrong":[]}""" }, "http://ollama:11434").CheckAsync(Volatile, Words);
        Assert.Equal("The model didn't come back with anything usable.", empty.Problem);
    }

    private static ExplanationChecker Build(HttpMessageHandler model, string? url) =>
        new(new CardDrafterTests.Factory(model), Options.Create(new AskOptions { OllamaUrl = url, Model = "test-model" }), NullLogger<ExplanationChecker>.Instance);
}

public sealed class LessonReviewServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 1, 15, 0, 0, DateTimeKind.Utc));
    private readonly LearningService _learn;

    private static readonly IReadOnlyList<SkillLesson> ShortTrack =
    [
        new("one", "Area A", "Lesson one", "S1", "T1", [new("Front one", "Back one"), new("Front one b", "Back one b")]),
        new("two", "Area A", "Lesson two", "S2", "T2", [new("Front two", "Back two")]),
    ];

    public LessonReviewServiceTests() => _learn = new LearningService(_db, _clock) { Track = ShortTrack, AllLessons = ShortTrack };

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_learned_lesson_comes_back_a_week_later_and_a_shaky_review_brings_its_cards_back()
    {
        var today = await _learn.TodayAsync();
        await _learn.LearnedAsync(today.Current!.Id, 20, "Lesson one is about the first thing.");
        Assert.Empty(await _learn.ReviewsDueAsync());

        _clock.Now = _clock.Now.AddDays(7);
        var due = Assert.Single(await _learn.ReviewsDueAsync());
        Assert.Equal(("one", "Lesson one is about the first thing."), (due.Lesson.Key, due.LastExplanation));

        await using (var db = _db.CreateDbContext())
        {
            foreach (var c in db.StudyCards) { c.Box = 4; c.DueOn = DateOnly.FromDateTime(_clock.Now).AddDays(20); }
            await db.SaveChangesAsync();
        }
        Assert.Equal(2, await _learn.ReviewedAsync("one", "It was about something.", good: false));
        Assert.Empty(await _learn.ReviewsDueAsync());

        await using (var db = _db.CreateDbContext())
        {
            Assert.All(db.StudyCards, c => Assert.Equal((1, _learn.Today.AddDays(1)), (c.Box, c.DueOn)));
            var review = db.LearningSessions.Single(s => s.Kind == LearningKind.Review);
            Assert.Equal(("one", "Lesson one", 0, LessonReviews.DefaultMinutes), (review.SkillKey, review.Topic, review.Right, review.Minutes));
        }

        _clock.Now = _clock.Now.AddDays(7);
        Assert.Equal("It was about something.", Assert.Single(await _learn.ReviewsDueAsync()).LastExplanation);
        Assert.Equal(0, await _learn.ReviewedAsync("one", "Better this time.", good: true));
        Assert.Empty(await _learn.ReviewsDueAsync());
    }

    [Fact]
    public async Task Reviewing_an_unknown_lesson_is_refused()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _learn.ReviewedAsync("nope", "x", true));
    }
}
