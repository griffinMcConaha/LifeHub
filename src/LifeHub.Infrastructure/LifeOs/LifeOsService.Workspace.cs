using System.Data;
using LifeHub.Core.LifeOs;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.LifeOs;

public sealed partial class LifeOsService
{
    private readonly SemaphoreSlim _workspaceWrites = new(1, 1);

    /// <summary>Active work plus completed/stopped history for five weeks. Older history remains exportable.</summary>
    public async Task<List<LifeTask>> WorkspaceTasksAsync(CancellationToken ct = default)
    {
        var since = NowUtc.AddDays(-35);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.LifeTasks.AsNoTracking().Include(t => t.Project).Include(t => t.Goal)
            .Where(t => (t.State != TaskState.Done && t.State != TaskState.Dropped) || t.CompletedAt >= since || t.RepeatStoppedAt >= since)
            .OrderBy(t => t.Id).ToListAsync(ct);
    }

    /// <summary>Small, atomic changes own only placement or completion fields; they never rewrite an editor draft.</summary>
    public async Task<TaskWorkspaceUndo> OrganizeTasksAsync(IReadOnlyList<int> ids, TaskWorkspaceCommand command, CancellationToken ct = default)
    {
        if (ids.Count is < 1 or > 100 || ids.Distinct().Count() != ids.Count) throw new ArgumentException("Choose 1 to 100 different tasks.");
        if (!Enum.IsDefined(command.Action)) throw new ArgumentException("Choose a task action.");
        var destination = command.Destination;
        if (command.Action == TaskWorkspaceAction.Move && (destination is null || destination.Area?.Trim().Length > 80
            || destination.ProjectId is <= 0)) throw new ArgumentException("Choose a valid list or project.");
        await _workspaceWrites.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var tasks = await db.LifeTasks.Where(t => ids.Contains(t.Id)).ToListAsync(ct);
            if (tasks.Count != ids.Count || tasks.Any(t => !TaskWorkspace.Actionable(t)))
                throw new InvalidOperationException("Some tasks changed or are no longer active. Refresh before trying again.");
            if (command.Action == TaskWorkspaceAction.Move && destination?.ProjectId is { } projectId
                && !await db.Projects.AnyAsync(p => p.Id == projectId && (p.State == ProjectState.Active || p.State == ProjectState.Paused), ct))
                throw new ArgumentException("That project is no longer available. Choose another list.");
            var before = tasks.ToDictionary(t => t.Id, TaskWorkspaceSnapshot.Of);
            foreach (var task in tasks)
            {
                switch (command.Action)
                {
                    case TaskWorkspaceAction.Plan:
                        task.PlannedFor = command.Day;
                        if (command.Day is not null && task.State is TaskState.Inbox or TaskState.Someday) task.State = TaskState.Next;
                        break;
                    case TaskWorkspaceAction.Move:
                        task.ProjectId = destination!.ProjectId;
                        if (destination.ProjectId is null) task.Area = string.IsNullOrWhiteSpace(destination.Area) ? null : destination.Area.Trim();
                        if (task.State == TaskState.Inbox) task.State = TaskState.Next;
                        break;
                    case TaskWorkspaceAction.Complete:
                        task.State = TaskState.Done;
                        task.CompletedAt = NowUtc;
                        if (task.Repeats) await AddNextCopyAsync(db, task, ct);
                        break;
                    case TaskWorkspaceAction.Ready:
                        task.State = TaskState.Next;
                        break;
                }
            }
            var added = db.ChangeTracker.Entries<LifeTask>().Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToList();
            await db.SaveChangesAsync(ct);
            var changes = tasks.Select(t => new TaskWorkspaceMutation(before[t.Id], TaskWorkspaceSnapshot.Of(t)))
                .Concat(added.Select(t => new TaskWorkspaceMutation(null, TaskWorkspaceSnapshot.Of(t)))).ToList();
            await tx.CommitAsync(ct);
            return new(changes);
        }
        finally { _workspaceWrites.Release(); }
    }

    /// <summary>Undo is refused as one batch if any affected task or generated repeat was subsequently changed.</summary>
    public async Task<bool> UndoOrganizeTasksAsync(TaskWorkspaceUndo undo, CancellationToken ct = default)
    {
        if (undo.Changes.Count is < 1 or > 200) return false;
        var ids = undo.Changes.Select(c => c.After.Edit.Id!.Value).ToArray();
        if (ids.Distinct().Count() != ids.Length) return false;
        await _workspaceWrites.WaitAsync(ct);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(ct);
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var tasks = await db.LifeTasks.Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
            foreach (var change in undo.Changes)
            {
                if (!tasks.TryGetValue(change.After.Edit.Id!.Value, out var task) || TaskWorkspaceSnapshot.Of(task) != change.After) return false;
                if (change.Before?.Edit.ProjectId is { } previousProject && !await db.Projects.AnyAsync(p => p.Id == previousProject, ct)) return false;
                if (change.Before is null && await db.LifeTasks.AnyAsync(t => t.RepeatedFromId == task.Id, ct)) return false;
            }
            foreach (var change in undo.Changes)
            {
                var task = tasks[change.After.Edit.Id!.Value];
                if (change.Before is not { } before) { db.LifeTasks.Remove(task); continue; }
                task.PlannedFor = before.Edit.PlannedFor;
                task.Area = before.Edit.Area;
                task.ProjectId = before.Edit.ProjectId;
                task.State = before.State;
                task.CompletedAt = before.CompletedAt;
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return true;
        }
        finally { _workspaceWrites.Release(); }
    }
}
