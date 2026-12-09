namespace LifeHub.Core.MediaVault.Entities;

public class Track
{
    public int Id { get; set; }
    public int MediumId { get; set; }
    public Medium? Medium { get; set; }
    /// <summary>Position as printed: "A1", "C3", "1".</summary>
    public required string Position { get; set; }
    /// <summary>Side letter for vinyl/cassette ("A"); null for CDs.</summary>
    public string? Side { get; set; }
    public required string Title { get; set; }
    /// <summary>Null when the length is unknown; shown as "—" and left out of totals.</summary>
    public int? LengthSeconds { get; set; }
    /// <summary>Running order within the medium.</summary>
    public int Sequence { get; set; }
}
