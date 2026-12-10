using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.LifeOs;

public sealed class LifeOsLogsTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);

    [Fact]
    public void Right_answers_climb_the_boxes_and_space_the_card_out()
    {
        var card = new StudyCard { Box = 1, DueOn = Today };
        var expected = new[] { (2, 3), (3, 7), (4, 14), (5, 30), (5, 30) };
        foreach (var (box, days) in expected)
        {
            LifeOsLogs.Answer(card, gotIt: true, Today);
            Assert.Equal(box, card.Box);
            Assert.Equal(Today.AddDays(days), card.DueOn);
        }
        Assert.Equal(5, card.Reviews);
        Assert.Equal(0, card.Lapses);
    }

    [Fact]
    public void A_miss_sends_the_card_back_to_box_one_for_tomorrow()
    {
        var card = new StudyCard { Box = 4, DueOn = Today };
        LifeOsLogs.Answer(card, gotIt: false, Today);
        Assert.Equal(1, card.Box);
        Assert.Equal(Today.AddDays(1), card.DueOn);
        Assert.Equal(1, card.Lapses);
        Assert.False(LifeOsLogs.IsDue(card, Today));
        Assert.True(LifeOsLogs.IsDue(card, Today.AddDays(1)));
    }

    [Theory]
    [InlineData("Dana", "Dana Lee", true)]
    [InlineData("dana lee", "Dana Lee", true)]
    [InlineData("Dan", "Dana Lee", false)]
    [InlineData("Lee", "Dana Lee", false)]
    [InlineData(" ", "Dana Lee", false)]
    public void Waiting_on_notes_match_a_person_by_full_or_first_name(string waitingOn, string name, bool same) =>
        Assert.Equal(same, LifeOsLogs.SamePerson(waitingOn, name));

    [Fact]
    public void Waiting_groups_open_tasks_by_who_and_links_the_person()
    {
        var dana = new Connection { Id = 1, Name = "Dana Lee" };
        var tasks = new[]
        {
            new LifeTask { Id = 1, Title = "Contract back", State = TaskState.Waiting, WaitingOn = "Dana" },
            new LifeTask { Id = 2, Title = "Signed lease", State = TaskState.Next, WaitingOn = "dana " },
            new LifeTask { Id = 3, Title = "Refund", State = TaskState.Waiting, WaitingOn = "Shop" },
            new LifeTask { Id = 4, Title = "Old one", State = TaskState.Done, WaitingOn = "Dana" },
            new LifeTask { Id = 5, Title = "Just a task", State = TaskState.Next },
            new LifeTask { Id = 6, Title = "Unnamed", State = TaskState.Waiting },
        };

        var groups = LifeOsLogs.Waiting(tasks, [dana]);

        Assert.Equal(["Dana", "Shop", "Someone (not named)"], groups.Select(g => g.Person));
        Assert.Equal([1, 2], groups[0].Tasks.Select(t => t.Id).Order());
        Assert.Same(dana, groups[0].Connection);
        Assert.Null(groups[1].Connection);
    }

    [Fact]
    public void Connections_put_who_is_due_first_and_count_what_you_wait_on()
    {
        var people = new[]
        {
            new Connection { Id = 1, Name = "Ana", EveryDays = 30, LastContact = Today.AddDays(-10) },
            new Connection { Id = 2, Name = "Sam", EveryDays = 30, LastContact = Today.AddDays(-41) },
            new Connection { Id = 3, Name = "Zoe", EveryDays = 14 },
            new Connection { Id = 4, Name = "Bo" },
            new Connection { Id = 5, Name = "Gone", EveryDays = 14, Archived = true },
        };
        var waiting = new[] { new WaitingGroup("Sam", [new LifeTask { Title = "x" }, new LifeTask { Title = "y" }], null) };

        var views = LifeOsLogs.Connections(people, waiting, Today);

        Assert.Equal(["Sam", "Zoe", "Ana", "Bo"], views.Select(v => v.Connection.Name));
        Assert.True(views[0].IsDue);
        Assert.Equal(-11, views[0].DueInDays);
        Assert.Equal(2, views[0].WaitingCount);
        Assert.True(views[1].IsDue);
        Assert.Equal(20, views[2].DueInDays);
        Assert.False(views[3].IsDue);
        Assert.Null(views[3].DueInDays);
    }

    [Fact]
    public void Decisions_come_up_for_review_once_the_date_arrives_until_reviewed()
    {
        var decisions = new[]
        {
            new DecisionEntry { Id = 1, Title = "Later", ReviewOn = Today.AddDays(5) },
            new DecisionEntry { Id = 2, Title = "Due", ReviewOn = Today },
            new DecisionEntry { Id = 3, Title = "Overdue", ReviewOn = Today.AddDays(-20) },
            new DecisionEntry { Id = 4, Title = "Reviewed", ReviewOn = Today.AddDays(-5), ReviewedAt = DateTime.UtcNow, Verdict = DecisionVerdict.Good },
            new DecisionEntry { Id = 5, Title = "No date" },
        };

        Assert.Equal([3, 2], LifeOsLogs.DueForReview(decisions, Today).Select(d => d.Id));
    }

    [Fact]
    public void Wins_summary_is_plain_text_grouped_by_month_newest_first()
    {
        var wins = new[]
        {
            new WorkWin { Id = 1, Date = new(2026, 10, 3), Title = "Shipped export", Impact = "Saves 2 hours a week", Tag = "Billing" },
            new WorkWin { Id = 2, Date = new(2026, 12, 1), Title = "Mentored Ana" },
            new WorkWin { Id = 3, Date = new(2025, 1, 1), Title = "Too old" },
        };

        var text = LifeOsLogs.WinsSummary(wins, new(2026, 6, 11), Today);

        Assert.Equal(
            "Work wins, Jun 11, 2026 to Dec 10, 2026\n\nDecember 2026\n- Mentored Ana\n\nOctober 2026\n- Shipped export: Saves 2 hours a week [Billing]\n",
            text);
        Assert.Contains("None logged yet.", LifeOsLogs.WinsSummary([], Today.AddMonths(-3), Today));
    }

    [Fact]
    public void Cadence_labels_cover_the_choices_and_odd_values()
    {
        Assert.Equal("No reminder", LifeOsLogs.CadenceLabel(null));
        Assert.Equal("Every month", LifeOsLogs.CadenceLabel(30));
        Assert.Equal("Every 45 days", LifeOsLogs.CadenceLabel(45));
    }
}
