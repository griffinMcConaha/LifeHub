namespace LifeHub.Core.LifeOs;

/// <summary>What the task editor saves. No id adds a new task. State null leaves the state as it is.</summary>
public sealed record TaskEdit
{
    public int? Id { get; init; }
    public string Title { get; init; } = "";
    public string? Notes { get; init; }
    public string? Area { get; init; }
    public string? HomeRoom { get; init; }
    public string? Responsibility { get; init; }
    public HomeEffort HomeEffort { get; init; } = HomeEffort.Normal;
    public TaskPriority Priority { get; init; } = TaskPriority.Normal;
    public int? EstimateMinutes { get; init; }
    public DateOnly? DueDate { get; init; }
    public DateOnly? PlannedFor { get; init; }
    public int? ProjectId { get; init; }
    public int? GoalId { get; init; }
    public TaskState? State { get; init; }
    public RepeatUnit RepeatUnit { get; init; }
    public int RepeatEvery { get; init; } = 1;
    public RepeatFrom RepeatFrom { get; init; }

    public static TaskEdit From(LifeTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return new()
        {
            Id = task.Id,
            Title = task.Title,
            Notes = task.Notes,
            Area = task.Area,
            HomeRoom = task.HomeRoom,
            Responsibility = task.Responsibility,
            HomeEffort = task.HomeEffort,
            Priority = task.Priority,
            EstimateMinutes = task.EstimateMinutes,
            DueDate = task.DueDate,
            PlannedFor = task.PlannedFor,
            ProjectId = task.ProjectId,
            GoalId = task.GoalId,
            RepeatUnit = task.Repeats ? task.RepeatUnit : RepeatUnit.None,
            RepeatEvery = task.RepeatEvery,
            RepeatFrom = task.RepeatFrom,
        };
    }

    /// <summary>Problems in plain words, empty when it can be saved.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Title)) errors.Add("Give the task a name.");
        else if (Title.Trim().Length > 500) errors.Add("Keep the name under 500 characters.");
        if (Notes?.Length > 4000) errors.Add("Keep the notes under 4,000 characters.");
        if (Area?.Trim().Length > 80) errors.Add("Keep the area under 80 characters.");
        if (HomeRoom?.Trim().Length > 80 || Responsibility?.Trim().Length > 80) errors.Add("Keep room and responsibility labels under 80 characters.");
        if (!Enum.IsDefined(HomeEffort)) errors.Add("Choose a valid effort level.");
        if (EstimateMinutes is < 1 or > 24 * 60) errors.Add("The estimate has to be between 1 minute and 24 hours.");
        if (RepeatUnit != RepeatUnit.None && RepeatEvery is < 1 or > TaskRepeats.MaxEvery) errors.Add($"Repeat every 1 to {TaskRepeats.MaxEvery}.");
        return errors;
    }
}
