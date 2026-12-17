using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace LifeHub.Web.Startup;

/// <summary>
/// Slows down password guessing (on top of the account lockout, which only protects an account
/// that exists) and runaway Shortcuts. Limits are per client address; behind Caddy that's the
/// real address from X-Forwarded-For.
/// </summary>
public static class RateLimiting
{
    public const int SignInPostsPerMinute = 10;
    public const int ApiCallsPerMinute = 120;
    /// <summary>Calendar apps poll every few minutes at most; anything faster is guessing at links.</summary>
    public const int FeedFetchesPerMinute = 30;

    // The password change asks for the current password, so it is guessing too.
    private static readonly string[] SignInPaths = ["/account/login", "/setup", "/account/password"];

    public static IServiceCollection AddLifeHubRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
            {
                var who = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                var path = http.Request.Path;
                if (HttpMethods.IsPost(http.Request.Method) && IsSignInPath(path))
                    return RateLimitPartition.GetFixedWindowLimiter("signin:" + who, _ => Window(SignInPostsPerMinute));
                if (path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
                    return RateLimitPartition.GetFixedWindowLimiter("api:" + who, _ => Window(ApiCallsPerMinute));
                if (path.StartsWithSegments("/feeds", StringComparison.OrdinalIgnoreCase))
                    return RateLimitPartition.GetFixedWindowLimiter("feeds:" + who, _ => Window(FeedFetchesPerMinute));
                return RateLimitPartition.GetNoLimiter("none");
            });
            o.OnRejected = async (context, ct) =>
            {
                var response = context.HttpContext.Response;
                var seconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry) ? (int)Math.Ceiling(retry.TotalSeconds) : 60;
                response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
                if (context.HttpContext.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
                {
                    await response.WriteAsJsonAsync(new { error = $"Too many requests. Try again in {seconds} seconds." }, ct);
                    return;
                }
                // A plain page with a body, so the status-code pages don't swap in "not found".
                response.ContentType = "text/html; charset=utf-8";
                await response.WriteAsync($$"""
                    <!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
                    <title>Too many attempts · LifeHub</title>
                    <style>body{font:16px/1.5 system-ui,sans-serif;background:#0f141b;color:#e8edf3;display:grid;place-items:center;min-height:100vh;margin:0}main{max-width:32rem;padding:24px}a{color:#9cc3ff}</style>
                    </head><body><main><h1>Too many attempts</h1><p>For safety, sign-in is paused for a moment. Wait {{seconds}} seconds, then <a href="/account/login">try again</a>.</p></main></body></html>
                    """, ct);
            };
        });
        return services;
    }

    /// <summary>
    /// Routing treats "/account/login/" (and any casing) as the sign-in page, so the limit has to
    /// as well; an exact match let a trailing slash skip it.
    /// </summary>
    internal static bool IsSignInPath(PathString path) =>
        SignInPaths.Any(p => path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase));

    private static FixedWindowRateLimiterOptions Window(int permits) => new()
    {
        PermitLimit = permits,
        Window = TimeSpan.FromMinutes(1),
        QueueLimit = 0,
        AutoReplenishment = true,
    };
}
