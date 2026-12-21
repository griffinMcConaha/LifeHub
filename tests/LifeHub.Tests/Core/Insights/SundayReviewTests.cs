using LifeHub.Core.Insights;
using LifeHub.Core.LifeOs;
using LifeHub.Core.MediaVault;

namespace LifeHub.Tests.Core.Insights;

public sealed class SundayReviewTests
{
    // Monday Dec 14 to Sunday Dec 20, 2026, read on the Sunday evening.
    private static readonly DateOnly Monday = new(2026, 12, 14);
    private static readonly DateOnly Sunday = new(2026, 12, 20);

    private static SundayInputs Inputs(
        DateOnly? today = null,
        IReadOnlyList<CheckIn>? checkIns = null,
        IReadOnlyList<Habit>? habits = null,
        IReadOnlyList<LifeTask>? tasks = null,
        IReadOnlyList<DailySkill>? skills = null,
        IReadOnlyList<LearningSession>? sessions = null,
        int cards = 0,
        IReadOnlyList<WeekAdd>? adds = null,
        int plays = 0,
        int wins = 0,
        WeekPlan? ahead = null,
        IReadOnlyList<WeekBill>? bills = null,
        WeeklyReview? guided = null,
        int target = 3) =>
        new(Monday, today ?? Sunday, TimeZoneInfo.Utc, checkIns ?? [], habits ?? [], tasks ?? [], skills ?? [], sessions ?? [], cards,
            adds ?? [], plays, wins, ahead, bills, guided, target);

    private static CheckIn Night(DateOnly day, decimal? sleep, int? moving = null) => new() { Date = day, SleepHours = sleep, MovementMinutes = moving };

    private static LifeTask Done(string title, DateOnly day) =>
        new() { Title = title, State = TaskState.Done, CompletedAt = day.ToDateTime(new TimeOnly(15, 0), DateTimeKind.Utc) };

    [Fact]
    public void An_empty_week_says_so_and_still_shows_its_seven_days()
    {
        var r = SundayReviews.Build(Inputs());
        Assert.True(r.IsEmpty);
        Assert.False(r.SoFar);
        Assert.Equal("Nothing was logged that week.", r.Headline);
        Assert.Equal(7, r.Days.Count);
        Assert.Equal(SundayReviews.TrendWeeks, r.Trend.Count);
        Assert.Equal(5, r.Tiles.Count);
        Assert.Equal("No nights logged", r.Tiles[0].Value);
    }

    [Fact]
    public void The_review_opens_on_the_week_ending_today_on_a_sunday_and_the_last_full_week_midweek()
    {
        Assert.Equal(Monday, SundayReviews.DefaultWeek(Sunday));
        Assert.Equal(Monday, SundayReviews.DefaultWeek(new DateOnly(2026, 12, 19)));   // Saturday
        Assert.Equal(Monday, SundayReviews.DefaultWeek(new DateOnly(2026, 12, 22)));   // the Tuesday after
        Assert.Equal("Dec 14 to 20", SundayReviews.Span(Monday));
        Assert.Equal("Dec 28 to Jan 3", SundayReviews.Span(new DateOnly(2026, 12, 28)));
    }

    [Fact]
    public void Sleep_averages_the_week_and_compares_it_with_the_week_before()
    {
        var nights = new List<CheckIn>
        {
            Night(Monday, 7m), Night(Monday.AddDays(1), 6m), Night(Monday.AddDays(2), 8m), Night(Monday.AddDays(3), 7.5m),
            // The week before: 6.5 on average.
            Night(Monday.AddDays(-7), 6.5m), Night(Monday.AddDays(-6), 6.5m), Night(Monday.AddDays(-5), 6.5m),
        };
        var r = SundayReviews.Build(Inputs(checkIns: nights));

        Assert.Equal("7.1 h a night", r.Tiles[0].Value);
        Assert.Equal("4 nights logged, up 0.6 h on the week before.", r.Tiles[0].Detail);
        Assert.Equal("You slept 7.1 h a night on average over 4 nights logged. Shortest Tue (6 h), longest Wed (8 h).",
            r.Sections.Single(s => s.Module == "Sleep and exercise").Lines[0]);
        Assert.Equal(7.1m, r.Trend[^1].Sleep);
        Assert.Equal(6.5m, r.Trend[^2].Sleep);
        Assert.Null(r.Trend[0].Sleep);
        Assert.Equal(Monday.AddDays(-21), r.Trend[0].WeekOf);   // oldest first
    }

    [Fact]
    public void A_day_is_active_from_minutes_moving_an_exercise_habit_or_an_exercise_task()
    {
        var gym = new Habit { Name = "Gym", Logs = [new HabitLog { Date = Monday.AddDays(2) }] };
        var reading = new Habit { Name = "Read", Logs = [new HabitLog { Date = Monday.AddDays(3) }] };
        var r = SundayReviews.Build(Inputs(
            checkIns: [Night(Monday, 7m, moving: 45), Night(Monday.AddDays(1), 7m, moving: 10)],
            habits: [gym, reading],
            tasks: [Done("Go for a run", Monday.AddDays(5)), Done("Pay rent", Monday.AddDays(4))]));

        Assert.Equal([true, false, true, false, false, true, false], r.Days.Select(d => d.Active));
        Assert.Equal("3 of 3 days", r.Tiles[1].Value);
        Assert.StartsWith("55 minutes moving.", r.Tiles[1].Detail, StringComparison.Ordinal);
        Assert.Contains("You were active on Mon, Wed and Sat, 55 minutes moving in all.", r.Sections.Single(s => s.Module == "Sleep and exercise").Lines);
        Assert.Equal([("Gym", 1, 7), ("Read", 1, 7)], r.Habits.Select(h => (h.Name, h.Days, h.Target)));
    }

    [Fact]
    public void A_week_in_progress_leaves_the_days_ahead_out()
    {
        var thursday = Monday.AddDays(3);
        var r = SundayReviews.Build(Inputs(today: thursday, checkIns: [Night(Monday, 7m), Night(Monday.AddDays(5), 9m, moving: 60)]));

        Assert.True(r.SoFar);
        Assert.True(r.Days[5].Future);
        Assert.Null(r.Days[5].Sleep);
        Assert.False(r.Days[5].Active);
        Assert.Equal(1, r.Trend[^1].Nights);
        Assert.Equal("7 h of sleep a night.", r.Headline);
    }

    [Fact]
    public void Learning_counts_lessons_learned_that_week_and_study_time()
    {
        var skills = new[]
        {
            new DailySkill { Date = Monday, Title = "Queues", Status = DailySkillStatus.Learned },
            new DailySkill { Date = Monday.AddDays(1), Title = "Queues", Status = DailySkillStatus.Learned },   // the same lesson again
            new DailySkill { Date = Monday.AddDays(2), Title = "Event groups", Status = DailySkillStatus.Learned },
            new DailySkill { Date = Monday.AddDays(2), Title = "Volatile", Status = DailySkillStatus.Known, FromCheck = true },
            new DailySkill { Date = Monday.AddDays(3), Title = "Timers", Status = DailySkillStatus.Skipped },
            new DailySkill { Date = Monday.AddDays(-2), Title = "Last week", Status = DailySkillStatus.Learned },
        };
        var sessions = new[]
        {
            new LearningSession { Date = Monday, Kind = LearningKind.Skill, Topic = "Queues", Minutes = 30 },
            new LearningSession { Date = Monday.AddDays(2), Kind = LearningKind.Quiz, Topic = "FreeRTOS", Minutes = 10, Right = 7, Total = 9 },
            new LearningSession { Date = Monday.AddDays(2), Kind = LearningKind.Skill, Topic = "Event groups", Minutes = 30 },
        };
        var r = SundayReviews.Build(Inputs(skills: skills, sessions: sessions, cards: 10));

        Assert.Equal("2 lessons", r.Tiles[2].Value);
        Assert.Equal("70 minutes of study on 2 days.", r.Tiles[2].Detail);
        Assert.Equal(
        [
            "You learned Queues and Event groups.",
            "You studied for 70 minutes on 2 days.",
            "Card rounds and quizzes: 7 of 9 right.",
            "10 new Study cards.",
        ], r.Sections.Single(s => s.Module == "Learned").Lines);
    }

    [Fact]
    public void New_adds_are_listed_with_their_format_and_counted_by_kind()
    {
        var at = Monday.ToDateTime(new TimeOnly(20, 0), DateTimeKind.Utc);
        var adds = new[]
        {
            new WeekAdd(at, "Night Shift", "Mira Okafor", MediaType.Music, ReleaseFormat.Vinyl),
            new WeekAdd(at.AddDays(1), "Tidewater", "Ada Brightwater Quartet", MediaType.Music, ReleaseFormat.CD),
            new WeekAdd(at.AddDays(2), "Starfall Tactics", "", MediaType.Game, ReleaseFormat.Cartridge),
            new WeekAdd(at.AddDays(-3), "Last week", "Someone", MediaType.Music, ReleaseFormat.Vinyl),
        };
        var r = SundayReviews.Build(Inputs(adds: adds, plays: 6));

        Assert.Equal("3 added", r.Tiles[3].Value);
        Assert.Equal("2 records and 1 game.", r.Tiles[3].Detail);
        Assert.Equal(
        [
            "New this week: Night Shift by Mira Okafor (vinyl), Tidewater by Ada Brightwater Quartet (CD) and Starfall Tactics (game).",
            "You logged 6 plays.",
        ], r.Sections.Single(s => s.Module == "Collection").Lines);
    }

    [Fact]
    public void The_headline_reads_the_whole_week_in_one_line()
    {
        var r = SundayReviews.Build(Inputs(
            checkIns: [Night(Monday, 7m, moving: 30), Night(Monday.AddDays(1), 8m)],
            skills: [new DailySkill { Date = Monday, Title = "Queues", Status = DailySkillStatus.Learned }],
            adds: [new WeekAdd(Monday.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), "A", "B", MediaType.Music, ReleaseFormat.Vinyl)],
            tasks: [Done("Pay rent", Monday)]));

        Assert.False(r.IsEmpty);
        Assert.Equal("7.5 h of sleep a night, 1 active day, 1 lesson learned, 1 new in the collection and 1 task done.", r.Headline);
    }

    [Fact]
    public void The_week_ahead_shows_one_off_blocks_exercise_and_tasks_and_counts_the_rest_of_the_routine()
    {
        var next = Monday.AddDays(7);
        var routine = new[]
        {
            new RoutineBlock { Id = 1, Title = "Gym", Days = RoutineDays.Monday | RoutineDays.Thursday, Start = new(18, 0), End = new(19, 0) },
            new RoutineBlock { Id = 2, Title = "Wind down", Days = RoutineDays.Every, Start = new(22, 0), End = new(22, 30) },
        };
        var tasks = new[]
        {
            new LifeTask { Id = 1, Title = "Call the dentist", State = TaskState.Next, PlannedFor = next },
            new LifeTask { Id = 2, Title = "File the expense", State = TaskState.Next, DueDate = next.AddDays(2) },
            new LifeTask { Id = 3, Title = "Someday idea", State = TaskState.Next },
        };
        var plan = LifeOsViews.Week(tasks, [], routine, next, Sunday, TimeZoneInfo.Utc, Sunday.ToDateTime(new TimeOnly(18, 0), DateTimeKind.Utc));
        var r = SundayReviews.Build(Inputs(ahead: plan, bills: [new WeekBill("Rent", next.AddDays(3))],
            guided: new WeeklyReview { WeekOf = Monday, Priority1 = "Ship the review", Priority2 = "Gym three times" }));

        Assert.Equal(7, r.Ahead.Count);
        Assert.Equal(["6:00 PM Gym", "Call the dentist"], r.Ahead[0].Items);
        Assert.Equal(1, r.Ahead[0].More);   // the wind-down
        Assert.Equal(["File the expense (due)"], r.Ahead[2].Items);
        Assert.Equal(["Bills due: Rent (Thu).", "1 open task has no day yet."], r.AheadNotes);
        Assert.Equal(["Ship the review", "Gym three times"], r.TopThree);
        Assert.True(r.GuidedDone);
    }

    [Fact]
    public void A_skipped_guided_review_has_no_top_three()
    {
        var r = SundayReviews.Build(Inputs(guided: new WeeklyReview { WeekOf = Monday, Skipped = true, Priority1 = "x" }));
        Assert.Empty(r.TopThree);
        Assert.True(r.GuidedDone);
    }
}
