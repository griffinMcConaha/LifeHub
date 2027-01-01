using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.LifeOs;

public sealed class TaskRoutinesTests
{
    private static readonly DateOnly Today = new(2027, 1, 1);
    [Fact]
    public void Catalogue_has_24_valid_future_routines_with_bounded_unique_keys()
    {
        var rules = TaskRoutines.Groups.SelectMany(g => g.Routines).ToList();
        Assert.Equal(24, rules.Count); Assert.Equal(4, TaskRoutines.Groups.Count);
        Assert.Equal(rules.Count, rules.Select(r => r.Key).Distinct().Count());
        foreach (var rule in rules)
        {
            var edit = rule.Draft(Today);
            Assert.Empty(edit.Validate()); Assert.True(edit.DueDate > Today); Assert.Equal(TaskState.Next, edit.State);
            Assert.InRange(rule.ImportKey.Length, 1, 40); Assert.NotEqual(RepeatUnit.None, edit.RepeatUnit);
            Assert.StartsWith("/", rule.Link, StringComparison.Ordinal);
        }
        Assert.Equal(new DateOnly(2027, 1, 5), TaskRoutines.Find("learn-practice").FirstDue(Today));
        Assert.Equal(HomeTaskPacks.ImportKey("org-closet"), TaskRoutines.Find("org-closet").ImportKey);
    }
    [Fact]
    public void Routine_provenance_follows_successors_but_regular_capture_keys_do_not()
    {
        var task = new LifeTask { Title = "Admin", DueDate = Today, RepeatUnit = RepeatUnit.Month, ImportKey = TaskRoutines.Find("admin-bills").ImportKey };
        Assert.Equal(task.ImportKey, TaskRepeats.NextCopy(task, Today, DateTime.UtcNow).ImportKey);
        task.ImportKey = "pcc:5";
        Assert.Null(TaskRepeats.NextCopy(task, Today, DateTime.UtcNow).ImportKey);
    }
    [Fact]
    public void Existing_habits_and_enabled_study_sessions_are_reviewable_overlaps()
    {
        var rule = TaskRoutines.Find("learn-practice");
        var context = new RoutineContext(new([], [], [], Today, Today.AddDays(120)), true,
            [new Habit { Id = 3, Name = "Study", TargetPerWeek = 2 }]);
        var matches = TaskRoutines.Matches(rule, rule.Draft(Today), context);
        Assert.Equal(2, matches.Count); Assert.All(matches, m => Assert.False(m.BlocksAddition));
        Assert.Contains(matches, m => m.Source == "Existing habit"); Assert.Contains(matches, m => m.Source == "LifeOS Study");
    }
    [Fact]
    public void A_renamed_completed_or_stopped_routine_stays_tracked()
    {
        var rule = TaskRoutines.Find("admin-bills");
        var task = new LifeTask { Id = 8, Title = "My custom review", State = TaskState.Done, ImportKey = rule.ImportKey, RepeatStoppedAt = DateTime.UtcNow };
        var context = new RoutineContext(new([task], [], [], Today, Today.AddDays(120)), false, []);
        Assert.True(Assert.Single(TaskRoutines.Matches(rule, rule.Draft(Today), context)).BlocksAddition);
    }
}
