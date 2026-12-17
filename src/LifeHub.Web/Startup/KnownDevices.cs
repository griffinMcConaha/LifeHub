using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

namespace LifeHub.Web.Startup;

/// <summary>
/// Remembers browsers the owner has signed in on, so a flood of wrong passwords from elsewhere
/// never pauses them (decision 065). The cookie is signed and encrypted with the app's key ring
/// and carries the account's security stamp, so changing the password or signing out everywhere
/// makes every remembered device a stranger again (this one is remembered again after a change).
/// </summary>
public sealed class KnownDevices(IDataProtectionProvider protection, IWebHostEnvironment environment)
{
    public const string CookieName = "lifehub.device";
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(180);

    private readonly ITimeLimitedDataProtector _protector =
        protection.CreateProtector("LifeHub.KnownDevice.v1").ToTimeLimitedDataProtector();

    public async Task RememberAsync(HttpContext http, UserManager<IdentityUser> users, IdentityUser user)
    {
        var payload = await users.GetUserIdAsync(user) + "\n" + await users.GetSecurityStampAsync(user);
        http.Response.Cookies.Append(CookieName, _protector.Protect(payload, Lifetime), DeviceCookie());
    }

    public async Task<bool> IsKnownAsync(HttpContext http, UserManager<IdentityUser> users)
    {
        if (!http.Request.Cookies.TryGetValue(CookieName, out var value) || string.IsNullOrEmpty(value)) return false;
        string payload;
        try
        {
            payload = _protector.Unprotect(value);
        }
        catch (CryptographicException)
        {
            return false; // expired, tampered with, or from another key ring
        }
        var parts = payload.Split('\n');
        if (parts.Length != 2) return false;
        var user = await users.FindByIdAsync(parts[0]);
        return user is not null && string.Equals(await users.GetSecurityStampAsync(user), parts[1], StringComparison.Ordinal);
    }

    public void Forget(HttpContext http) => http.Response.Cookies.Delete(CookieName, DeviceCookie());

    private CookieOptions DeviceCookie() => new()
    {
        HttpOnly = true,
        // Production is HTTPS-only behind Caddy; local `dotnet run` on http still works.
        Secure = !environment.IsDevelopment(),
        SameSite = SameSiteMode.Strict,
        // Only the sign-in and account pages read it.
        Path = "/account",
        MaxAge = Lifetime,
        IsEssential = true,
    };
}
