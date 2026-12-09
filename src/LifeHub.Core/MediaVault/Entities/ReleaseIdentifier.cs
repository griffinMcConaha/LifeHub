namespace LifeHub.Core.MediaVault.Entities;

/// <summary>Barcode, matrix/runout, label code… as listed on Discogs for this pressing.</summary>
public class ReleaseIdentifier
{
    public int Id { get; set; }
    public int ReleaseId { get; set; }
    public Release? Release { get; set; }
    public IdentifierType Type { get; set; }
    public required string Value { get; set; }
    /// <summary>"Side A", "Runout etched", "Stamped"…</summary>
    public string? Description { get; set; }
}
