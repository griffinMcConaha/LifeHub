namespace LifeHub.Core.MediaVault.Entities;

/// <summary>A copy Griffin owns. A release can have several.</summary>
public class Copy
{
    public int Id { get; set; }
    public int ReleaseId { get; set; }
    public Release? Release { get; set; }
    /// <summary>Null = needs grading.</summary>
    public MediaCondition? MediaCondition { get; set; }
    /// <summary>Null = needs grading.</summary>
    public SleeveCondition? SleeveCondition { get; set; }
    public string? GradingNotes { get; set; }
    public string? Shelf { get; set; }
    public DateOnly? PurchaseDate { get; set; }
    public decimal? PricePaid { get; set; }
    public string? Store { get; set; }
    /// <summary>Bought, a gift, inherited or not known. Null = not said.</summary>
    public Acquisition? Acquired { get; set; }
    /// <summary>1–5 stars.</summary>
    public int? Rating { get; set; }
    public string? Notes { get; set; }
    public CopySource Source { get; set; } = CopySource.Manual;
    public string? SleevePhotoPath { get; set; }
    public string? LabelPhotoPath { get; set; }
    public string? RunoutPhotoPath { get; set; }
    public DateTime AddedAt { get; set; }
    public int? ShelfSessionId { get; set; }
    public ShelfSession? ShelfSession { get; set; }
    /// <summary>Discogs collection instance this copy was imported from, so re-imports don't duplicate it.</summary>
    public int? DiscogsInstanceId { get; set; }

    public List<CopyRunoutReading> RunoutReadings { get; set; } = [];
    public List<CopyLoan> Loans { get; set; } = [];

    /// <summary>The loan this copy is out on, if any.</summary>
    public CopyLoan? CurrentLoan => Loans.FirstOrDefault(l => l.IsOut);

    /// <summary>Record grades (Goldmine) apply to music only; books, games and films are never "needs grading".</summary>
    public bool NeedsGrading => (Release?.MediaType ?? MediaType.Music) == MediaType.Music && (MediaCondition is null || SleeveCondition is null);
}
