using LifeHub.Infrastructure.Options;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace LifeHub.Web.Startup;

/// <summary>
/// Settings › Account (decision 067): change the password and sign out everywhere. Plain form
/// posts rather than circuit events, because both have to write the sign-in cookie.
/// </summary>
public static class AccountEndpoints
{
    public const string PasswordPath = "/account/password";
    public const string SignOutEverywherePath = "/account/sign-out-everywhere";

    public static IEndpointRouteBuilder MapLifeHubAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost(PasswordPath, ChangePasswordAsync).ExcludeFromDescription();
        endpoints.MapPost(SignOutEverywherePath, SignOutEverywhereAsync).ExcludeFromDescription();
        return endpoints;
    }

    private static async Task<IResult> ChangePasswordAsync(HttpContext http,
        [FromServices] IAntiforgery antiforgery, [FromServices] UserManager<IdentityUser> users,
        [FromServices] SignInManager<IdentityUser> signIn, [FromServices] KnownDevices devices,
        [FromServices] IOptions<LifeHubOptions> options)
    {
        // A plain POST isn't checked by the antiforgery middleware on its own (see /account/logout).
        if (!await antiforgery.IsRequestValidAsync(http)) return Results.BadRequest();
        // The demo's password is printed on its sign-in page and shared by every visitor.
        if (options.Value.Demo) return Done("demo");
        var user = await users.GetUserAsync(http.User);
        if (user is null) return Results.LocalRedirect("/account/login");

        var form = await http.Request.ReadFormAsync();
        var current = form["current"].ToString();
        var next = form["new"].ToString();
        if (!string.Equals(next, form["confirm"].ToString(), StringComparison.Ordinal)) return Done("mismatch");
        if (next.Length < users.Options.Password.RequiredLength) return Done("short");
        if (string.Equals(next, current, StringComparison.Ordinal)) return Done("same");

        // Changing the password changes the security stamp, which signs out every other device.
        var result = await users.ChangePasswordAsync(user, current, next);
        if (!result.Succeeded)
            return Done(result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch)) ? "wrong" : "invalid");

        // This browser stays signed in and remembered, under the new stamp.
        await signIn.RefreshSignInAsync(user);
        await devices.RememberAsync(http, users, user);
        return Done("changed");
    }

    private static async Task<IResult> SignOutEverywhereAsync(HttpContext http,
        [FromServices] IAntiforgery antiforgery, [FromServices] UserManager<IdentityUser> users,
        [FromServices] SignInManager<IdentityUser> signIn, [FromServices] KnownDevices devices,
        [FromServices] IOptions<LifeHubOptions> options)
    {
        if (!await antiforgery.IsRequestValidAsync(http)) return Results.BadRequest();
        // In the demo this would sign out every visitor.
        if (options.Value.Demo) return Done("demo");
        if (await users.GetUserAsync(http.User) is { } user)
        {
            // A new stamp: every sign-in cookie and remembered device made before now stops working.
            // Shortcuts tokens and calendar links are separate and keep working.
            await users.UpdateSecurityStampAsync(user);
        }
        await signIn.SignOutAsync();
        devices.Forget(http);
        return Results.LocalRedirect("/account/login?signedOut=everywhere");
    }

    private static IResult Done(string outcome) => Results.LocalRedirect("/settings/account?result=" + outcome);
}
