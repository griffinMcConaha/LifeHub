namespace LifeHub.Infrastructure.Options;

public enum DatabaseProvider
{
    Sqlite,
    Postgres,
}

/// <summary>App-level settings bound from the "LifeHub" configuration section.</summary>
public sealed class LifeHubOptions
{
    public const string SectionName = "LifeHub";

    /// <summary>Sqlite in development, Postgres in production.</summary>
    public DatabaseProvider Database { get; set; } = DatabaseProvider.Sqlite;

    /// <summary>Where covers, photos, data-protection keys and the backup trigger live. Relative paths resolve against the content root.</summary>
    public string StoragePath { get; set; } = "storage";

    /// <summary>Demo mode: sample data only, fake external clients, nightly reset. Also set by LIFEHUB_DEMO=true.</summary>
    public bool Demo { get; set; }

    /// <summary>"Fake" uses offline fixture clients for MusicBrainz, Cover Art Archive and Discogs; "Real" calls the APIs.</summary>
    public string ExternalClients { get; set; } = "Fake";

    public bool UseFakeClients => Demo || string.Equals(ExternalClients, "Fake", StringComparison.OrdinalIgnoreCase);
}
