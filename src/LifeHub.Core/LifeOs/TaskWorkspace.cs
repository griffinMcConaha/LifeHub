namespace LifeHub.Core.LifeOs;

public enum TaskWorkspaceView { Inbox, Today, Lists, Upcoming, Later, Waiting, History }
public enum TaskWorkspaceAction { Plan, Move, Complete, Ready }

/// <summary>A friendly destination backed by existing area/project fields. Project moves retain the area;
/// choosing an area or Unfiled explicitly removes the project link. Goals and household metadata stay.</summary>
public sealed record TaskDestination(string? Area = null, int? ProjectId = null)
{
    public string Key => ProjectId is { } id ? "project:" + id : string.IsNullOrWhiteSpace(Area) ? "none" : "area:" + Area;
    public static TaskDestination Of(LifeTask task) => new(task.Area, task.ProjectId);
    public static TaskDestination Parse(string? key) => key switch
    {
        null or "" or "none" => new(),
        _ when key.StartsWith("area:", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(key[5..]) => new(key[5..].Trim()),
        _ when key.StartsWith("project:", StringComparison.Ordinal) && int.TryParse(key[8..], out var id) && id > 0 => new(ProjectId: id),
        _ => throw new ArgumentException("Choose a list or project."),
    };
    public bool Matches(LifeTask task) => ProjectId is { } id ? task.ProjectId == id
        : task.ProjectId is null && string.Equals(task.Area?.Trim(), Area?.Trim(), StringComparison.OrdinalIgnoreCase);
}

public sealed record TaskDestinationOption(string Key, string Label, bool Project);
public sealed record TaskWorkspaceGroup(string Title, IReadOnlyList<LifeTask> Tasks);
public sealed record TaskWorkspaceCommand(TaskWorkspaceAction Action, DateOnly? Day = null, TaskDestination? Destination = null);

/// <summary>Full scalar comparison protects Undo from overwriting a subsequent edit or stopped series.</summary>
public sealed record TaskWorkspaceSnapshot(TaskEdit Edit, TaskState State, DateTime? CompletedAt, DateOnly? Anchor,
    DateTime? StoppedAt, string? Link, string? WaitingOn, string? ImportKey, int? RepeatedFromId, DateTime CreatedAt)
{
    public static TaskWorkspaceSnapshot Of(LifeTask task) => new(TaskEdit.From(task), task.State, task.CompletedAt,
        task.RepeatAnchor, task.RepeatStoppedAt, task.Link, task.WaitingOn, task.ImportKey, task.RepeatedFromId, task.CreatedAt);
}
public sealed record TaskWorkspaceMutation(TaskWorkspaceSnapshot? Before, TaskWorkspaceSnapshot After);
public sealed record TaskWorkspaceUndo(IReadOnlyList<TaskWorkspaceMutation> Changes);

public static class TaskWorkspace
{
    public static TaskWorkspaceView View(string? value) => Enum.TryParse<TaskWorkspaceView>(value, true, out var v) && Enum.IsDefined(v) ? v : TaskWorkspaceView.Inbox;
    public static string Label(TaskWorkspaceView view) => view switch { TaskWorkspaceView.Lists => "Lists", TaskWorkspaceView.History => "History", _ => view.ToString() };
    public static string DestinationLabel(LifeTask task) => task.Project?.Name ?? task.Area ?? "Unfiled";
    public static bool Actionable(LifeTask task) => task.IsOpen && task.RepeatStoppedAt is null;
    public static IReadOnlyList<TaskDestinationOption> Destinations(IEnumerable<LifeTask> tasks, IEnumerable<Project> projects)
    {
        var areas = tasks.Select(t => t.Area).Concat(projects.Select(p => p.Area)).Concat(["Home", "Work", "Health", "Learning", "Money"])
            .Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);
        return [new("none", "Unfiled", false), .. areas.Select(a => new TaskDestinationOption("area:" + a, a, false)),
            .. projects.Where(p => p.State is ProjectState.Active or ProjectState.Paused).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .Select(p => new TaskDestinationOption("project:" + p.Id, p.Name, true))];
    }
    public static IReadOnlyList<LifeTask> Filter(IEnumerable<LifeTask> tasks, TaskWorkspaceView view, DateOnly today, string? query = null, string? destination = null)
    {
        var rows = tasks.Where(t => view switch
        {
            TaskWorkspaceView.Inbox => Actionable(t) && t.State == TaskState.Inbox,
            TaskWorkspaceView.Today => Actionable(t) && (t.DueDate <= today
                || (t.State is not (TaskState.Waiting or TaskState.Someday) && t.PlannedFor <= today)),
            TaskWorkspaceView.Lists => Actionable(t) && t.State is not (TaskState.Inbox or TaskState.Waiting or TaskState.Someday),
            TaskWorkspaceView.Upcoming => Actionable(t) && t.State is not (TaskState.Waiting or TaskState.Someday) && (t.PlannedFor > today || t.DueDate > today),
            TaskWorkspaceView.Later => Actionable(t) && t.State == TaskState.Someday,
            TaskWorkspaceView.Waiting => Actionable(t) && t.State == TaskState.Waiting,
            _ => !t.IsOpen || t.RepeatStoppedAt is not null,
        });
        if (!string.IsNullOrWhiteSpace(destination)) rows = rows.Where(TaskDestination.Parse(destination).Matches);
        if (!string.IsNullOrWhiteSpace(query)) rows = rows.Where(t => new[] { t.Title, t.Notes, t.Area, t.Project?.Name, t.Goal?.Name, t.HomeRoom }
            .Any(s => s?.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase) == true));
        return rows.OrderBy(t => t.Priority).ThenBy(t => t.DueDate ?? DateOnly.MaxValue).ThenBy(t => t.Id).ToList();
    }
    public static IReadOnlyList<TaskWorkspaceGroup> Groups(IReadOnlyList<LifeTask> tasks, TaskWorkspaceView view, DateOnly today)
    {
        if (view == TaskWorkspaceView.Today) return
        [
            new("Deadlines and due dates", tasks.Where(t => t.DueDate <= today).ToList()),
            new("Chosen for today", tasks.Where(t => !(t.DueDate <= today) && t.PlannedFor == today).ToList()),
            new("Earlier plans to review", tasks.Where(t => !(t.DueDate <= today) && t.PlannedFor < today).ToList()),
        ];
        if (view == TaskWorkspaceView.Lists) return tasks.GroupBy(t => TaskDestination.Of(t).Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new TaskWorkspaceGroup(DestinationLabel(g.First()), g.ToList())).OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase).ToList();
        if (view == TaskWorkspaceView.History) return
        [new("Stopped", tasks.Where(t => t.RepeatStoppedAt is not null).OrderByDescending(t => t.RepeatStoppedAt).ToList()),
            new("Completed", tasks.Where(t => t.RepeatStoppedAt is null && t.State == TaskState.Done).OrderByDescending(t => t.CompletedAt).ToList()),
            new("Other closed tasks", tasks.Where(t => t.RepeatStoppedAt is null && t.State != TaskState.Done).ToList())];
        return [new(Label(view), tasks)];
    }
}
