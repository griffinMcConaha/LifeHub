using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.LifeOs;

public sealed class HomeTaskPacksTests
{
    private static readonly DateOnly Today = new(2027, 1, 1);
    private static HomePackContext Context(IReadOnlyList<LifeTask>? tasks = null, IReadOnlyList<HomeCalendarEntry>? events = null) =>
        new(tasks ?? [], events ?? [], [], Today.AddDays(-7), Today.AddDays(120));

    [Fact]
    public void Packs_have_unique_bounded_keys_valid_defaults_and_no_deadlines_for_one_time_resets()
    {
        var all = HomeTaskPacks.All.SelectMany(p => p.Tasks).ToList();
        Assert.Equal(all.Count, all.Select(t => t.Key).Distinct().Count());
        Assert.All(all, t => { Assert.InRange(HomeTaskPacks.ImportKey(t.Key).Length, 1, 40); Assert.Empty(t.Draft(Today).Validate()); });
        Assert.All(HomeTaskPacks.All.Single(p => p.Key == "reset").Tasks, t => { Assert.Null(t.Draft(Today).DueDate); Assert.Equal(RepeatUnit.None, t.Unit); });
    }

    [Fact]
    public void Names_ignore_case_punctuation_spacing_and_connector_symbols()
    {
        Assert.Equal(HomeTaskPacks.Normalize(" Clean-BATHROOM! "), HomeTaskPacks.Normalize("clean bathroom"));
        Assert.Equal(HomeTaskPacks.Normalize("Vacuum & dust"), HomeTaskPacks.Normalize("vacuum and dust"));
    }

    [Fact]
    public void Known_aliases_find_calendar_work_and_distinguish_observed_intervals()
    {
        var template = HomeTaskPacks.Find("bath");
        var events = Enumerable.Range(0, 3).Select(i => new HomeCalendarEntry(1, "Upkeep", "CLEAN bathroom!", Today.AddDays(i * 14))).ToList();
        var match = Assert.Single(HomeTaskPacks.Matches(template, template.Draft(Today), Context(events: events)));
        Assert.Equal(HomePackMatchKind.Calendar, match.Kind); Assert.False(match.SameCadence);
        Assert.Equal("Every 2 weeks", match.Cadence);
        Assert.True(Assert.Single(HomeTaskPacks.Matches(template, template.Draft(Today) with { RepeatEvery = 2 }, Context(events: events))).SameCadence);
    }

    [Fact]
    public void Calendar_month_ends_are_recognized_without_guessing_from_a_single_occurrence()
    {
        var template = HomeTaskPacks.Find("org-supplies");
        var events = new[] { new DateOnly(2027, 2, 28), new(2027, 3, 31), new(2027, 4, 30) }
            .Select(d => new HomeCalendarEntry(1, "Upkeep", template.Title, d)).ToList();
        Assert.True(Assert.Single(HomeTaskPacks.Matches(template, template.Draft(Today), Context(events: events))).SameCadence);
        Assert.Null(Assert.Single(HomeTaskPacks.Matches(template, template.Draft(Today), Context(events: [events[0]]))).SameCadence);
    }

    [Fact]
    public void Task_matches_honor_rooms_and_legacy_home_areas()
    {
        var template = HomeTaskPacks.Find("bath");
        var task = new LifeTask { Id = 3, Title = "Clean bathroom", Area = "Home / Bathroom", State = TaskState.Next, RepeatUnit = RepeatUnit.Week, RepeatEvery = 2 };
        Assert.Single(HomeTaskPacks.Matches(template, template.Draft(Today), Context([task])));
        task.HomeRoom = "Guest bathroom";
        Assert.Empty(HomeTaskPacks.Matches(template, template.Draft(Today), Context([task])));
        task.HomeRoom = "Bathroom"; task.State = TaskState.Done;
        Assert.Empty(HomeTaskPacks.Matches(template, template.Draft(Today), Context([task])));
        task.RepeatStoppedAt = DateTime.UtcNow;
        Assert.Equal(HomePackMatchKind.StoppedTask, Assert.Single(HomeTaskPacks.Matches(template, template.Draft(Today), Context([task]))).Kind);
    }

    [Fact]
    public void A_pack_marker_remains_blocking_after_renaming_and_stopping()
    {
        var template = HomeTaskPacks.Find("bath");
        var row = new LifeTask { Id = 7, Title = "Custom name", State = TaskState.Dropped, ImportKey = HomeTaskPacks.ImportKey(template.Key), RepeatStoppedAt = DateTime.UtcNow };
        var match = Assert.Single(HomeTaskPacks.Matches(template, template.Draft(Today), Context([row])));
        Assert.True(match.BlocksAddition); Assert.Equal(7, match.TaskId);
    }

    [Fact]
    public void Changing_the_meaning_of_a_draft_does_not_retain_unrelated_template_aliases()
    {
        var template = HomeTaskPacks.Find("bath");
        var context = Context(events: [new(1, "Upkeep", "Clean bathroom", Today)]);
        Assert.Empty(HomeTaskPacks.Matches(template, template.Draft(Today) with { Title = "Restock soap" }, context));
    }

    [Fact]
    public void Overlapping_selected_tasks_need_distinct_names_or_rooms()
    {
        var first = new HomePackSelection("bath", HomeTaskPacks.Find("bath").Draft(Today), []);
        var second = new HomePackSelection("reset-bath", HomeTaskPacks.Find("reset-bath").Draft(Today) with { Title = "Clean bathroom" }, []);
        Assert.NotNull(HomeTaskPacks.SelectionProblem([first, second]));
        Assert.Null(HomeTaskPacks.SelectionProblem([first, second with { Edit = second.Edit with { HomeRoom = "Guest bathroom" } }]));
    }

    [Fact]
    public void Only_home_pack_provenance_is_carried_to_a_repeated_copy()
    {
        var row = new LifeTask { Title = "Chore", RepeatUnit = RepeatUnit.Week, DueDate = Today, ImportKey = HomeTaskPacks.ImportKey("bath") };
        Assert.Equal(row.ImportKey, TaskRepeats.NextCopy(row, Today, DateTime.UtcNow).ImportKey);
        row.ImportKey = "recExternalPccRecord";
        Assert.Null(TaskRepeats.NextCopy(row, Today, DateTime.UtcNow).ImportKey);
    }
}
