using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using LifeHub.Infrastructure.Data;

namespace LifeHub.Infrastructure.Identity;

/// <summary>
/// LifeHub has exactly one account. On first run (no users yet) a one-time setup code is
/// generated and written to the server log; /setup asks for it before creating the owner,
/// so nobody who merely reaches the site first can claim it.
/// </summary>
public sealed partial class OwnerAccountService(IDbContextFactory<LifeHubDbContext> dbFactory, ILogger<OwnerAccountService> logger)
{
    private readonly Lock _gate = new();
    private string? _setupCode;

    public async Task<bool> OwnerExistsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.Users.AnyAsync(cancellationToken);
    }

    /// <summary>Creates (once) and logs the setup code. Call at startup when no owner exists.</summary>
    public void EnsureSetupCode()
    {
        lock (_gate)
        {
            if (_setupCode is not null) return;
            _setupCode = Convert.ToHexString(RandomNumberGenerator.GetBytes(5));
            LogSetupCode(logger, _setupCode);
        }
    }

    public bool IsValidSetupCode(string? code)
    {
        lock (_gate)
        {
            return _setupCode is not null && code is not null
                && CryptographicOperations.FixedTimeEquals(
                    System.Text.Encoding.UTF8.GetBytes(_setupCode),
                    System.Text.Encoding.UTF8.GetBytes(code.Trim().ToUpperInvariant()));
        }
    }

    public async Task<IdentityResult> CreateOwnerAsync(UserManager<IdentityUser> users, string email, string password)
    {
        if (await OwnerExistsAsync()) return IdentityResult.Failed(new IdentityError { Description = "The owner account already exists." });
        var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true, LockoutEnabled = false };
        var result = await users.CreateAsync(user, password);
        if (result.Succeeded)
        {
            lock (_gate) _setupCode = null;
        }
        return result;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "\n\n  LifeHub first-run setup: open /setup and enter this code: {Code}\n")]
    private static partial void LogSetupCode(ILogger logger, string code);
}
