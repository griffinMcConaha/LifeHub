namespace LifeHub.Core.MediaVault.Services;

/// <summary>A grade with its abbreviation, full name and what it means in practice.</summary>
public sealed record GradeInfo(string Abbreviation, string Name, string MediaGuide, string SleeveGuide)
{
    /// <summary>"VG+ · Very Good Plus".</summary>
    public string Display => Abbreviation == Name ? Name : $"{Abbreviation} · {Name}";
}

/// <summary>The Goldmine scale as Discogs uses it, with a short in-app guide.</summary>
public static class Grades
{
    public const string NeedsGrading = "Needs grading";

    private static readonly Dictionary<MediaCondition, GradeInfo> MediaGrades = new()
    {
        [MediaCondition.Mint] = new("M", "Mint",
            "Perfect and almost certainly never played. Rarely used for anything opened.",
            "Perfect. No wear, creases, seam splits or writing."),
        [MediaCondition.NearMint] = new("NM", "Near Mint",
            "Looks and plays like new: no marks you can see, no surface noise beyond the pressing itself.",
            "Looks new. At most a tiny sign of handling; no creases or ring wear."),
        [MediaCondition.VeryGoodPlus] = new("VG+", "Very Good Plus",
            "Light signs of play (faint scuffs, a light scratch) that don't affect listening. A well-cared-for used record.",
            "Slight wear: light ring wear, a small crease or seam wear, but still bright."),
        [MediaCondition.VeryGood] = new("VG", "Very Good",
            "Noticeable surface noise and light scratches you can hear in quiet passages, but it plays through.",
            "Obvious wear: ring wear, creases, small seam splits, writing or stickers."),
        [MediaCondition.GoodPlus] = new("G+", "Good Plus",
            "Plays without skipping, but with significant surface noise and audible scratches throughout.",
            "Heavy wear: seam splits, writing, tape or tears, but it still holds the record."),
        [MediaCondition.Good] = new("G", "Good",
            "Same as G+ with more noise; a filler copy until a better one turns up.",
            "Badly worn: large splits, heavy writing or water damage."),
        [MediaCondition.Fair] = new("F", "Fair",
            "Plays with crackle, pops and possibly skips. Barely listenable.",
            "Barely holding together."),
        [MediaCondition.Poor] = new("P", "Poor",
            "Cracked, badly warped or skips throughout. Collectable only if very rare.",
            "Falling apart or missing large pieces."),
    };

    private static readonly Dictionary<SleeveCondition, GradeInfo> SleeveOnly = new()
    {
        [SleeveCondition.Generic] = new("Generic", "Generic", "", "A plain or company sleeve, not the original artwork."),
        [SleeveCondition.NotGraded] = new("Not graded", "Not graded", "", "The sleeve was deliberately left ungraded."),
        [SleeveCondition.NoCover] = new("No cover", "No cover", "", "The record has no sleeve at all."),
    };

    public static IReadOnlyList<MediaCondition> MediaScale { get; } = Enum.GetValues<MediaCondition>();
    public static IReadOnlyList<SleeveCondition> SleeveScale { get; } = Enum.GetValues<SleeveCondition>();

    public static GradeInfo Info(MediaCondition grade) => MediaGrades[grade];

    public static GradeInfo Info(SleeveCondition grade) =>
        SleeveOnly.TryGetValue(grade, out var special) ? special : MediaGrades[(MediaCondition)(int)grade];

    /// <summary>"VG+ · Very Good Plus", or "Needs grading" when null.</summary>
    public static string Display(MediaCondition? grade) => grade is null ? NeedsGrading : Info(grade.Value).Display;

    public static string Display(SleeveCondition? grade) => grade is null ? NeedsGrading : Info(grade.Value).Display;

    public static string Abbreviation(MediaCondition? grade) => grade is null ? "—" : Info(grade.Value).Abbreviation;

    public static string Abbreviation(SleeveCondition? grade) => grade is null ? "—" : Info(grade.Value).Abbreviation;

    /// <summary>Discogs' API strings, e.g. "Very Good Plus (VG+)".</summary>
    public static MediaCondition? ParseDiscogsMedia(string? value) => ParseDiscogs(value) is { } i && i <= (int)MediaCondition.Poor ? (MediaCondition)i : null;

    public static SleeveCondition? ParseDiscogsSleeve(string? value) => ParseDiscogs(value) is { } i ? (SleeveCondition)i : null;

    public static string ToDiscogs(MediaCondition grade) => $"{Info(grade).Name} ({Info(grade).Abbreviation})".Replace("Near Mint (NM)", "Near Mint (NM or M-)", StringComparison.Ordinal);

    private static int? ParseDiscogs(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        if (v.StartsWith("Generic", StringComparison.OrdinalIgnoreCase)) return (int)SleeveCondition.Generic;
        if (v.StartsWith("Not Graded", StringComparison.OrdinalIgnoreCase)) return (int)SleeveCondition.NotGraded;
        if (v.StartsWith("No Cover", StringComparison.OrdinalIgnoreCase)) return (int)SleeveCondition.NoCover;
        // Longest names first so "Very Good Plus" wins over "Very Good" and "Near Mint" over "Mint".
        foreach (var (grade, info) in MediaGrades.OrderByDescending(kv => kv.Value.Name.Length))
        {
            if (v.StartsWith(info.Name, StringComparison.OrdinalIgnoreCase)) return (int)grade;
        }
        return null;
    }
}
