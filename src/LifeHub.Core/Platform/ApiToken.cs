namespace LifeHub.Core.Platform;

/// <summary>What a token opens. Each kind works only where it belongs.</summary>
public enum ApiTokenScope
{
    /// <summary>The iPhone Shortcuts API (/api/v1): reads and small writes.</summary>
    Shortcuts = 0,
    /// <summary>A read-only calendar feed link (/feeds/calendar/…). Opens nothing else.</summary>
    CalendarFeed = 1,
}

/// <summary>A revocable token for iPhone Shortcuts or a calendar feed. Only a SHA-256 hash is stored.</summary>
public class ApiToken
{
    public int Id { get; set; }
    public required string Name { get; set; }
    /// <summary>First characters of the token, shown so you can tell tokens apart.</summary>
    public required string Prefix { get; set; }
    public required string Hash { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastUsedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public ApiTokenScope Scope { get; set; } = ApiTokenScope.Shortcuts;

    public bool IsActive => RevokedAt is null;
}
