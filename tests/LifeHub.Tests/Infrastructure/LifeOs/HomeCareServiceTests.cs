using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
namespace LifeHub.Tests.Infrastructure.LifeOs;

public sealed class HomeCareServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly LifeOsService _life;
    private readonly HomeCareService _home;
    public HomeCareServiceTests()
    {
        var clock = new FixedClock(new DateTime(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc));
        _life = new(_db, new PlatformSettings(_db, Options.Create(new LifeHubOptions()), clock), clock);
        _home = new(_db, _life);
    }
    public void Dispose() => _db.Dispose();
    [Fact]
    public async Task Selected_starters_are_idempotent_and_stopped_ones_do_not_reappear()
    {
        await _home.AddStartersAsync(["counter"]);
        var task = Assert.Single(await _home.TasksAsync());
        Assert.True(task.Repeats);
        await _life.StopRepeatingTaskAsync(task.Id);
        await _home.AddStartersAsync(["counter"]);
        var stopped = Assert.Single(await _home.TasksAsync());
        Assert.NotNull(stopped.RepeatStoppedAt); Assert.False(stopped.IsOpen);
    }
    [Fact]
    public async Task Stopping_a_completed_series_stops_its_pending_copy_and_keeps_completion_history()
    {
        await _home.AddStartersAsync(["counter"]);
        var task = Assert.Single(await _home.TasksAsync());
        await _life.SetTaskStateAsync(task.Id, TaskState.Done);
        Assert.Equal(2, (await _home.TasksAsync()).Count);
        await _life.StopRepeatingTaskAsync(task.Id);
        var rows = await _home.TasksAsync();
        Assert.All(rows, row => Assert.False(row.Repeats));
        Assert.Equal(TaskState.Done, rows.Single(t => t.Id == task.Id).State);
        Assert.DoesNotContain(rows, t => t.IsOpen);
        await _life.SetTaskStateAsync(task.Id, TaskState.Done);
        Assert.Equal(2, (await _home.TasksAsync()).Count);
    }
    [Fact]
    public async Task Storage_notes_can_be_edited_exported_and_removed()
    {
        await _home.SaveStorageAsync(null, "Spare cables", "Office", "Utility drawer", "Labelled pouch");
        var entry = Assert.Single(await _home.StorageAsync());
        await _home.SaveStorageAsync(entry.Id, "Spare cables", "Office", "Upper drawer", null);
        Assert.Equal("Upper drawer", Assert.Single((await _life.ExportAsync()).HomeStorage).Spot);
        await _home.DeleteStorageAsync(entry.Id); Assert.Empty(await _home.StorageAsync());
    }
}

public class HomeCareUpgradeTests
{
    [Fact]
    public async Task Existing_tasks_receive_a_readable_effort_value_when_the_database_is_upgraded()
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<LifeHub.Infrastructure.Data.SqliteLifeHubDbContext>().UseSqlite(connection).Options;
        await using var db = new LifeHub.Infrastructure.Data.SqliteLifeHubDbContext(options);
        var migrations = db.Database.GetMigrations().ToList();
        var previous = migrations[^2];
        var migrator = Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>(db);
        await migrator.MigrateAsync(previous);
        await db.Database.ExecuteSqlRawAsync("INSERT INTO lo_tasks (Title, State, Priority, CreatedAt, RepeatUnit, RepeatEvery, RepeatFrom) VALUES ('Existing task', 'Inbox', 'Normal', '2026-12-31 12:00:00', 'None', 1, 'Schedule')");
        await migrator.MigrateAsync();
        Assert.Equal(HomeEffort.Normal, (await db.LifeTasks.SingleAsync()).HomeEffort);
    }
}
