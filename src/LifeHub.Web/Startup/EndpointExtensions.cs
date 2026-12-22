using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using LifeHub.Core.MediaVault.Storage;
using Microsoft.AspNetCore.Mvc;
using LifeHub.Core.MediaVault.Export;
using LifeHub.Infrastructure.MediaVault.Library;

namespace LifeHub.Web.Startup;

public static class EndpointExtensions
{
    public static IEndpointRouteBuilder MapLifeHubEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/healthz", () => Results.Text("ok")).AllowAnonymous().ExcludeFromDescription();

        // A plain POST with no form binding is not checked by the antiforgery middleware on its own,
        // so check the token here: another site must not be able to sign the owner out.
        endpoints.MapPost("/account/logout", async (HttpContext http, [FromServices] IAntiforgery antiforgery, [FromServices] SignInManager<IdentityUser> signIn) =>
        {
            if (!await antiforgery.IsRequestValidAsync(http)) return Results.BadRequest();
            await signIn.SignOutAsync();
            return Results.LocalRedirect("/account/login");
        });

        // Covers and photos come from our own storage, behind sign-in like everything else.
        endpoints.MapGet("/media-files/{**path}", (string path, string? size, HttpContext http, [FromServices] IMediaStorage storage) =>
        {
            var file = storage.Open(path, thumbnail: size == "thumb");
            if (file is null) return Results.NotFound();
            // File names are unique per upload, so a cached copy never goes stale. Private: personal data.
            http.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            // SVG can carry script; sandbox it in case someone opens it directly.
            http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; sandbox";
            return Results.Stream(file.Value.Content, file.Value.ContentType);
        }).ExcludeFromDescription();

        // Collection stickers (decision 064): the sticker holds only /t/{code}. Sign-in covers this
        // like everything else, and the sign-in page brings you back here afterwards. A code that
        // isn't set up opens the NFC tags page, ready to say what it should open.
        endpoints.MapGet(LifeHub.Web.MediaVault.CollectionLinks.TagPrefix + "{code}", async (string code, HttpContext http, [FromServices] CollectionTagService tags, CancellationToken ct) =>
        {
            if (!LifeHub.Core.MediaVault.Entities.CollectionTag.IsValidCode(code)) return Results.NotFound();
            var tag = await tags.TapAsync(code, ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.LocalRedirect(tag is null
                ? LifeHub.Web.MediaVault.CollectionLinks.SetUp(LifeHub.Core.MediaVault.Entities.CollectionTag.NormalizeCode(code))
                : LifeHub.Web.MediaVault.CollectionLinks.For(tag.Collection));
        }).ExcludeFromDescription();

        // Spotify connect (decision 041): behind sign-in like everything else. The state is signed
        // and expires in 10 minutes, so a callback can't be forged or replayed later.
        endpoints.MapGet("/settings/spotify/connect", (HttpContext http, [FromServices] LifeHub.Infrastructure.MediaVault.Streaming.SpotifyAccount account,
            [FromServices] LifeHub.Core.MediaVault.Streaming.ISpotifyClient spotify, [FromServices] IOptions<LifeHub.Infrastructure.Options.LifeHubOptions> options,
            [FromServices] IOptions<LifeHub.Infrastructure.MediaVault.External.SpotifyOptions> spotifyOptions,
            [FromServices] IOptions<LifeHub.Infrastructure.Insights.Delivery.ReminderDeliveryOptions> delivery) =>
        {
            if (options.Value.Demo || !spotify.IsConfigured) return Results.LocalRedirect("/settings/streaming");
            var redirect = SpotifyRedirect(http, spotifyOptions.Value, delivery.Value);
            return Results.Redirect(spotify.AuthorizeUrl(account.CreateState(), redirect).ToString());
        }).ExcludeFromDescription();

        endpoints.MapGet("/settings/spotify/callback", async (HttpContext http, string? code, string? state, string? error,
            [FromServices] LifeHub.Infrastructure.MediaVault.Streaming.SpotifyAccount account,
            [FromServices] LifeHub.Infrastructure.MediaVault.Streaming.StreamingSync sync,
            [FromServices] IOptions<LifeHub.Infrastructure.Options.LifeHubOptions> options,
            [FromServices] IOptions<LifeHub.Infrastructure.MediaVault.External.SpotifyOptions> spotifyOptions,
            [FromServices] IOptions<LifeHub.Infrastructure.Insights.Delivery.ReminderDeliveryOptions> delivery,
            [FromServices] ILoggerFactory logs, CancellationToken ct) =>
        {
            if (options.Value.Demo) return Results.LocalRedirect("/settings/streaming");
            if (!account.IsValidState(state)) return Results.LocalRedirect("/settings/streaming?spotify=expired");
            if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code)) return Results.LocalRedirect("/settings/streaming?spotify=declined");
            try
            {
                await account.ConnectAsync(code, SpotifyRedirect(http, spotifyOptions.Value, delivery.Value), ct);
            }
            catch (Exception ex) when (ex is LifeHub.Infrastructure.MediaVault.External.SpotifyApiException or HttpRequestException)
            {
                logs.CreateLogger("Spotify").LogWarning(ex, "Spotify connect failed");
                return Results.LocalRedirect("/settings/streaming?spotify=failed");
            }
            // The first sync runs in the background so the owner isn't kept waiting.
            _ = Task.Run(() => sync.SyncSpotifyAsync(CancellationToken.None), CancellationToken.None);
            return Results.LocalRedirect("/settings/streaming?spotify=connected");
        }).ExcludeFromDescription();

        // Exports: behind sign-in (the fallback policy), never cached, downloaded as files.
        endpoints.MapGet("/export/mediavault.csv", async (HttpContext http, [FromServices] LibraryQueries queries, [FromServices] TimeProvider clock, CancellationToken ct) =>
        {
            var snapshot = await queries.LoadAsync(ct);
            var csv = CollectionCsv.Write(snapshot.Copies);
            http.Response.Headers.CacheControl = "no-store";
            var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv)).ToArray();
            return Results.File(bytes, "text/csv; charset=utf-8", $"mediavault-{Stamp(clock)}.csv");
        }).ExcludeFromDescription();

        endpoints.MapGet("/export/mediavault.json", async (HttpContext http, [FromServices] LibraryQueries queries, [FromServices] TimeProvider clock, CancellationToken ct) =>
        {
            var releases = await queries.LoadForExportAsync(ct);
            var favorites = await queries.FavoriteTrackIdsAsync(ct);
            var json = CollectionJson.Write(releases, favorites, clock.GetUtcNow().UtcDateTime);
            http.Response.Headers.CacheControl = "no-store";
            return Results.File(System.Text.Encoding.UTF8.GetBytes(json), "application/json; charset=utf-8", $"mediavault-{Stamp(clock)}.json");
        }).ExcludeFromDescription();

        // The calendar feed: no sign-in (calendar apps can't sign in), so the link itself is the key.
        // A feed token opens this and nothing else; an unknown, revoked or wrong-kind token is a plain 404.
        endpoints.MapGet("/feeds/calendar/{file}", async (string file, HttpContext http, [FromServices] LifeHub.Infrastructure.Platform.ApiTokens tokens,
            [FromServices] LifeHub.Infrastructure.Calendar.CalendarFeedService feed, [FromServices] IOptions<LifeHub.Infrastructure.Options.LifeHubOptions> options,
            [FromServices] IOptions<LifeHub.Infrastructure.Insights.Delivery.ReminderDeliveryOptions> delivery, CancellationToken ct) =>
        {
            if (options.Value.Demo || !file.EndsWith(".ics", StringComparison.OrdinalIgnoreCase)) return Results.NotFound();
            if (await tokens.ValidateAsync(file[..^4], LifeHub.Core.Platform.ApiTokenScope.CalendarFeed, ct) is null) return Results.NotFound();
            http.Response.Headers.CacheControl = "private, max-age=900";
            http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            var ics = await feed.WriteAsync(delivery.Value.PublicUrl, ct);
            return Results.Text(ics, "text/calendar; charset=utf-8");
        }).AllowAnonymous().ExcludeFromDescription();

        endpoints.MapGet("/export/lifeos.json", async (HttpContext http, [FromServices] LifeHub.Infrastructure.LifeOs.LifeOsService life, [FromServices] TimeProvider clock, CancellationToken ct) =>
        {
            var json = LifeHub.Core.LifeOs.LifeOsExport.Json(await life.ExportAsync(ct), clock.GetUtcNow().UtcDateTime);
            http.Response.Headers.CacheControl = "no-store";
            return Results.File(System.Text.Encoding.UTF8.GetBytes(json), "application/json; charset=utf-8", $"lifeos-{Stamp(clock)}.json");
        }).ExcludeFromDescription();

        endpoints.MapGet("/export/tasks.csv", async (HttpContext http, [FromServices] LifeHub.Infrastructure.LifeOs.LifeOsService life, [FromServices] TimeProvider clock, CancellationToken ct) =>
        {
            var csv = LifeHub.Core.LifeOs.LifeOsExport.TasksCsv((await life.ExportAsync(ct)).Tasks);
            http.Response.Headers.CacheControl = "no-store";
            var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv)).ToArray();
            return Results.File(bytes, "text/csv; charset=utf-8", $"tasks-{Stamp(clock)}.csv");
        }).ExcludeFromDescription();

        endpoints.MapGet("/export/closet.csv", async (HttpContext http, [FromServices] LifeHub.Infrastructure.Closet.ClosetService closet, [FromServices] LifeHub.Infrastructure.Closet.OutfitPlanner planner, [FromServices] TimeProvider clock, CancellationToken ct) =>
        {
            var csv = LifeHub.Core.Closet.ClosetCsv.Write(await closet.AllAsync(ct), await planner.LastWornAsync(DateOnly.MaxValue, ct));
            http.Response.Headers.CacheControl = "no-store";
            var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv)).ToArray();
            return Results.File(bytes, "text/csv; charset=utf-8", $"closet-{Stamp(clock)}.csv");
        }).ExcludeFromDescription();

        return endpoints;
    }

    private static string Stamp(TimeProvider clock) =>
        clock.GetLocalNow().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The callback address registered with the Spotify app: configured, else the public URL, else this request's host.</summary>
    internal static Uri SpotifyRedirect(HttpContext http, LifeHub.Infrastructure.MediaVault.External.SpotifyOptions spotify, LifeHub.Infrastructure.Insights.Delivery.ReminderDeliveryOptions delivery)
    {
        if (Uri.TryCreate(spotify.RedirectUri, UriKind.Absolute, out var configured)) return configured;
        var root = Uri.TryCreate(delivery.PublicUrl, UriKind.Absolute, out var publicUrl)
            ? publicUrl.GetLeftPart(UriPartial.Authority)
            : $"{http.Request.Scheme}://{http.Request.Host}";
        return new Uri(root.TrimEnd('/') + "/settings/spotify/callback");
    }
}
