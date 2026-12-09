using LifeHub.Core.Insights;
using LifeHub.Core.LifeOs;
using LifeHub.Web.Insights;
using LifeHub.Web.LifeOs;
using LifeHub.Web.Shell;

namespace LifeHub.Tests.Web;

public sealed class PaletteProvidersTests
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    [Fact]
    public void Open_tasks_projects_and_goals_are_found_by_every_word()
    {
        var house = new Project { Id = 1, Name = "House down payment", Area = "Money" };
        var tasks = new[]
        {
            new LifeTask { Id = 1, Title = "Call the bank about rates", Project = house, DueDate = Today.AddDays(2) },
            new LifeTask { Id = 2, Title = "Call mom", PlannedFor = Today },
            new LifeTask { Id = 3, Title = "Call the bank again", State = TaskState.Done },
        };
        var goals = new[] { new Goal { Id = 1, Name = "Save for the house", Area = "Money" } };

        var found = LifeOsPaletteProvider.Find(tasks, [house], goals, Today, "bank call");
        var task = Assert.Single(found);
        Assert.Equal(("Call the bank about rates", "Due Fri Dec 11, House down payment", "/lifeos/board"), (task.Title, task.Subtitle, task.Href));

        Assert.Equal("/lifeos", LifeOsPaletteProvider.Find(tasks, [], [], Today, "mom").Single().Href);
        var plans = LifeOsPaletteProvider.Find(tasks, [house], goals, Today, "house");
        Assert.Contains(plans, p => p.Title == "House down payment" && p.Subtitle == "Project in Money");
        Assert.Contains(plans, p => p.Title == "Save for the house" && p.Group == LifeOsPaletteProvider.PlansGroup);
    }

    [Fact]
    public void Reminders_are_found_and_anything_typed_can_go_to_Ask()
    {
        var now = new DateTime(2026, 12, 9, 15, 0, 0);
        var open = new[] { new Reminder { Id = 1, Title = "Renew passport", Date = Today.AddDays(1), Time = new TimeOnly(9, 0) } };
        var found = InsightsPaletteProvider.Find(open, now, "passport");
        Assert.Equal("Coming up Thu Dec 10 at 9:00 AM", found[0].Subtitle);
        var ask = found[^1];
        Assert.Equal((PaletteCommands.AskGroup, "Ask “passport”", "/insights/ask?q=passport"), (ask.Group, ask.Title, ask.Href));

        var question = InsightsPaletteProvider.Find([], now, "how much did I spend");
        Assert.Equal("/insights/ask?q=how%20much%20did%20I%20spend", Assert.Single(question).Href);
        Assert.Empty(InsightsPaletteProvider.Find([], now, "ab"));
    }
}
