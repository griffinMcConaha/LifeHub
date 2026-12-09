namespace LifeHub.Core.MediaVault.Entities;

/// <summary>One physical disc (record, CD, cartridge) of a release.</summary>
public class Medium
{
    public int Id { get; set; }
    public int ReleaseId { get; set; }
    public Release? Release { get; set; }
    public int Number { get; set; } = 1;
    /// <summary>"LP", "12\"", "10\"", "7\"", "CD"…</summary>
    public required string Format { get; set; }
    /// <summary>Comma-separated side names, e.g. "A,B" or "C,D". Empty for CDs.</summary>
    public string? SideNames { get; set; }

    public List<Track> Tracks { get; set; } = [];

    public IReadOnlyList<string> Sides => string.IsNullOrWhiteSpace(SideNames)
        ? []
        : SideNames.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
