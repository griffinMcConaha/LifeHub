namespace LifeHub.Core.MediaVault.Entities;

public class Genre
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public List<ReleaseGenre> Releases { get; set; } = [];
}

public class ReleaseGenre
{
    public int ReleaseId { get; set; }
    public Release? Release { get; set; }
    public int GenreId { get; set; }
    public Genre? Genre { get; set; }
}
