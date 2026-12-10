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

    /// <summary>A second photo (the label, when the first was the sleeve).</summary>
    public string? SecondPhotoPath { get; set; }

    /// <summary>What the photo reader made of the photos, for the queue ("The Lantern Choir, TWLP 201").</summary>
    public string? ReadSummary { get; set; }

    /// <summary>JSON list of <c>MatchSuggestion</c>: pressings worked out from the photos, best first.</summary>
    public string? Suggestions { get; set; }

    /// <summary>When the photos were read in the background. Null = not yet (or every try failed so far).</summary>
    public DateTime? ReadAt { get; set; }

    public int ReadAttempts { get; set; }
}
