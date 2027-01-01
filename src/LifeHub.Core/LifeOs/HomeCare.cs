namespace LifeHub.Core.LifeOs;

public enum HomeEffort { Low, Normal, High }

/// <summary>A small directory of where household items belong, not an inventory of every possession.</summary>
public class HomeStorage
{
    public int Id { get; set; }
    public string Item { get; set; } = "";
    public string Room { get; set; } = "";
    public string Spot { get; set; } = "";
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed record HomeStarter(string Key, string Title, string Room, int Minutes, HomeEffort Effort, RepeatUnit Unit, int Every);

public static class HomeCare
{
    public const string Area = "Home";
    public static IReadOnlyList<string> Rooms { get; } = ["Kitchen", "Bathroom", "Bedroom", "Closet", "Living room", "Entryway", "Patio"];
    public static IReadOnlyList<HomeStarter> Starters { get; } =
    [
        new("counter", "Reset kitchen counters", "Kitchen", 5, HomeEffort.Low, RepeatUnit.Day, 1),
        new("fridge", "Check leftovers and wipe the fridge", "Kitchen", 15, HomeEffort.Normal, RepeatUnit.Week, 1),
        new("bath", "Clean bathroom surfaces", "Bathroom", 15, HomeEffort.Normal, RepeatUnit.Week, 1),
        new("laundry", "Put clean clothes away", "Bedroom", 10, HomeEffort.Low, RepeatUnit.Week, 1),
        new("desk", "Reset the desk and cable area", "Bedroom", 5, HomeEffort.Low, RepeatUnit.Week, 1),
        new("closet", "Reset shoes and closet floor", "Closet", 5, HomeEffort.Low, RepeatUnit.Week, 1),
        new("living", "Clear the coffee table and media area", "Living room", 5, HomeEffort.Low, RepeatUnit.Week, 1),
        new("entry", "Sort mail and reset the entryway", "Entryway", 5, HomeEffort.Low, RepeatUnit.Week, 1),
    ];

    public static IReadOnlyList<LifeTask> Reset(IEnumerable<LifeTask> tasks, DateOnly today, int minutes, bool easyOnly, string? room = null)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        if (minutes is not (5 or 15 or 30)) throw new ArgumentOutOfRangeException(nameof(minutes));
        var remaining = minutes;
        var result = new List<LifeTask>();
        var candidates = tasks.Where(t => string.Equals(t.Area, Area, StringComparison.OrdinalIgnoreCase) && t.IsOpen && t.RepeatStoppedAt is null
            && (t.DueDate is null || t.DueDate <= today) && (t.PlannedFor is null || t.PlannedFor <= today)
            && (!easyOnly || t.HomeEffort == HomeEffort.Low)
            && (string.IsNullOrWhiteSpace(room) || t.HomeRoom == room))
            .OrderBy(t => t.DueDate ?? DateOnly.MaxValue).ThenBy(t => t.Priority).ThenBy(t => t.EstimateMinutes ?? 10).ThenBy(t => t.Id);
        foreach (var task in candidates)
        {
            var estimate = Math.Max(1, task.EstimateMinutes ?? 10);
            if (estimate > remaining) continue;
            result.Add(task);
            remaining -= estimate;
        }
        return result;
    }
}
