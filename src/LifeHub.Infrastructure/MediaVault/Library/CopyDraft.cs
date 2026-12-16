using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Services;

namespace LifeHub.Infrastructure.MediaVault.Library;

/// <summary>Everything about the owner's copy, as entered in "Your copy" or set by a bulk method.</summary>
public sealed record CopyDraft
{
    public MediaCondition? MediaCondition { get; init; }
    public SleeveCondition? SleeveCondition { get; init; }
    public string? GradingNotes { get; init; }
    public string? Shelf { get; init; }
    public decimal? PricePaid { get; init; }
    public string? Store { get; init; }
    public Acquisition? Acquired { get; init; }
    public DateOnly? PurchaseDate { get; init; }
    public int? Rating { get; init; }
    public string? Notes { get; init; }
    public CopySource Source { get; init; } = CopySource.Manual;
    public int? ShelfSessionId { get; init; }
    public int? DiscogsInstanceId { get; init; }
    public IReadOnlyList<RunoutReading> RunoutReadings { get; init; } = [];
    public string? SleevePhotoPath { get; init; }
    public string? LabelPhotoPath { get; init; }
    public string? RunoutPhotoPath { get; init; }
}
