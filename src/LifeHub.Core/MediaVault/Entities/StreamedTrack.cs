namespace LifeHub.Core.MediaVault.Entities;

/// <summary>
/// One track Spotify reports as played, stored as reported. Tracks from one album in one
/// sitting become an album listen (<see cref="Services.AlbumListens"/>); a listen of a record on
/// the shelf is also logged as a <see cref="Play"/> with source Spotify.
/// </summary>
public class StreamedTrack
{
    public int Id { get; set; }
    /// <summary>UTC, as Spotify reports it (when the track finished).</summary>
    public DateTime PlayedAt { get; set; }
    public required string SpotifyTrackId { get; set; }
    public required string TrackName { get; set; }
    public required string AlbumName { get; set; }
    public string? SpotifyAlbumId { get; set; }
    /// <summary>The album's main artist (Spotify's first album artist).</summary>
    public required string ArtistName { get; set; }
    public int DurationMs { get; set; }
    /// <summary>Tracks on the album, when Spotify says; decides how much of it makes a listen.</summary>
    public int? AlbumTrackCount { get; set; }
    /// <summary>The album play this track was counted towards, once its sitting has been judged.</summary>
    public int? PlayId { get; set; }
    /// <summary>True once the sitting was judged (a listen or not), so it is never judged again.</summary>
    public bool Counted { get; set; }
}

/// <summary>
/// Steam's total playtime for one game, kept only when it changes (plus a first baseline),
/// one row per game per local day. Minutes played on a day are the difference from the row before.
/// </summary>
public class GamePlaytime
{
    public int Id { get; set; }
    public int SteamAppId { get; set; }
    public required string Name { get; set; }
    public DateOnly Date { get; set; }
    public int TotalMinutes { get; set; }
    /// <summary>The play logged for a game on the shelf, when the day counted (decision 041).</summary>
    public int? PlayId { get; set; }
}

/// <summary>Spotify's "top" lists cover three spans, as Spotify names them.</summary>
public enum SpotifyTimeRange
{
    /// <summary>About the last four weeks.</summary>
    ShortTerm,
    /// <summary>About the last six months.</summary>
    MediumTerm,
    /// <summary>Roughly all time (about a year and more).</summary>
    LongTerm,
}

public enum SpotifyTopKind
{
    Artist,
    Track,
}

/// <summary>
/// One entry in Spotify's top artists or top tracks for a span, as last synced. Each sync
/// replaces the whole list for that kind and span, so this is always Spotify's current view.
/// </summary>
public class SpotifyTopItem
{
    public int Id { get; set; }
    public SpotifyTopKind Kind { get; set; }
    public SpotifyTimeRange Range { get; set; }
    /// <summary>1 is the top.</summary>
    public int Rank { get; set; }
    public required string SpotifyId { get; set; }
    /// <summary>The artist's or the track's name.</summary>
    public required string Name { get; set; }
    /// <summary>Tracks only: the main artist.</summary>
    public string? ArtistName { get; set; }
    /// <summary>Tracks only: the album it's from.</summary>
    public string? AlbumName { get; set; }
    /// <summary>Artists only: Spotify's genres, comma-separated.</summary>
    public string? Genres { get; set; }
    public DateTime SyncedAt { get; set; }
}

/// <summary>An album in the owner's Spotify library ("Your Library → Albums"), as last synced.</summary>
public class SpotifySavedAlbum
{
    public int Id { get; set; }
    public required string SpotifyAlbumId { get; set; }
    public required string Name { get; set; }
    public required string ArtistName { get; set; }
    public int? Year { get; set; }
    public int TrackCount { get; set; }
    /// <summary>When it was saved on Spotify (UTC).</summary>
    public DateTime SavedAt { get; set; }
}
