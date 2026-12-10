namespace LifeHub.Infrastructure.MediaVault.External;

/// <summary>"MusicBrainz" section. The contact goes in the User-Agent, as MusicBrainz asks of API clients.</summary>
public sealed class MusicBrainzOptions
{
    public const string SectionName = "MusicBrainz";
    public string? ContactEmail { get; set; }
}

/// <summary>"Discogs" section. The token is a server-side secret: never logged, never sent to the browser.</summary>
public sealed class DiscogsOptions
{
    public const string SectionName = "Discogs";
    public string? Username { get; set; }
    public string? Token { get; set; }
}

/// <summary>"Tmdb" section. The API read access token is a server-side secret, like the Discogs token.</summary>
public sealed class TmdbOptions
{
    public const string SectionName = "Tmdb";
    public string? Token { get; set; }
}

internal static class UserAgent
{
    public const string Product = "LifeHub/1.0";

    public static string For(string? contact) =>
        string.IsNullOrWhiteSpace(contact) ? $"{Product} (self-hosted)" : $"{Product} ( {contact.Trim()} )";
}
