using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.LifeOs;

/// <summary>Suggestions on the Week page (decision 066).</summary>
public class WeekSuggestionsTests
{
    private static readonly DateOnly Monday = new(2026, 12, 14);
    private static readonly DateOnly Wednesday = new(2026, 12, 16);
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.Utc;
    private static readonly HashSet<string> None = [];

    private static int _id;

    private static RoutineBlock R(string title, RoutineDays days, int startHour, int startMinute, int minutes) =>
        new() { Id = ++_id, Title = title, Days = days, Start = new TimeOnly(startHour, startMinute), End = new TimeOnly(startHour, startMinute).AddMinutes(minutes) };

    private static ScheduleBlock B(string title, DateOnly day, int hour, int minutes = 60) =>
        new() { Id = ++_id, Title = title, StartUtc = day.ToDateTime(new TimeOnly(hour, 0)), EndUtc = day.ToDateTime(new TimeOnly(hour, 0)).AddMinutes(minutes) };

    private static (WeekPlan Plan, List<RoutineBlock> Routine) Week(IEnumerable<RoutineBlock>? routine = null, IEnumerable<ScheduleBlock>? blocks = null,
        IEnumerable<LifeTask>? tasks = null, DateOnly? today = null)
    {
        var r = routine?.ToList() ?? [];
        var t = today ?? Monday;
        var plan = LifeOsViews.Week(tasks ?? [], blocks ?? [], r, Monday, t, Zone, t.ToDateTime(new TimeOnly(8, 0)));
        return (plan, r);
    }

    private static IReadOnlyList<Suggestion> Suggest((WeekPlan Plan, List<RoutineBlock> Routine) w, SuggestionPrefs? prefs = null,
        IReadOnlySet<string>? handled = null, DateOnly? today = null, TimeOnly? now = null, int capacity = 360) =>
        WeekSuggestions.For(w.Plan, w.Routine, prefs ?? new SuggestionPrefs(), capacity, today ?? Monday, now ?? new TimeOnly(8, 0), handled ?? None);

    private static readonly RoutineBlock[] Settled =
    [
        R("Gym", RoutineDays.Monday | RoutineDays.Wednesday | RoutineDays.Friday, 16, 0, 60),
        R("Read before bed", RoutineDays.Every, 22, 15, 30),
    ];

    [Fact]
    public void A_routine_with_no_exercise_gets_one_weekly_exercise_suggestion_spread_over_the_week()
    {
        var list = Suggest(Week([R("Read before bed", RoutineDays.Every, 22, 15, 30)]));
        var exercise = Assert.Single(list, s => s.Kind == SuggestionKind.Exercise);
        Assert.True(exercise.Weekly);
        Assert.Equal(RoutineDays.Monday | RoutineDays.Thursday | RoutineDays.Saturday, exercise.Days);
        Assert.Equal(new TimeOnly(17, 30), exercise.Start);
        Assert.Equal(new TimeOnly(18, 30), exercise.End);
        Assert.Equal("routine:exercise", exercise.Key);
    }

    [Fact]
    public void Weekly_exercise_skips_days_the_routine_already_fills_at_that_time()
    {
        var list = Suggest(Week([R("Book club", RoutineDays.Monday, 17, 0, 120), R("Read", RoutineDays.Every, 22, 0, 30)]));
        var exercise = Assert.Single(list, s => s.Kind == SuggestionKind.Exercise);
        Assert.Equal(RoutineDays.Thursday | RoutineDays.Saturday | RoutineDays.Tuesday, exercise.Days);
    }

    [Fact]
    public void A_routine_that_meets_the_exercise_target_gets_no_exercise_suggestion()
    {
        Assert.DoesNotContain(Suggest(Week(Settled)), s => s.Kind == SuggestionKind.Exercise);
    }

    [Fact]
    public void Short_of_the_target_it_suggests_one_off_sessions_at_the_usual_time_away_from_exercise_days()
    {
        var routine = new[] { R("Gym", RoutineDays.Monday, 16, 0, 90), R("Read", RoutineDays.Every, 22, 0, 30) };
        var list = Suggest(Week(routine), new SuggestionPrefs { ExerciseDays = 3 });
        var sessions = list.Where(s => s.Kind == SuggestionKind.Exercise).ToList();
        Assert.Equal(2, sessions.Count);
        Assert.All(sessions, s =>
        {
            Assert.False(s.Weekly);
            Assert.Equal("Gym", s.Title);
            Assert.Equal(new TimeOnly(16, 0), s.Start);
            Assert.Equal(new TimeOnly(17, 30), s.End);
        });
        // Not Tuesday, which sits next to Monday's gym.
        Assert.Equal([Monday.AddDays(2), Monday.AddDays(4)], sessions.Select(s => s.Date!.Value));
        Assert.Equal("You're at 1 of 3 exercise days this week.", sessions[0].Reason);
    }

    [Fact]
    public void One_off_exercise_moves_off_a_busy_hour()
    {
        var routine = new[] { R("Run", RoutineDays.Monday, 18, 0, 60), R("Read", RoutineDays.Every, 22, 0, 30) };
        var blocks = new[] { B("Dentist", Monday.AddDays(2), 18), B("Dinner out", Monday.AddDays(4), 18, 90) };
        var list = Suggest(Week(routine, blocks), new SuggestionPrefs { ExerciseDays = 3 });
        var wed = list.Single(s => s.Kind == SuggestionKind.Exercise && s.Date == Monday.AddDays(2));
        Assert.NotEqual(new TimeOnly(18, 0), wed.Start);
        Assert.DoesNotContain(list, s => s.Kind == SuggestionKind.Exercise && s.Date == Monday.AddDays(4) && s.Start == new TimeOnly(18, 0));
    }

    [Fact]
    public void Exercise_suggestions_can_be_turned_off()
    {
        Assert.Contains(Suggest(Week([])), s => s.Kind == SuggestionKind.Exercise);
        Assert.DoesNotContain(Suggest(Week([]), new SuggestionPrefs { ExerciseDays = 0 }), s => s.Kind == SuggestionKind.Exercise);
    }

    [Fact]
    public void A_routine_with_no_wind_down_gets_one_before_bedtime_on_free_nights()
    {
        var routine = new[] { R("Book club", RoutineDays.Thursday, 20, 15, 135), R("Gym", RoutineDays.Weekdays, 16, 0, 60) };
        var wind = Assert.Single(Suggest(Week(routine)), s => s.Kind == SuggestionKind.WindDown);
        Assert.True(wind.Weekly);
        Assert.Equal(new TimeOnly(22, 15), wind.Start);
        Assert.Equal(new TimeOnly(22, 45), wind.End);
        Assert.Equal(RoutineDays.Every & ~RoutineDays.Thursday, wind.Days);
        Assert.Contains("11:00 PM", wind.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Wind_down_follows_the_bedtime_and_stops_once_the_routine_has_one()
    {
        var wind = Suggest(Week([]), new SuggestionPrefs { Bedtime = new TimeOnly(22, 30) }).Single(s => s.Kind == SuggestionKind.WindDown);
        Assert.Equal(new TimeOnly(21, 45), wind.Start);
        Assert.DoesNotContain(Suggest(Week(Settled)), s => s.Kind == SuggestionKind.WindDown);
    }

    [Fact]
    public void Hobbies_go_on_the_two_quietest_free_evenings_and_differ_by_evening()
    {
        var blocks = new[] { B("Dinner with Sam", Monday, 19), B("Concert", Monday.AddDays(1), 19, 120) };
        var hobbies = Suggest(Week(Settled, blocks), new SuggestionPrefs { Hobbies = ["Guitar", "Sketching", "Cooking"] })
            .Where(s => s.Kind == SuggestionKind.Hobby).ToList();
        Assert.Equal(2, hobbies.Count);
        Assert.Equal([Monday.AddDays(2), Monday.AddDays(3)], hobbies.Select(h => h.Date!.Value));
        Assert.All(hobbies, h => Assert.Equal(new TimeOnly(18, 30), h.Start));
        Assert.NotEqual(hobbies[0].Title, hobbies[1].Title);
        Assert.All(hobbies, h => Assert.Contains(h.Title, new[] { "Guitar", "Sketching", "Cooking" }));
    }

    [Fact]
    public void A_hobby_takes_the_open_hour_between_evening_plans_and_never_the_last_hour_before_bed()
    {
        var routine = new[] { R("Dinner", RoutineDays.Every, 18, 30, 60), R("Walk", RoutineDays.Every, 20, 30, 30), R("Gym", RoutineDays.Weekdays, 7, 0, 60), R("Read", RoutineDays.Every, 22, 0, 30) };
        var hobbies = Suggest(Week(routine)).Where(s => s.Kind == SuggestionKind.Hobby).ToList();
        Assert.Equal(2, hobbies.Count);
        Assert.All(hobbies, h => Assert.Equal(new TimeOnly(19, 30), h.Start));
        Assert.All(hobbies, h => Assert.True(h.End <= new TimeOnly(22, 0)));

        // With 7:30 taken too and a 10 PM bedtime, no free hour ends by 9 PM, so no evening gets a hobby.
        var full = new[] { R("Dinner", RoutineDays.Every, 18, 30, 60), R("Show", RoutineDays.Every, 19, 30, 60), R("Gym", RoutineDays.Weekdays, 7, 0, 60), R("Read", RoutineDays.Every, 21, 15, 15) };
        var late = Suggest(Week(full), new SuggestionPrefs { Bedtime = new TimeOnly(22, 0) }).Where(s => s.Kind == SuggestionKind.Hobby).ToList();
        Assert.Empty(late);
    }

    [Fact]
    public void An_empty_hobby_list_means_no_hobby_suggestions()
    {
        Assert.DoesNotContain(Suggest(Week(Settled), new SuggestionPrefs { Hobbies = [] }), s => s.Kind == SuggestionKind.Hobby);
    }

    [Fact]
    public void Tasks_with_no_day_are_offered_the_lightest_day_after_today_within_capacity()
    {
        var tasks = new List<LifeTask>
        {
            new() { Id = 901, Title = "Busy Tuesday", PlannedFor = Monday.AddDays(1), EstimateMinutes = 300, State = TaskState.Next },
            new() { Id = 902, Title = "Wednesday", PlannedFor = Monday.AddDays(2), EstimateMinutes = 60, State = TaskState.Next },
            new() { Id = 903, Title = "Thursday", PlannedFor = Monday.AddDays(3), EstimateMinutes = 60, State = TaskState.Next },
            new() { Id = 904, Title = "Friday", PlannedFor = Monday.AddDays(4), EstimateMinutes = 60, State = TaskState.Next },
            new() { Id = 905, Title = "Saturday", PlannedFor = Monday.AddDays(5), EstimateMinutes = 30, State = TaskState.Next },
            new() { Id = 906, Title = "Sunday", PlannedFor = Monday.AddDays(6), EstimateMinutes = 30, State = TaskState.Next },
            new() { Id = 1, Title = "Renew passport", EstimateMinutes = 45, State = TaskState.Next, Priority = TaskPriority.High },
            new() { Id = 2, Title = "Sort the closet", EstimateMinutes = 90, State = TaskState.Next },
            new() { Id = 3, Title = "Someday thing", State = TaskState.Someday },
        };
        var list = Suggest(Week(Settled, tasks: tasks)).Where(s => s.Kind == SuggestionKind.Task).ToList();
        Assert.Equal(["Renew passport", "Sort the closet"], list.Select(s => s.Title));
        Assert.Equal(Monday.AddDays(5), list[0].Date);
        Assert.Equal(1, list[0].TaskId);
        Assert.Equal("Saturday has the most room, with 30 min planned.", list[0].Reason);
        // Saturday now holds 75 minutes, so the closet goes to Sunday.
        Assert.Equal(Monday.AddDays(6), list[1].Date);
    }

    [Fact]
    public void A_task_that_would_go_over_capacity_everywhere_is_not_suggested()
    {
        var tasks = new List<LifeTask> { new() { Id = 7, Title = "Big job", EstimateMinutes = 600, State = TaskState.Next } };
        Assert.DoesNotContain(Suggest(Week(Settled, tasks: tasks), capacity: 360), s => s.Kind == SuggestionKind.Task);
    }

    [Fact]
    public void Nothing_is_suggested_for_a_past_week_or_when_turned_off()
    {
        var w = Week([]);
        Assert.Empty(Suggest(w, today: Monday.AddDays(7)));
        Assert.Empty(Suggest(w, new SuggestionPrefs { Enabled = false }));
    }

    [Fact]
    public void Today_only_gets_slots_that_have_not_started()
    {
        var w = Week([R("Read", RoutineDays.Every, 22, 0, 30)], today: Wednesday);
        var hobbies = Suggest(w, today: Wednesday, now: new TimeOnly(19, 10)).Where(s => s.Kind == SuggestionKind.Hobby).ToList();
        var today = hobbies.SingleOrDefault(h => h.Date == Wednesday);
        if (today is not null) Assert.True(today.Start > new TimeOnly(19, 10));
        Assert.All(hobbies, h => Assert.True(h.Date >= Wednesday));
    }

    [Fact]
    public void Dismissed_or_added_suggestions_do_not_come_back_or_get_replaced()
    {
        var w = Week(Settled);
        var first = Suggest(w);
        var hobbies = first.Where(s => s.Kind == SuggestionKind.Hobby).ToList();
        Assert.Equal(2, hobbies.Count);

        var handled = new HashSet<string> { hobbies[0].Key };
        var after = Suggest(w, handled: handled).Where(s => s.Kind == SuggestionKind.Hobby).ToList();
        Assert.Equal([hobbies[1].Key], after.Select(s => s.Key));

        var weekly = Suggest(Week([]));
        Assert.Contains(weekly, s => s.Key == "routine:winddown");
        Assert.DoesNotContain(Suggest(Week([]), handled: new HashSet<string> { "routine:winddown" }), s => s.Key == "routine:winddown");
    }

    [Fact]
    public void The_same_week_gives_the_same_suggestions()
    {
        var w = Week(Settled);
        Assert.Equal(Suggest(w).Select(s => s.Key), Suggest(w).Select(s => s.Key));
        Assert.All(Suggest(w).Where(s => !s.Weekly), s => Assert.StartsWith("2026-12-14:", s.Key, StringComparison.Ordinal));
    }

    [Fact]
    public void Preferences_are_tidied_and_kept_in_range()
    {
        var p = new SuggestionPrefs
        {
            ExerciseDays = 12,
            Bedtime = new TimeOnly(1, 0),
            Hobbies = ["  Guitar ", "guitar", "", new string('x', 90)],
        }.Normalised();
        Assert.Equal(7, p.ExerciseDays);
        Assert.Equal(new TimeOnly(23, 30), p.Bedtime);
        Assert.Equal(2, p.Hobbies.Count);
        Assert.Equal("Guitar", p.Hobbies[0]);
        Assert.Equal(SuggestionPrefs.MaxHobbyLength, p.Hobbies[1].Length);
        Assert.Equal(new TimeOnly(20, 0), new SuggestionPrefs { Bedtime = new TimeOnly(18, 0) }.Normalised().Bedtime);
    }

    [Theory]
    [InlineData("Gym", true)]
    [InlineData("Morning run", true)]
    [InlineData("Yoga class", true)]
    [InlineData("Read before bed", false)]
    [InlineData("Runway review", false)]
    public void Exercise_is_recognised_by_its_name(string title, bool exercise) =>
        Assert.Equal(exercise, WeekSuggestions.LooksLikeExercise(title));
}
