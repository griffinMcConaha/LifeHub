namespace LifeHub.Core.Closet;

/// <summary>A piece the owner says they wore on a day. One per piece and day.</summary>
public class ClothingWear
{
    public int Id { get; set; }
    public int ItemId { get; set; }
    public ClothingItem? Item { get; set; }
    /// <summary>The owner's own day.</summary>
    public DateOnly Date { get; set; }
}
