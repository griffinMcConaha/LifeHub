using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.LifeOs;

public sealed class StudySessionsTests
{
    // Monday 21 December 2026.
    private static readonly DateOnly Monday = new(2026, 12, 21);
    private static readonly TimeOnly Morning = new(8, 0);
    private static readonly HashSet<DateOnly> None = [];

    private static StudySessionPrefs On(RoutineDays days, int hour = 19, int minutes = 30) =>
        new() { Enabled = true, Days = days, Start = new TimeOnly(hour, 0), Minutes = minutes };

    [Fact]
    public void Off_places_nothing()
    {
        Assert.Empty(StudySessions.Plan(new StudySessionPrefs(), Monday, Morning, [], None));
        Assert.Empty(StudySessions.Plan(On(RoutineDays.None), Monday, Morning, [], None));
    }

    [Fact]
    public void Places_a_week_ahead_on_the_picked_days()
    {
        var plan = StudySessions.Plan(On(RoutineDays.Monday | RoutineDays.Wednesday | RoutineDays.Friday), Monday, Morning, [], None);

        Assert.Equal([Monday, Monday.AddDays(2), Monday.AddDays(4)], plan.Select(p => p.Date));
        Assert.All(plan, p => Assert.Equal((new TimeOnly(19, 0), new TimeOnly(19, 30)), (p.Start, p.End)));
        Assert.Equal("study:2026-12-21", plan[0].Key);
    }

    [Fact]
    public void A_week_out_includes_next_mondays_only_if_within_seven_days()
    {
        var plan = StudySessions.Plan(On(RoutineDays.Monday), Monday, Morning, [], None);
        Assert.Equal([Monday], plan.Select(p => p.Date));
    }

    [Fact]
    public void Today_gets_none_once_its_time_has_passed()
    {
        var plan = StudySessions.Plan(On(RoutineDays.Every), Monday, new TimeOnly(19, 0), [], None);
        Assert.DoesNotContain(plan, p => p.Date == Monday);
        Assert.Equal(6, plan.Count);
    }

    [Fact]
    public void A_day_that_already_had_one_gets_no_other()
    {
        var plan = StudySessions.Plan(On(RoutineDays.Monday | RoutineDays.Tuesday), Monday, Morning, [], new HashSet<DateOnly> { Monday });
        Assert.Equal([Monday.AddDays(1)], plan.Select(p => p.Date));
    }

    [Fact]
    public void Moves_to_just_after_whatever_is_there()
    {
        BusyTime[] busy = [new(Monday, new TimeOnly(18, 30), new TimeOnly(19, 20)), new(Monday, new TimeOnly(19, 20), new TimeOnly(19, 47))];
        var plan = StudySessions.Plan(On(RoutineDays.Monday), Monday, Morning, busy, None);

        var s = Assert.Single(plan);
        Assert.Equal((new TimeOnly(19, 50), new TimeOnly(20, 20)), (s.Start, s.End));
    }

    [Fact]
    public void Skips_the_day_when_nothing_fits_within_three_hours()
    {
        BusyTime[] busy = [new(Monday, new TimeOnly(18, 0), new TimeOnly(22, 15))];
        Assert.Empty(StudySessions.Plan(On(RoutineDays.Monday), Monday, Morning, busy, None));
    }

    [Fact]
    public void Never_runs_past_half_past_eleven()
    {
        BusyTime[] busy = [new(Monday, new TimeOnly(22, 0), new TimeOnly(23, 10))];
        Assert.Empty(StudySessions.Plan(On(RoutineDays.Monday, hour: 22, minutes: 30), Monday, Morning, busy, None));
    }

    [Fact]
    public void Routine_blocks_count_as_busy_on_their_days()
    {
        var gym = new RoutineBlock { Title = "Gym", Days = RoutineDays.Monday, Start = new TimeOnly(18, 30), End = new TimeOnly(19, 30) };
        var old = new RoutineBlock { Title = "Old", Days = RoutineDays.Tuesday, Start = new TimeOnly(19, 0), End = new TimeOnly(20, 0), Archived = true };
        var busy = StudySessions.RoutineBusy([gym, old], Monday, 7).ToList();

        Assert.Equal([new BusyTime(Monday, new TimeOnly(18, 30), new TimeOnly(19, 30))], busy);
        var plan = StudySessions.Plan(On(RoutineDays.Monday | RoutineDays.Tuesday), Monday, Morning, busy, None);
        Assert.Equal([new TimeOnly(19, 30), new TimeOnly(19, 0)], plan.Select(p => p.Start));
    }

    [Fact]
    public void Prefs_are_tidied()
    {
        var p = new StudySessionPrefs { Enabled = true, Days = RoutineDays.Friday, Start = new TimeOnly(23, 47), Minutes = 37 }.Normalised();
        Assert.Equal((StudySessions.DefaultMinutes, new TimeOnly(23, 0)), (p.Minutes, p.Start));
        Assert.Equal(new TimeOnly(7, 5), new StudySessionPrefs { Start = new TimeOnly(7, 8) }.Normalised().Start);
    }

    [Fact]
    public void Keys_and_titles()
    {
        Assert.Equal(Monday, StudySessions.DateOf(StudySessions.Key(Monday)));
        Assert.Null(StudySessions.DateOf("pcc:block:1"));
        Assert.Null(StudySessions.DateOf(null));
        Assert.Equal("Study: Queues", StudySessions.TitleFor(" Queues "));
        Assert.Equal(StudySessions.PlainTitle, StudySessions.TitleFor(null));
        Assert.True(StudySessions.IsOurTitle("Study: Queues"));
        Assert.True(StudySessions.IsOurTitle(StudySessions.PlainTitle));
        Assert.False(StudySessions.IsOurTitle("Review queues with Sam"));
    }
}

public sealed class LessonVideosTests
{
    [Fact]
    public void Picked_videos_belong_to_real_lessons_and_open_on_youtube()
    {
        var keys = FreeRtosPath.Lessons.Concat(EmbeddedTrack.Lessons).Select(l => l.Key).ToHashSet(StringComparer.Ordinal);
        Assert.NotEmpty(LessonVideos.ByLesson);
        foreach (var (key, videos) in LessonVideos.ByLesson)
        {
            Assert.Contains(key, keys);
            Assert.NotEmpty(videos);
            Assert.All(videos, v => Assert.Matches(@"^https://www\.youtube\.com/watch\?v=[A-Za-z0-9_-]{11}$", v.Url));
            Assert.Equal(videos.Count, videos.Select(v => v.Url).Distinct().Count());
        }
    }

    [Fact]
    public void Every_freertos_path_lesson_but_two_has_a_picked_video()
    {
        var without = FreeRtosPath.Lessons.Where(l => LessonVideos.For(l.Key).Count == 0).Select(l => l.Key);
        Assert.Equal(["frt-events", "frt-debugging"], without);
    }

    [Fact]
    public void Unknown_lessons_and_topics_have_none()
    {
        Assert.Empty(LessonVideos.For(null));
        Assert.Empty(LessonVideos.For("nope"));
    }

    [Fact]
    public void Search_adds_the_field_for_built_in_lessons_only()
    {
        Assert.Equal(LessonVideos.SearchBase + "Linker%20scripts%20embedded", LessonVideos.SearchUrl("Linker scripts", "Tools", builtIn: true));
        Assert.Equal(LessonVideos.SearchBase + "Queues%20FreeRTOS", LessonVideos.SearchUrl("Queues", "FreeRTOS in depth", builtIn: true));
        Assert.Equal(LessonVideos.SearchBase + "Intro%20to%20FreeRTOS", LessonVideos.SearchUrl("Intro to FreeRTOS", "FreeRTOS in depth", builtIn: true));
        Assert.Equal(LessonVideos.SearchBase + "Sourdough%20Cooking", LessonVideos.SearchUrl("Sourdough", "Cooking"));
        Assert.Equal(LessonVideos.SearchBase + "Rust%20%26%20C", LessonVideos.SearchUrl("Rust & C"));
    }
}
