namespace LifeHub.Core.MediaVault.Entities;

public class Artist
{
    public int Id { get; set; }
    public required string Name { get; set; }
    /// <summary>"Beatles, The"; used for sorting by artist.</summary>
    public required string SortName { get; set; }
    public string? Bio { get; set; }
    public Guid? MusicBrainzId { get; set; }
    public int? DiscogsId { get; set; }

    public List<ReleaseArtist> Releases { get; set; } = [];
}
