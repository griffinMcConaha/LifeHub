using System.Security.Cryptography;
using System.Text;
using LifeHub.Core.Platform;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.Platform;

/// <summary>A freshly made token. The plain text exists only here and is shown once.</summary>
public sealed record NewApiToken(ApiToken Token, string PlainText);

/// <summary>
/// Revocable tokens for iPhone Shortcuts. Only a SHA-256 hash is stored, so a database leak
/// doesn't leak working tokens. Tokens are 256 random bits, so a fast hash is enough.
/// </summary>
public sealed class ApiTokens(IDbContextFactory<LifeHubDbContext> dbFactory, TimeProvider clock)
{
    public const string PlainPrefix = "lh_";
    public const string FeedPrefix = "lhcal_";

    public static string PrefixFor(ApiTokenScope scope) => scope == ApiTokenScope.CalendarFeed ? FeedPrefix : PlainPrefix;

    public async Task<NewApiToken> CreateAsync(string name, CancellationToken cancellationToken = default) =>
        await CreateAsync(name, ApiTokenScope.Shortcuts, cancellationToken);

    public async Task<NewApiToken> CreateAsync(string name, ApiTokenScope scope, CancellationToken cancellationToken = default)
    {
        var trimmed = string.IsNullOrWhiteSpace(name) ? (scope == ApiTokenScope.CalendarFeed ? "Calendar" : "Shortcuts") : name.Trim();
        if (trimmed.Length > 60) trimmed = trimmed[..60];
        var prefix = PrefixFor(scope);
        var plain = prefix + Base64Url(RandomNumberGenerator.GetBytes(32));
        var token = new ApiToken
        {
            Name = trimmed,
            Prefix = plain[..(prefix.Length + 4)],
            Hash = Hash(plain),
            CreatedAt = clock.GetUtcNow().UtcDateTime,
            Scope = scope,
        };
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        db.ApiTokens.Add(token);
        await db.SaveChangesAsync(cancellationToken);
        return new NewApiToken(token, plain);
    }

    public Task<IReadOnlyList<ApiToken>> ListAsync(CancellationToken cancellationToken = default) =>
        ListAsync(ApiTokenScope.Shortcuts, cancellationToken);

    public async Task<IReadOnlyList<ApiToken>> ListAsync(ApiTokenScope scope, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.ApiTokens.Where(t => t.Scope == scope).OrderByDescending(t => t.CreatedAt).AsNoTracking().ToListAsync(cancellationToken);
    }

    public async Task RevokeAsync(int id, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        await db.ApiTokens.Where(t => t.Id == id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);
    }

    /// <summary>Returns the active token matching <paramref name="plain"/> and stamps its last use; null otherwise.</summary>
    public Task<ApiToken?> ValidateAsync(string? plain, CancellationToken cancellationToken = default) =>
        ValidateAsync(plain, ApiTokenScope.Shortcuts, cancellationToken);

    /// <summary>As above, for one kind of token only: a feed link never opens the API, and the other way round.</summary>
    public async Task<ApiToken?> ValidateAsync(string? plain, ApiTokenScope scope, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(plain) || !plain.StartsWith(PrefixFor(scope), StringComparison.Ordinal) || plain.Length > 100) return null;
        var hash = Hash(plain);
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var token = await db.ApiTokens.FirstOrDefaultAsync(t => t.Hash == hash, cancellationToken);
        if (token is null || !token.IsActive || token.Scope != scope) return null;
        // The lookup is by hash; compare again in constant time so timing says nothing about near misses.
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(token.Hash), Encoding.ASCII.GetBytes(hash))) return null;
        token.LastUsedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);
        return token;
    }

    public static string Hash(string plain) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(plain)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
