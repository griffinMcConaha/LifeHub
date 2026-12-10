using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.LifeOs;

public sealed class LifeOsLogsServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc));
    private readonly LifeOsLogsService _logs;
    private readonly LifeOsService _life;

    public LifeOsLogsServiceTests()
    {
        _logs = new LifeOsLogsService(_db, _clock);
        _life = new LifeOsService(_db, new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock), _clock);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task People_can_be_added_talked_to_rescheduled_and_removed()
    {
        var c = await _logs.AddConnectionAsync("  Sam Ortega ", "Old team", 30, _logs.Today.AddDays(-40));
        Assert.Equal("Sam Ortega", c.Name);

        await _logs.TalkedAsync(c.Id, _logs.Today);
        await _logs.SetCadenceAsync(c.Id, 0);
        var stored = (await _logs.ConnectionsAsync()).Single();
        Assert.Equal(_logs.Today, stored.LastContact);
        Assert.Null(stored.EveryDays);

        await _logs.ArchiveConnectionAsync(c.Id);
        Assert.Empty(await _logs.ConnectionsAsync());
    }

    [Fact]
    public async Task Following_up_adds_a_short_task_for_today()
    {
        var waiting = await _life.AddTaskAsync("Lease signed", null, null);
        await _life.SetTaskStateAsync(waiting.Id, TaskState.Waiting);
        waiting.WaitingOn = "Landlord";

        var follow = await _logs.FollowUpAsync(waiting);

        Assert.Equal("Follow up with Landlord: Lease signed", follow.Title);
        Assert.Equal(_logs.Today, follow.PlannedFor);
        Assert.Equal(5, follow.EstimateMinutes);
        Assert.Contains(await _logs.WaitingTasksAsync(), t => t.Id == waiting.Id);
    }

    [Fact]
    public async Task Decisions_are_reviewed_or_postponed()
    {
        var d = await _logs.AddDecisionAsync("Take the lead role", "Growth", "More meetings", _logs.Today);
        await _logs.PostponeReviewAsync(d.Id, 30);
        Assert.Equal(_logs.Today.AddDays(30), (await _logs.DecisionsAsync()).Single().ReviewOn);

        await _logs.ReviewDecisionAsync(d.Id, DecisionVerdict.Good, "Worth it");
        var after = (await _logs.DecisionsAsync()).Single();
        Assert.Equal(DecisionVerdict.Good, after.Verdict);
        Assert.Equal("Worth it", after.Outcome);
        Assert.NotNull(after.ReviewedAt);
        Assert.Empty(LifeOsLogs.DueForReview([after], _logs.Today.AddYears(1)));
    }

    [Fact]
    public async Task Wins_are_kept_newest_first_and_can_be_deleted()
    {
        await _logs.AddWinAsync("Older", null, "Ops", _logs.Today.AddDays(-30));
        var newer = await _logs.AddWinAsync("Newer", "Big", null, null);
        Assert.Equal(_logs.Today, newer.Date);
        Assert.Equal(["Newer", "Older"], (await _logs.WinsAsync()).Select(w => w.Title));

        await _logs.DeleteWinAsync(newer.Id);
        Assert.Equal(["Older"], (await _logs.WinsAsync()).Select(w => w.Title));
    }

    [Fact]
    public async Task New_cards_are_due_today_and_answers_are_stored()
    {
        var card = await _logs.AddCardAsync("Spanish", "el gato", "the cat");
        Assert.True(LifeOsLogs.IsDue(card, _logs.Today));

        var after = await _logs.AnswerAsync(card.Id, gotIt: true);
        Assert.Equal(2, after.Box);
        var stored = (await _logs.CardsAsync()).Single();
        Assert.Equal(_logs.Today.AddDays(3), stored.DueOn);
        Assert.Equal(1, stored.Reviews);

        await _logs.DeleteCardAsync(card.Id);
        Assert.Empty(await _logs.CardsAsync());
    }

    [Fact]
    public async Task The_export_carries_the_new_logs()
    {
        await _logs.AddConnectionAsync("Priya", null, 90, null);
        await _logs.AddDecisionAsync("Move", null, null, null);
        await _logs.AddWinAsync("Win", null, null, null);
        await _logs.AddCardAsync("SQL", "JOIN", "Combine rows");

        var data = await _life.ExportAsync();
        var json = LifeOsExport.Json(data, _clock.Now);

        Assert.Single(data.Connections);
        Assert.Contains("\"connections\"", json);
        Assert.Contains("\"decisions\"", json);
        Assert.Contains("\"workWins\"", json);
        Assert.Contains("\"studyCards\"", json);
    }
}
