namespace LifeHub.Core.MediaVault.Entities;

/// <summary>What Griffin read in the dead wax (or a CD's inner ring), as typed.</summary>
public class CopyRunoutReading
{
    public int Id { get; set; }
    public int CopyId { get; set; }
    public Copy? Copy { get; set; }
    /// <summary>"A", "B", or "Disc 1" for CDs.</summary>
    public required string Side { get; set; }
    public required string Text { get; set; }
    public int? MatchedIdentifierId { get; set; }
    public ReleaseIdentifier? MatchedIdentifier { get; set; }
}
