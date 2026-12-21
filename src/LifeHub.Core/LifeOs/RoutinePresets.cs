namespace LifeHub.Core.LifeOs;

/// <summary>A common block offered for the weekly routine, with times the owner can change before adding it.</summary>
public sealed record RoutinePreset(string Key, string Title, RoutineDays Days, TimeOnly Start, TimeOnly End, BlockKind Kind);

/// <summary>
/// Common blocks for the weekly routine (decision 083), so a usual week is a few taps rather than one block at
/// a time. The times are ordinary defaults, not anyone's own: each one can be changed before it's added, and
/// edited afterwards like any routine block.
/// </summary>
public static class RoutinePresets
{
    public static IReadOnlyList<RoutinePreset> Common { get; } =
    [
        new("work", "Work", RoutineDays.Weekdays, new(8, 0), new(17, 0), BlockKind.Anchor),
        new("commute-in", "Commute", RoutineDays.Weekdays, new(7, 30), new(8, 0), BlockKind.Buffer),
        new("lunch", "Lunch", RoutineDays.Weekdays, new(12, 0), new(12, 30), BlockKind.Recovery),
        new("gym", "Gym", RoutineDays.Monday | RoutineDays.Wednesday | RoutineDays.Friday, new(17, 30), new(18, 30), BlockKind.Routine),
        new("dinner", "Dinner", RoutineDays.Every, new(18, 30), new(19, 15), BlockKind.Recovery),
        new("read", "Read before bed", RoutineDays.Every, new(22, 15), new(22, 45), BlockKind.Recovery),
        new("reset", "Weekly reset: groceries and laundry", RoutineDays.Sunday, new(10, 0), new(11, 30), BlockKind.Routine),
    ];

    /// <summary>True when the routine already has a block of that name on any of those days.</summary>
    public static bool AlreadyIn(RoutinePreset preset, IEnumerable<RoutineBlock> routine)
    {
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentNullException.ThrowIfNull(routine);
        return routine.Any(r => !r.Archived
            && string.Equals(r.Title.Trim(), preset.Title, StringComparison.OrdinalIgnoreCase)
            && (r.Days & preset.Days) != RoutineDays.None);
    }

    /// <summary>The block to save for a preset at the times picked; an end before the start runs past midnight.</summary>
    public static RoutineBlock ToBlock(RoutinePreset preset, TimeOnly start, TimeOnly end)
    {
        ArgumentNullException.ThrowIfNull(preset);
        return new RoutineBlock { Title = preset.Title, Days = preset.Days, Start = start, End = end, Kind = preset.Kind };
    }
}
