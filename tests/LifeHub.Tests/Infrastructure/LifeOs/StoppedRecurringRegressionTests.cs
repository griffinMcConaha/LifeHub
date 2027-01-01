using System.Text.Json;
using LifeHub.Core.Insights;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.LifeOs;

public sealed class StoppedRecurringRegressionTests
{
    [Fact]
    public async Task Editing_a_stopped_reminder_preserves_stop_delivery_and_calendar_history()
    {
        using var db = new TestDb();
        var clock = new FixedClock(new DateTime(2027, 1, 31, 12, 0, 0, DateTimeKind.Utc));
        var service = new ReminderService(db, clock);
        var input = new ReminderInput("Monthly review", new(2027, 1, 31), null, ReminderRepeat.Monthly, null, null);
        var row = await service.AddAsync(input);
        await service.MarkSentAsync(row.Id, clock.Now);
        await service.DoneAsync(row.Id);
        await service.StopAsync(row.Id);
        var before = Assert.Single(await service.ListAsync());
        await service.UpdateAsync(row.Id, input with { Title = "Renamed review", Date = before.Date, Notes = "Keep this history" });
        var after = Assert.Single(await service.ListAsync());
        Assert.Equal(before.StoppedAt, after.StoppedAt);
        Assert.Equal(before.SentFor, after.SentFor);
        Assert.Equal(new DateOnly(2027, 1, 31), after.RepeatAnchor);
        Assert.Empty(await service.OpenAsync());
        Assert.Empty(ReminderRules.ToSend([after], service.NowLocal, TimeSpan.FromDays(90)));
        Assert.Empty(ReminderRules.Occurrences(after, service.Today, service.Today.AddDays(90)));
    }

    [Fact]
    public async Task Editing_a_stopped_task_preserves_cadence_anchor_and_stop_in_exports_without_successors()
    {
        using var db = new TestDb();
        var clock = new FixedClock(new DateTime(2027, 1, 31, 12, 0, 0, DateTimeKind.Utc));
        var service = new LifeOsService(db, new PlatformSettings(db, Options.Create(new LifeHubOptions()), clock), clock);
        var row = await service.SaveTaskAsync(new() { Title = "Home review", Area = HomeCare.Area, HomeEffort = HomeEffort.High,
            DueDate = new(2027, 1, 31), RepeatUnit = RepeatUnit.Month, RepeatEvery = 2, RepeatFrom = RepeatFrom.Schedule });
        await service.StopRepeatingTaskAsync(row.Id);
        var stopped = (await service.TaskAsync(row.Id))!;
        await service.SaveTaskAsync(TaskEdit.From(stopped) with { Title = "Renamed home review", Notes = "Historical note" });
        var after = (await service.TaskAsync(row.Id))!;
        Assert.Equal(stopped.RepeatStoppedAt, after.RepeatStoppedAt);
        Assert.Equal((RepeatUnit.Month, 2, RepeatFrom.Schedule, new DateOnly(2027, 1, 31)),
            (after.RepeatUnit, after.RepeatEvery, after.RepeatFrom, after.RepeatAnchor));
        Assert.False(after.Repeats);
        await service.SetTaskStateAsync(after.Id, TaskState.Done);
        await using var context = db.CreateDbContext();
        Assert.Single(context.LifeTasks);
        var data = new LifeOsExportData([after], [], [], [], [], [], [], []);
        using var json = JsonDocument.Parse(LifeOsExport.Json(data, clock.Now));
        var exported = json.RootElement.GetProperty("tasks")[0];
        Assert.Equal("2027-01-31", exported.GetProperty("repeat").GetProperty("anchor").GetString());
        Assert.Equal("High", exported.GetProperty("homeEffort").GetString());
        Assert.Contains(",High,", LifeOsExport.TasksCsv([after]));
        Assert.Contains("Every 2 months on the 31st", LifeOsExport.TasksCsv([after]));
    }
}
