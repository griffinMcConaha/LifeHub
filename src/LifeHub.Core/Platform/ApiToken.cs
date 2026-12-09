namespace LifeHub.Core.Platform;

/// <summary>A revocable token for iPhone Shortcuts. Only a SHA-256 hash is stored.</summary>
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

    public bool IsActive => RevokedAt is null;
}
