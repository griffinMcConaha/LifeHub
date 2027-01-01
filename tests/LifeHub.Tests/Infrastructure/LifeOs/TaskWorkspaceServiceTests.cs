using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using LifeHub.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LifeHub.Tests.Infrastructure.LifeOs;

public sealed class TaskWorkspaceServiceTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly FixedClock _clock = new(new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc));
    private readonly LifeOsService _life;
    public TaskWorkspaceServiceTests() => _life = new(_db, new PlatformSettings(_db, Options.Create(new LifeHubOptions()), _clock), _clock);
    public void Dispose() => _db.Dispose();
    private async Task<LifeTask> TaskAsync(string name = "Captured") => await _life.SaveTaskAsync(new() { Title = name });
    private async Task<List<LifeTask>> AllAsync() { await using var db = _db.CreateDbContext(); return await db.LifeTasks.AsNoTracking().ToListAsync(); }

    [Fact]
    public async Task Capture_needs_no_date_and_planning_preserves_deadline_anchor_and_hidden_metadata()
    {
        var task = await TaskAsync();
        Assert.Null(task.DueDate); Assert.Null(task.PlannedFor); Assert.Equal(TaskState.Inbox, task.State);
        task = await _life.SaveTaskAsync(TaskEdit.From(task) with { DueDate = new(2027, 1, 31), RepeatUnit = RepeatUnit.Month, Notes = "Keep this", HomeRoom = "Kitchen", HomeEffort = HomeEffort.Low });
        var before = TaskWorkspaceSnapshot.Of(task);
        var undo = await _life.OrganizeTasksAsync([task.Id], new(TaskWorkspaceAction.Plan, new(2027, 1, 2)));
        var planned = (await _life.TaskAsync(task.Id))!;
        Assert.Equal(new DateOnly(2027, 1, 2), planned.PlannedFor);
        Assert.Equal((before.Edit.DueDate, before.Anchor, before.Edit.Notes, before.Edit.HomeRoom), (planned.DueDate, planned.RepeatAnchor, planned.Notes, planned.HomeRoom));
        Assert.True(await _life.UndoOrganizeTasksAsync(undo));
        Assert.Equal(before, TaskWorkspaceSnapshot.Of((await _life.TaskAsync(task.Id))!));
    }
    [Fact]
    public async Task Bulk_move_and_undo_change_only_the_selected_placement_fields()
    {
        await using (var db = _db.CreateDbContext()) { db.Projects.Add(new() { Id = 5, Name = "Apartment", Area = "Home" }); await db.SaveChangesAsync(); }
        var first = await _life.SaveTaskAsync(new() { Title = "First", Area = "Home", ProjectId = 5, Notes = "Notes", Responsibility = "Shared", HomeRoom = "Closet" });
        var second = await TaskAsync("Second"); var untouched = await TaskAsync("Untouched");
        var undo = await _life.OrganizeTasksAsync([first.Id, second.Id], new(TaskWorkspaceAction.Move, Destination: new("Work")));
        var moved = (await _life.TaskAsync(first.Id))!;
        Assert.Equal("Work", moved.Area); Assert.Null(moved.ProjectId); Assert.Equal("Notes", moved.Notes); Assert.Equal("Closet", moved.HomeRoom);
        Assert.Equal(TaskState.Next, (await _life.TaskAsync(second.Id))!.State);
        Assert.Equal(TaskState.Inbox, (await _life.TaskAsync(untouched.Id))!.State);
        Assert.True(await _life.UndoOrganizeTasksAsync(undo));
        Assert.Equal(5, (await _life.TaskAsync(first.Id))!.ProjectId);
        Assert.Equal(TaskState.Inbox, (await _life.TaskAsync(second.Id))!.State);
        var projectUndo = await _life.OrganizeTasksAsync([second.Id], new(TaskWorkspaceAction.Move, Destination: new(ProjectId: 5)));
        Assert.Null((await _life.TaskAsync(second.Id))!.Area); // an existing area is not inferred or rewritten by a project move
        Assert.True(await _life.UndoOrganizeTasksAsync(projectUndo));
    }
    [Fact]
    public async Task Undo_completion_removes_only_its_unchanged_generated_successor()
    {
        var task = await _life.SaveTaskAsync(new() { Title = "Monthly", DueDate = new(2027, 1, 31), RepeatUnit = RepeatUnit.Month });
        var before = TaskWorkspaceSnapshot.Of(task);
        var undo = await _life.OrganizeTasksAsync([task.Id], new(TaskWorkspaceAction.Complete));
        var rows = await AllAsync(); Assert.Equal(2, rows.Count);
        Assert.Equal(new DateOnly(2027, 2, 28), rows.Single(t => t.Id != task.Id).DueDate);
        Assert.True(await _life.UndoOrganizeTasksAsync(undo));
        Assert.Equal(before, TaskWorkspaceSnapshot.Of(Assert.Single(await AllAsync())));
        Assert.False(await _life.UndoOrganizeTasksAsync(undo)); // the receipt cannot be replayed
    }
    [Fact]
    public async Task A_changed_successor_or_stopped_task_blocks_undo_atomically()
    {
        var task = await _life.SaveTaskAsync(new() { Title = "Monthly", DueDate = new(2027, 1, 31), RepeatUnit = RepeatUnit.Month });
        var undo = await _life.OrganizeTasksAsync([task.Id], new(TaskWorkspaceAction.Complete));
        var copy = Assert.Single(await AllAsync(), t => t.Id != task.Id);
        await _life.SaveTaskAsync(TaskEdit.From(copy) with { Notes = "New work" });
        Assert.False(await _life.UndoOrganizeTasksAsync(undo));
        Assert.Equal(TaskState.Done, (await _life.TaskAsync(task.Id))!.State);
        Assert.Equal("New work", (await _life.TaskAsync(copy.Id))!.Notes);
        var plan = await _life.OrganizeTasksAsync([copy.Id], new(TaskWorkspaceAction.Plan, new(2027, 2, 1)));
        await _life.StopRepeatingTaskAsync(copy.Id);
        Assert.False(await _life.UndoOrganizeTasksAsync(plan));
        Assert.NotNull((await _life.TaskAsync(copy.Id))!.RepeatStoppedAt);
    }
    [Fact]
    public async Task Invalid_or_stale_bulk_selection_writes_nothing_and_never_restarts_a_stop()
    {
        var first = await TaskAsync("First"); var second = await TaskAsync("Second");
        await _life.StopRepeatingTaskAsync(second.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _life.OrganizeTasksAsync([first.Id, second.Id], new(TaskWorkspaceAction.Plan, new(2027, 1, 2))));
        Assert.Null((await _life.TaskAsync(first.Id))!.PlannedFor);
        await Assert.ThrowsAsync<ArgumentException>(() => _life.OrganizeTasksAsync([first.Id], new(TaskWorkspaceAction.Move, Destination: new(ProjectId: 999))));
        Assert.Null((await _life.TaskAsync(first.Id))!.ProjectId);
        await Assert.ThrowsAsync<ArgumentException>(() => _life.OrganizeTasksAsync([first.Id, first.Id], new(TaskWorkspaceAction.Complete)));
    }
    [Fact]
    public async Task Undo_refuses_a_later_note_edit_without_overwriting_either_task_in_a_batch()
    {
        var first = await TaskAsync("First"); var second = await TaskAsync("Second");
        var undo = await _life.OrganizeTasksAsync([first.Id, second.Id], new(TaskWorkspaceAction.Move, Destination: new("Work")));
        await _life.SaveTaskAsync(TaskEdit.From((await _life.TaskAsync(first.Id))!) with { Notes = "Later edit" });
        Assert.False(await _life.UndoOrganizeTasksAsync(undo));
        Assert.Equal("Work", (await _life.TaskAsync(second.Id))!.Area);
        Assert.Equal("Later edit", (await _life.TaskAsync(first.Id))!.Notes);
    }
    [Fact]
    public async Task Concurrent_completion_requests_create_one_successor()
    {
        var task = await _life.SaveTaskAsync(new() { Title = "Monthly", DueDate = new(2027, 1, 31), RepeatUnit = RepeatUnit.Month });
        var attempts = await Task.WhenAll(Enumerable.Range(0, 2).Select(async _ => { try { await _life.OrganizeTasksAsync([task.Id], new(TaskWorkspaceAction.Complete)); return true; } catch (InvalidOperationException) { return false; } }));
        Assert.Single(attempts, done => done);
        Assert.Equal(2, (await AllAsync()).Count);
    }
}
