namespace LifeHub.Core.MediaVault.Entities;

/// <summary>A bulk-add session: one shelf, usual grades set once, records scanned one after another.</summary>
public class ShelfSession
{
    public int Id { get; set; }
    public required string Shelf { get; set; }
    public MediaCondition? DefaultMediaCondition { get; set; }
    public SleeveCondition? DefaultSleeveCondition { get; set; }
    public bool CheckRunout { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }

    public List<Copy> Copies { get; set; } = [];

    public bool IsActive => EndedAt is null;
}
