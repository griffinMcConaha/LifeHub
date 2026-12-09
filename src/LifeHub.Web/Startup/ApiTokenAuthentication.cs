using System.Security.Claims;
using System.Text.Encodings.Web;
using LifeHub.Infrastructure.Options;
using LifeHub.Infrastructure.Platform;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace LifeHub.Web.Startup;

/// <summary>
/// "Authorization: Bearer lh_…" for iPhone Shortcuts. Used only by /api, never alongside the
/// sign-in cookie, so a browser session can't be ridden into the API (no CSRF surface) and a
/// token can't open the web app. Turned off in demo mode.
/// </summary>
public sealed class ApiTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ApiTokens tokens,
    IOptions<LifeHubOptions> lifeHub) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "ApiToken";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (lifeHub.Value.Demo) return AuthenticateResult.NoResult();
        var header = Request.Headers.Authorization.ToString();
        const string bearer = "Bearer ";
        if (!header.StartsWith(bearer, StringComparison.OrdinalIgnoreCase)) return AuthenticateResult.NoResult();

        var token = await tokens.ValidateAsync(header[bearer.Length..].Trim(), Context.RequestAborted);
        if (token is null) return AuthenticateResult.Fail("Unknown or revoked token.");

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, token.Name), new Claim("lifehub:token", token.Id.ToString(System.Globalization.CultureInfo.InvariantCulture))],
            SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = "Bearer realm=\"LifeHub\"";
        return Task.CompletedTask;
    }
}
