namespace LifeHub.Core.MediaVault.Entities;

/// <summary>
/// A price observation for a release. Discogs gives the lowest current listing (condition-agnostic)
/// and, with seller settings filled in, a suggested price per condition.
/// </summary>
public class PriceSnapshot
{
    public int Id { get; set; }
    public int ReleaseId { get; set; }
    public Release? Release { get; set; }
    public required string Source { get; set; }
    /// <summary>The condition a suggested price is for; null for condition-agnostic figures.</summary>
    public MediaCondition? Condition { get; set; }
    public decimal? Low { get; set; }
    public decimal? Suggested { get; set; }
    public decimal? High { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTime CheckedAt { get; set; }
}
