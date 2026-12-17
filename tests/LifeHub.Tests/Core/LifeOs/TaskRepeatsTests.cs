using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.LifeOs;

public class TaskRepeatsTests
{
    private static readonly DateOnly Today = new(2026, 12, 16); // a Wednesday

    private static LifeTask Repeating(DateOnly due, RepeatUnit unit, int every = 1, RepeatFrom from = RepeatFrom.Schedule, DateOnly? anchor = null) => new()
    {
        Id = 7,
        Title = "Pay rent",
        State = TaskState.Next,
        DueDate = due,
        RepeatUnit = unit,
        RepeatEvery = every,
        RepeatFrom = from,
        RepeatAnchor = anchor ?? due,
    };

    [Theory]
    [InlineData(RepeatUnit.Day, 2, "2026-01-03")]
    [InlineData(RepeatUnit.Week, 1, "2026-01-08")]
    [InlineData(RepeatUnit.Week, 2, "2026-01-15")]
    [InlineData(RepeatUnit.Month, 1, "2026-02-01")]
    [InlineData(RepeatUnit.Month, 3, "2026-04-01")]
    [InlineData(RepeatUnit.Month, 6, "2026-07-01")]
    [InlineData(RepeatUnit.Year, 1, "2027-01-01")]
    public void One_step_of_each_kind(RepeatUnit unit, int every, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), TaskRepeats.Step(new DateOnly(2026, 1, 1), unit, every, 1));

    [Fact]
    public void Month_end_falls_back_in_short_months_and_returns_to_the_31st()
    {
        var anchor = new DateOnly(2026, 1, 31);
        Assert.Equal(new DateOnly(2026, 2, 28), TaskRepeats.Step(anchor, RepeatUnit.Month, 1, 1));
        Assert.Equal(new DateOnly(2026, 3, 31), TaskRepeats.Step(anchor, RepeatUnit.Month, 1, 2));
        Assert.Equal(new DateOnly(2026, 4, 30), TaskRepeats.Step(anchor, RepeatUnit.Month, 1, 3));
        // A copy due Feb 28 keeps the Jan 31 anchor, so the next one is Mar 31, not Mar 28.
        var feb = Repeating(new DateOnly(2026, 2, 28), RepeatUnit.Month, anchor: anchor);
        Assert.Equal(new DateOnly(2026, 3, 31), TaskRepeats.NextDue(feb, new DateOnly(2026, 2, 27)));
    }

    [Fact]
    public void Leap_day_yearly_falls_on_feb_28_then_back_to_the_29th()
    {
        var anchor = new DateOnly(2028, 2, 29);
        Assert.Equal(new DateOnly(2029, 2, 28), TaskRepeats.Step(anchor, RepeatUnit.Year, 1, 1));
        Assert.Equal(new DateOnly(2032, 2, 29), TaskRepeats.Step(anchor, RepeatUnit.Year, 1, 4));
    }

    [Fact]
    public void Finishing_early_keeps_the_rhythm()
    {
        // Due Dec 20, done Dec 16: the next is Jan 20, not a month from today.
        var t = Repeating(new DateOnly(2026, 12, 20), RepeatUnit.Month);
        Assert.Equal(new DateOnly(2027, 1, 20), TaskRepeats.NextDue(t, Today));
    }

    [Fact]
    public void A_missed_one_skips_the_dates_that_passed_instead_of_piling_up()
    {
        // Monthly on the 1st, still open since Oct 1: finishing on Dec 16 makes one copy, due Jan 1.
        var t = Repeating(new DateOnly(2026, 10, 1), RepeatUnit.Month);
        Assert.Equal(new DateOnly(2027, 1, 1), TaskRepeats.NextDue(t, Today));
    }

    [Fact]
    public void Finished_on_its_day_goes_to_the_next_date()
    {
        var t = Repeating(Today, RepeatUnit.Week);
        Assert.Equal(Today.AddDays(7), TaskRepeats.NextDue(t, Today));
    }

    [Fact]
    public void From_completion_counts_from_today()
    {
        var t = Repeating(new DateOnly(2026, 11, 1), RepeatUnit.Month, 3, RepeatFrom.Completion);
        Assert.Equal(new DateOnly(2027, 3, 16), TaskRepeats.NextDue(t, Today));
    }

    [Fact]
    public void The_next_copy_carries_everything_over_and_points_back()
    {
        var t = Repeating(new DateOnly(2026, 12, 1), RepeatUnit.Month, 3);
        t.Notes = "Online portal";
        t.EstimateMinutes = 10;
        t.ProjectId = 3;
        t.GoalId = 4;
        t.Priority = TaskPriority.High;
        var copy = TaskRepeats.NextCopy(t, Today, new DateTime(2026, 12, 16, 15, 0, 0, DateTimeKind.Utc));
        Assert.Equal((t.Title, t.Notes, t.EstimateMinutes, t.ProjectId, t.GoalId, t.Priority), (copy.Title, copy.Notes, copy.EstimateMinutes, copy.ProjectId, copy.GoalId, copy.Priority));
        Assert.Equal(new DateOnly(2027, 3, 1), copy.DueDate);
        Assert.Equal(new DateOnly(2026, 12, 1), copy.RepeatAnchor);
        Assert.Equal(7, copy.RepeatedFromId);
        Assert.Equal(TaskState.Next, copy.State);
        Assert.True(copy.Repeats);
    }

    [Fact]
    public void Upcoming_lists_the_copies_that_dont_exist_yet()
    {
        var weekly = Repeating(new DateOnly(2026, 12, 14), RepeatUnit.Week);
        Assert.Equal([new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 28)], TaskRepeats.Upcoming(weekly, new DateOnly(2026, 12, 14), new DateOnly(2027, 1, 3)));
        var daily = Repeating(Today, RepeatUnit.Day);
        Assert.Equal(4, TaskRepeats.Upcoming(daily, Today, Today.AddDays(4)).Count);
        Assert.Empty(TaskRepeats.Upcoming(Repeating(Today, RepeatUnit.Week, from: RepeatFrom.Completion), Today, Today.AddDays(30)));
    }

    [Theory]
    [InlineData(RepeatUnit.Month, 1, RepeatFrom.Schedule, "Every month on the 1st")]
    [InlineData(RepeatUnit.Month, 3, RepeatFrom.Schedule, "Every 3 months on the 1st")]
    [InlineData(RepeatUnit.Year, 1, RepeatFrom.Schedule, "Every year on December 1")]
    [InlineData(RepeatUnit.Week, 2, RepeatFrom.Schedule, "Every 2 weeks on Tuesday")]
    [InlineData(RepeatUnit.Day, 1, RepeatFrom.Schedule, "Every day")]
    [InlineData(RepeatUnit.Month, 3, RepeatFrom.Completion, "Every 3 months, counted from when it's done")]
    [InlineData(RepeatUnit.None, 1, RepeatFrom.Schedule, "Doesn't repeat")]
    public void Describes_the_repeat_in_words(RepeatUnit unit, int every, RepeatFrom from, string expected) =>
        Assert.Equal(expected, TaskRepeats.Describe(unit, every, from, new DateOnly(2026, 12, 1)));

    [Fact]
    public void A_one_off_has_no_next_date() =>
        Assert.Throws<ArgumentException>(() => TaskRepeats.NextDue(new LifeTask { DueDate = Today }, Today));
}
