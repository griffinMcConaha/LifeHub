namespace LifeHub.Core.Platform;

/// <summary>Owner-editable settings stored as key/value pairs (collection target, toggles…).</summary>
public class AppSetting
{
    public required string Key { get; set; }
    public required string Value { get; set; }
}

public static class SettingKeys
{
    public const string CollectionTarget = "mediavault.collectionTarget";
    public const string PushToDiscogs = "mediavault.pushToDiscogs";
    public const string SampleDataRemoved = "mediavault.sampleDataRemoved";
    public const string PriceRefreshLastRun = "mediavault.priceRefreshLastRun";
    public const string PriceRefreshStatus = "mediavault.priceRefreshStatus";
    public const string BackupRequestedAt = "platform.backupRequestedAt";
    /// <summary>Where the weather forecast is for, rounded to a tenth of a degree.</summary>
    public const string WeatherArea = "closet.weatherArea";

    // Spotify and Steam (decision 041). The refresh token is encrypted with ASP.NET Data Protection.
    public const string SpotifyRefreshToken = "streaming.spotify.refreshToken";
    public const string SpotifyAccountName = "streaming.spotify.accountName";
    public const string SpotifyConnectedAt = "streaming.spotify.connectedAt";
    public const string SpotifyLastSync = "streaming.spotify.lastSync";
    public const string SpotifyStatus = "streaming.spotify.status";
    public const string SteamLastSync = "streaming.steam.lastSync";
    public const string SteamStatus = "streaming.steam.status";
}
