using LifeHub.Core.LifeOs;
namespace LifeHub.Tests.Core.LifeOs;

public class HomeCareTests
{
    private static readonly DateOnly Today = new(2026, 12, 31);
    private static LifeTask Chore(int id, int minutes, int days = 0, HomeEffort effort = HomeEffort.Low) => new() { Id = id, Title = "Chore " + id, Area = HomeCare.Area, HomeRoom = "Kitchen", EstimateMinutes = minutes, DueDate = Today.AddDays(days), HomeEffort = effort };
    [Fact]
    public void Reset_fits_time_budget_and_leaves_out_future_postponed_and_non_home_tasks()
    {
        var rows = new[] { Chore(1, 10, -2), Chore(2, 5), Chore(3, 5, 1), Chore(4, 5), Chore(5, 5) };
        rows[3].PlannedFor = Today.AddDays(1); rows[4].Area = "Work";
        Assert.Equal([1, 2], HomeCare.Reset(rows, Today, 15, false).Select(t => t.Id));
        Assert.Equal([2], HomeCare.Reset(rows, Today, 5, false).Select(t => t.Id));
    }
    [Fact]
    public void Easy_reset_respects_effort_room_and_stopped_state()
    {
        var rows = new[] { Chore(1, 5), Chore(2, 5, effort: HomeEffort.High), Chore(3, 5), Chore(4, 5) };
        rows[2].HomeRoom = "Bathroom"; rows[3].RepeatStoppedAt = DateTime.UtcNow;
        Assert.Equal([1], HomeCare.Reset(rows, Today, 30, true, "Kitchen").Select(t => t.Id));
    }
    [Fact]
    public void Repeating_chores_keep_their_household_labels()
    {
        var task = Chore(1, 5); task.RepeatUnit = RepeatUnit.Week; task.RepeatFrom = RepeatFrom.Completion; task.Responsibility = "Shared";
        var next = TaskRepeats.NextCopy(task, Today, DateTime.UtcNow);
        Assert.Equal("Kitchen", next.HomeRoom); Assert.Equal("Shared", next.Responsibility); Assert.Equal(HomeEffort.Low, next.HomeEffort);
    }
}
