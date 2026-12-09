namespace LifeHub.Core.MediaVault.Entities;

/// <summary>Something that couldn't be matched yet: a barcode, a cover photo or typed text.</summary>
public class MatchQueueEntry
{
    public int Id { get; set; }
    public MatchKind Kind { get; set; }
    public string? Value { get; set; }
    public string? PhotoPath { get; set; }
    public DateTime CreatedAt { get; set; }
    public MatchStatus Status { get; set; } = MatchStatus.Waiting;
    public string? Note { get; set; }
}
