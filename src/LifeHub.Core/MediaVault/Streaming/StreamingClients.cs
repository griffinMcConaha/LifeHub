using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Core.MediaVault.Streaming;

/// <summary>Tokens from Spotify's authorization-code flow. The refresh token is the long-lived secret.</summary>
public sealed record SpotifyTokens(string AccessToken, string? RefreshToken, DateTime ExpiresAtUtc);

/// <summary>One recently played track, as Spotify reports it.</summary>
public sealed record SpotifyPlayedTrack(
    DateTime PlayedAtUtc, string TrackId, string TrackName, int DurationMs,
    string? AlbumId, string AlbumName, int? AlbumTrackCount, string ArtistName);

/// <summary>One entry in a top-artists or top-tracks list, rank 1 first.</summary>
public sealed record SpotifyTopEntry(int Rank, string Id, string Name, string? ArtistName, string? AlbumName, IReadOnlyList<string> Genres);

public sealed record SpotifySavedAlbumEntry(string AlbumId, string Name, string ArtistName, int? Year, int TrackCount, DateTime SavedAtUtc);

/// <summary>
/// Spotify Web API for one owner (decision 041). Stateless: the caller keeps the tokens.
/// Scopes: user-read-recently-played, user-top-read, user-library-read, user-read-private.
/// </summary>
public interface ISpotifyClient
{
    /// <summary>False until a Spotify app's client id and secret are configured.</summary>
    bool IsConfigured { get; }

    /// <summary>Where to send the owner to approve LifeHub.</summary>
    Uri AuthorizeUrl(string state, Uri redirectUri);

    Task<SpotifyTokens> ExchangeCodeAsync(string code, Uri redirectUri, CancellationToken cancellationToken);

    Task<SpotifyTokens> RefreshAsync(string refreshToken, CancellationToken cancellationToken);

    /// <summary>The account's display name, to show which account is connected.</summary>
    Task<string?> DisplayNameAsync(string accessToken, CancellationToken cancellationToken);

    /// <summary>Up to the last 50 tracks played (Spotify keeps no more), newest first, after the given time if any.</summary>
    Task<IReadOnlyList<SpotifyPlayedTrack>> RecentlyPlayedAsync(string accessToken, DateTime? afterUtc, CancellationToken cancellationToken);

    /// <summary>Top 50 artists or tracks for one span.</summary>
    Task<IReadOnlyList<SpotifyTopEntry>> TopAsync(string accessToken, SpotifyTopKind kind, SpotifyTimeRange range, CancellationToken cancellationToken);

    /// <summary>The saved albums in the owner's library, newest first, up to <paramref name="max"/>.</summary>
    Task<IReadOnlyList<SpotifySavedAlbumEntry>> SavedAlbumsAsync(string accessToken, int max, CancellationToken cancellationToken);
}

/// <summary>A game in the Steam library with its total playtime.</summary>
public sealed record SteamOwnedGame(int AppId, string Name, int TotalMinutes, DateTime? LastPlayedUtc);

/// <summary>Steam Web API for one account: a Web API key and the account's SteamID64 (decision 041).</summary>
public interface ISteamClient
{
    bool IsConfigured { get; }

    /// <summary>Every game the account owns, with total minutes. Empty when the profile's game details aren't public.</summary>
    Task<IReadOnlyList<SteamOwnedGame>> OwnedGamesAsync(CancellationToken cancellationToken);
}
