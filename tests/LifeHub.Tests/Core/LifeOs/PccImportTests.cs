using LifeHub.Core.LifeOs;
using LifeHub.Tests.TestSupport;

namespace LifeHub.Tests.Core.LifeOs;

public sealed class PccImportTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private static PccImportPlan Plan(params string[] existing) => PccImport.Plan(SamplePccBackup.Tabs, existing.ToHashSet(), Now);

    [Fact]
    public void Select_and_link_suffixes_are_stripped()
    {
        Assert.Equal("Personal Admin", PccImport.Clean("Personal Admin [seldaQZMtv29e3l7t]"));
        Assert.Equal("Practice Lab", PccImport.Clean("Practice Lab [recPPPPPPPPPPPPP1]"));
        Assert.Equal("Keeps [brackets] that aren't ids", PccImport.Clean("Keeps [brackets] that aren't ids"));
        Assert.Equal("recPPPPPPPPPPPPP1", PccImport.LinkId("Practice Lab [recPPPPPPPPPPPPP1]"));
        Assert.Null(PccImport.LinkId(""));
    }

    [Fact]
    public void Actions_keep_their_status_priority_dates_and_links()
    {
        var tasks = Plan().Tasks;
        Assert.Equal(4, tasks.Count);
        var done = tasks.Single(t => t.Title == "Set up the planner");
        Assert.Equal((TaskState.Done, TaskPriority.Top3, "Personal Admin"), (done.State, done.Priority, done.Area));
        Assert.Equal(new DateTime(2026, 8, 13, 12, 0, 0, DateTimeKind.Utc), done.CompletedAt);
        var next = tasks.Single(t => t.Title == "Pick one build idea");
        Assert.Equal((TaskState.Next, new DateOnly(2026, 8, 17), new DateOnly(2026, 8, 23)), (next.State, next.DueDate!.Value, next.PlannedFor!.Value));
        Assert.Equal("https://example.com/x", next.Link);
        Assert.Equal(TaskState.Scheduled, tasks.Single(t => t.Title.StartsWith("Practice", StringComparison.Ordinal)).State);
        Assert.Equal("recAAAAAAAAAAAAA3", tasks.Single(t => t.Title == "Call the insurer").ImportKey);
    }

    [Fact]
    public void Steps_join_their_project_by_record_id_and_orphans_are_reported()
    {
        var plan = Plan();
        Assert.Equal(2, plan.Projects.Count);
        Assert.Equal(ProjectState.Someday, plan.Projects.Single(p => p.Name == "Podcast lineup").State);
        Assert.Equal(3, plan.Steps.Count);
        Assert.All(plan.Steps, s => Assert.Equal("recPPPPPPPPPPPPP1", s.ProjectKey));
        Assert.Equal(StepState.Doing, plan.Steps.Single(s => s.Step.Title == "Design the schemas").Step.State);
        Assert.Equal(10m, plan.Steps.Single(s => s.Step.Title == "Ship a beta").Step.EstimatedHours);
        Assert.Contains(plan.Problems, p => p.Contains("Orphan step", StringComparison.Ordinal));
    }

    [Fact]
    public void Schedule_blocks_keep_utc_times_and_kinds()
    {
        var plan = Plan();
        Assert.Equal(2, plan.Blocks.Count);
        var study = plan.Blocks.Single(b => b.Title == "Study block");
        Assert.Equal((BlockKind.DeepWork, EnergyLevel.High), (study.Kind, study.Energy!.Value));
        Assert.Equal(new DateTime(2026, 8, 14, 15, 0, 0, DateTimeKind.Utc), study.StartUtc);
        Assert.Contains(plan.Problems, p => p.Contains("Broken block", StringComparison.Ordinal));
    }

    [Fact]
    public void Goals_and_check_ins_come_across()
    {
        var plan = Plan();
        var top3 = plan.Goals.Single(g => g.Name == "Choose today's Top 3");
        Assert.Equal((GoalCadence.Daily, GoalDirection.Exactly, 3m, "actions"), (top3.Cadence, top3.Direction, top3.Target, top3.Unit));
        var c = Assert.Single(plan.CheckIns);
        Assert.Equal((7.5m, 4, 3, 30), (c.SleepHours!.Value, c.SleepQuality!.Value, c.Energy!.Value, c.MovementMinutes!.Value));
    }

    [Fact]
    public void A_second_import_skips_what_is_already_here()
    {
        var first = Plan();
        var keys = first.Tasks.Select(t => t.ImportKey!).Concat(first.Projects.Select(p => p.ImportKey!)).ToArray();
        var second = Plan(keys);
        Assert.Empty(second.Tasks);
        Assert.Empty(second.Projects);
        Assert.Equal(keys.Length, second.AlreadyImported);
        Assert.Equal(3, second.Steps.Count); // steps are their own records
    }

    [Fact]
    public void Missing_tabs_are_problems_not_crashes()
    {
        var plan = PccImport.Plan(new Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>(), new HashSet<string>(), Now);
        Assert.Equal(0, plan.Total);
        Assert.Equal(6, plan.Problems.Count); // Waiting On and Decision Log are optional: older backups lack them
    }

    [Fact]
    public void Waiting_on_rows_become_waiting_tasks_and_resolved_ones_are_done()
    {
        var waiting = Plan().Waiting;
        Assert.Equal(2, waiting.Count);
        var refund = waiting.Single(t => t.Title == "Deposit refund");
        Assert.Equal((TaskState.Waiting, "Landlord", "Money", TaskPriority.High), (refund.State, refund.WaitingOn, refund.Area, refund.Priority));
        Assert.Equal((new DateOnly(2026, 8, 30), new DateOnly(2026, 8, 24)), (refund.DueDate!.Value, refund.PlannedFor!.Value));
        Assert.Equal(new DateTime(2026, 8, 10, 12, 0, 0, DateTimeKind.Utc), refund.CreatedAt);
        Assert.Equal("recWWWWWWWWWWWWW1", refund.ImportKey);
        var card = waiting.Single(t => t.Title == "Insurance card");
        Assert.Equal(TaskState.Done, card.State);
        Assert.Equal(new DateTime(2026, 8, 12, 12, 0, 0, DateTimeKind.Utc), card.CompletedAt);
    }

    [Fact]
    public void Decision_log_rows_keep_the_rule_notes_and_review_date()
    {
        var decisions = Plan().Decisions;
        Assert.Equal(2, decisions.Count);
        var three = decisions.Single(d => d.Title == "Keep the daily list to three");
        Assert.Equal((new DateOnly(2026, 8, 16), new DateOnly(2026, 11, 16)), (three.Date, three.ReviewOn!.Value));
        Assert.Equal("Pick three things a day; the rest waits.\n\nPriority is importance; the three are today's choice.\n\nApplies to: Today page; Actions", three.Why);
        Assert.Equal("recDDDDDDDDDDDDD1", three.ImportKey);

        var old = decisions.Single(d => d.Title == "Old budgeting rule");
        Assert.Equal(new DateOnly(2026, 8, 15), old.Date); // no decision date: the day it was created
        Assert.Equal("Status: Superseded\n\nLink: https://example.com/rule", old.Why);
        Assert.Null(old.ReviewOn);

        var again = Plan("recDDDDDDDDDDDDD1", "recWWWWWWWWWWWWW1");
        Assert.Single(again.Decisions);
        Assert.Single(again.Waiting);
        Assert.Equal(2, again.AlreadyImported);
    }

    [Theory]
    [InlineData("Waiting [selW1]", TaskState.Waiting)]
    [InlineData("Received", TaskState.Done)]
    [InlineData("Cancelled", TaskState.Dropped)]
    [InlineData(null, TaskState.Waiting)]
    public void Waiting_on_statuses_map_to_task_states(string? status, TaskState state) =>
        Assert.Equal(state, PccImport.WaitingStateOf(PccImport.Clean(status)));
}
