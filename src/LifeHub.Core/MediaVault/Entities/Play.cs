namespace LifeHub.Core.MediaVault.Entities;

public class Play
{
    public int Id { get; set; }
    public int ReleaseId { get; set; }
    public Release? Release { get; set; }
    public int? CopyId { get; set; }
    public Copy? Copy { get; set; }
    public DateTime PlayedAt { get; set; }
    public PlaySource Source { get; set; } = PlaySource.Manual;

    /// <summary>How long a session lasted, for games: logged by hand, or that day's Steam time.</summary>
    public int? Minutes { get; set; }
}

public class FavoriteTrack
{
    public int TrackId { get; set; }
    public Track? Track { get; set; }
}
