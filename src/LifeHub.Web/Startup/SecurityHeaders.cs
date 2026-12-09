namespace LifeHub.Web.Startup;

/// <summary>
/// The same headers Caddy sets, applied by the app too, so a stack run without Caddy (or behind a
/// different proxy) is not left without them. An endpoint that sets its own CSP keeps it.
/// </summary>
public static class SecurityHeaders
{
    // MudBlazor injects theme <style> blocks, hence 'unsafe-inline' for styles only.
    // The Blazor circuit's WebSocket is named explicitly: older Safari does not count wss: as 'self'.
    public static string ContentSecurityPolicy(HostString host) =>
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; " +
        $"font-src 'self'; connect-src 'self' wss://{host.ToUriComponent()}; frame-ancestors 'none'; base-uri 'self'; form-action 'self'; object-src 'none'";

    public static IApplicationBuilder UseLifeHubSecurityHeaders(this IApplicationBuilder app, bool development) =>
        app.Use((http, next) =>
        {
            http.Response.OnStarting(() =>
            {
                var headers = http.Response.Headers;
                headers.XContentTypeOptions = "nosniff";
                headers.XFrameOptions = "DENY";
                headers["Referrer-Policy"] = "no-referrer";
                headers["Cross-Origin-Opener-Policy"] = "same-origin";
                headers["Permissions-Policy"] = "camera=(self), microphone=(), geolocation=(), payment=(), usb=()";
                // Development tooling (hot reload, browser refresh) injects scripts; keep CSP to real deployments.
                if (!development && string.IsNullOrEmpty(headers.ContentSecurityPolicy))
                {
                    headers.ContentSecurityPolicy = ContentSecurityPolicy(http.Request.Host);
                }
                return Task.CompletedTask;
            });
            return next(http);
        });
}
