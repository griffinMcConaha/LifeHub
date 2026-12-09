namespace LifeHub.Core.MediaVault.Entities;

public class WishlistEntry
{
    public int Id { get; set; }
    public int ReleaseId { get; set; }
    public Release? Release { get; set; }
    public WishlistPriority Priority { get; set; } = WishlistPriority.Medium;
    public DateTime AddedAt { get; set; }
    /// <summary>When prices were last checked for this entry.</summary>
    public DateTime? CheckedAt { get; set; }
    /// <summary>Set when a copy of the release is added; the entry is then closed.</summary>
    public DateTime? BoughtAt { get; set; }

    public bool IsOpen => BoughtAt is null;
}
