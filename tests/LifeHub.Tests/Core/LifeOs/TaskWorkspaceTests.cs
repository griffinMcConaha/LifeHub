using LifeHub.Core.LifeOs;

namespace LifeHub.Tests.Core.LifeOs;

public sealed class TaskWorkspaceTests
{
    private static readonly DateOnly Today = new(2027, 1, 1);
    [Fact]
    public void Inbox_and_filed_work_are_distinct_without_rewriting_legacy_records()
    {
        var tasks = new[] { new LifeTask { Id = 1, Title = "Capture", State = TaskState.Inbox, Area = "Home" },
            new LifeTask { Id = 2, Title = "Ready", State = TaskState.Next, Area = "Home" },
            new LifeTask { Id = 3, Title = "Later", State = TaskState.Someday }, new LifeTask { Id = 4, Title = "Waiting", State = TaskState.Waiting } };
        Assert.Equal([1], TaskWorkspace.Filter(tasks, TaskWorkspaceView.Inbox, Today).Select(t => t.Id));
        Assert.Equal([2], TaskWorkspace.Filter(tasks, TaskWorkspaceView.Lists, Today).Select(t => t.Id));
        Assert.Equal([3], TaskWorkspace.Filter(tasks, TaskWorkspaceView.Later, Today).Select(t => t.Id));
        Assert.Equal(TaskState.Inbox, tasks[0].State);
    }
    [Fact]
    public void Today_separates_deadlines_chosen_work_and_earlier_plans_including_a_waiting_deadline()
    {
        var tasks = new[] { new LifeTask { Id = 1, Title = "Unplanned" },
            new LifeTask { Id = 2, Title = "Chosen", PlannedFor = Today, State = TaskState.Next },
            new LifeTask { Id = 3, Title = "Earlier", PlannedFor = Today.AddDays(-1), State = TaskState.Next },
            new LifeTask { Id = 4, Title = "Deadline", DueDate = Today, State = TaskState.Waiting },
            new LifeTask { Id = 5, Title = "Stopped", DueDate = Today, RepeatStoppedAt = DateTime.UtcNow },
            new LifeTask { Id = 6, Title = "Future", PlannedFor = Today.AddDays(1), State = TaskState.Next } };
        var groups = TaskWorkspace.Groups(TaskWorkspace.Filter(tasks, TaskWorkspaceView.Today, Today), TaskWorkspaceView.Today, Today);
        Assert.Equal([4], groups[0].Tasks.Select(t => t.Id));
        Assert.Equal([2], groups[1].Tasks.Select(t => t.Id));
        Assert.Equal([3], groups[2].Tasks.Select(t => t.Id));
        Assert.Equal(6, tasks.Length);
    }
    [Fact]
    public void List_filters_distinguish_projects_from_areas_and_search_notes_and_rooms()
    {
        var tasks = new[] { new LifeTask { Id = 1, Title = "Area", State = TaskState.Next, Area = "Home", HomeRoom = "Closet", Notes = "Top shelf" },
            new LifeTask { Id = 2, Title = "Project", State = TaskState.Next, Area = "Home", ProjectId = 7, Project = new() { Id = 7, Name = "Apartment" } } };
        Assert.Equal([1], TaskWorkspace.Filter(tasks, TaskWorkspaceView.Lists, Today, "shelf", "area:home").Select(t => t.Id));
        Assert.Equal([2], TaskWorkspace.Filter(tasks, TaskWorkspaceView.Lists, Today, "apartment", "project:7").Select(t => t.Id));
        Assert.Equal([1], TaskWorkspace.Filter(tasks, TaskWorkspaceView.Lists, Today, "CLOSET").Select(t => t.Id));
        Assert.Throws<ArgumentException>(() => TaskDestination.Parse("project:invalid"));
    }
    [Fact]
    public void Repeated_tasks_and_snapshots_retain_stop_and_hidden_metadata()
    {
        var task = new LifeTask { Title = "Review", Notes = "Keep", GoalId = 3, Link = "/lifeos", WaitingOn = "Reply", RepeatUnit = RepeatUnit.Month,
            RepeatAnchor = Today, RepeatStoppedAt = DateTime.UtcNow, ImportKey = "homepack:test", RepeatedFromId = 9 };
        var snapshot = TaskWorkspaceSnapshot.Of(task);
        Assert.False(TaskWorkspace.Actionable(task));
        Assert.Equal("/lifeos", snapshot.Link); Assert.Equal(3, snapshot.Edit.GoalId);
        Assert.Equal(task.RepeatStoppedAt, snapshot.StoppedAt);
        task.Notes = "Changed";
        Assert.NotEqual(snapshot, TaskWorkspaceSnapshot.Of(task));
    }
}
