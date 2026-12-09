namespace LifeHub.Core.MediaVault.Entities;

public class ReleaseArtist
{
    public int ReleaseId { get; set; }
    public Release? Release { get; set; }
    public int ArtistId { get; set; }
    public Artist? Artist { get; set; }
    public ArtistRole Role { get; set; } = ArtistRole.Primary;
    public int Order { get; set; }
}
