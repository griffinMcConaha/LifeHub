using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.MediaVault.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LifeHub.Web.Startup;

/// <summary>A small API for iPhone Shortcuts: what to play, find a record, log a play.</summary>
public static class ApiEndpoints
{
    public sealed record MusicItem(int ReleaseId, string Title, string Artist, string? LastPlayed);
    public sealed record PickResponse(int ReleaseId, string Title, string Artist, string Reason);
    public sealed record LogPlayRequest(int? ReleaseId, string? Title, PlaySource? Source);
    public sealed record LogPlayResponse(int PlayId, int ReleaseId, string Title, string Artist);

    public static readonly AuthorizationPolicy Policy = new AuthorizationPolicyBuilder(ApiTokenAuthenticationHandler.SchemeName)
        .RequireAuthenticatedUser()
        .Build();

    public static IEndpointRouteBuilder MapLifeHubApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/v1").RequireAuthorization(Policy).DisableAntiforgery();

        api.MapGet("/pick", async ([FromServices] LibraryQueries queries, [FromServices] TimeProvider clock, CancellationToken ct) =>
        {
            var snapshot = await queries.LoadAsync(ct);
            var pick = TonightsPick.Choose(snapshot.Tiles, clock.GetLocalNow().DateTime);
            return pick is null
                ? Results.NotFound(new { error = "No music in the library yet." })
                : Results.Ok(new PickResponse(pick.Tile.Primary.Id, pick.Tile.Primary.Title, pick.Tile.Primary.ArtistDisplay, pick.Reason));
        });

        api.MapGet("/music", async (string? q, [FromServices] LibraryQueries queries, CancellationToken ct) =>
        {
            var snapshot = await queries.LoadAsync(ct);
            return Results.Ok(PlayedThisList.Order(snapshot.Tiles, null, q, limit: 25).Select(ToItem));
        });

        api.MapPost("/plays", async (LogPlayRequest body, [FromServices] LibraryQueries queries, [FromServices] LibraryEditor editor, CancellationToken ct) =>
        {
            var snapshot = await queries.LoadAsync(ct);
            var music = snapshot.Tiles.Where(t => t.Primary.MediaType == MediaType.Music).ToList();
            LibraryTile? tile;
            if (body.ReleaseId is { } id)
            {
                tile = music.FirstOrDefault(t => t.Releases.Any(r => r.Id == id));
            }
            else if (!string.IsNullOrWhiteSpace(body.Title))
            {
                var matches = PlayedThisList.Order(music, null, body.Title, limit: 2);
                // Shortcuts can't show a picker mid-request: only an unambiguous match is logged.
                if (matches.Count > 1 && !string.Equals(matches[0].Primary.Title, body.Title.Trim(), StringComparison.CurrentCultureIgnoreCase))
                {
                    return Results.Conflict(new { error = "More than one record matches. Send releaseId instead.", matches = matches.Select(ToItem) });
                }
                tile = matches.FirstOrDefault();
            }
            else
            {
                return Results.BadRequest(new { error = "Send releaseId or title." });
            }
            if (tile is null) return Results.NotFound(new { error = "No record matches." });

            var release = body.ReleaseId is { } rid ? tile.Releases.First(r => r.Id == rid) : tile.Primary;
            var copy = release.Copies.OrderBy(c => c.AddedAt).FirstOrDefault();
            var source = body.Source is PlaySource.NfcTag ? PlaySource.NfcTag : PlaySource.Shortcut;
            var playId = await editor.LogPlayAsync(release.Id, copy?.Id, source, cancellationToken: ct);
            return Results.Ok(new LogPlayResponse(playId, release.Id, release.Title, release.ArtistDisplay));
        });

        return endpoints;
    }

    private static MusicItem ToItem(LibraryTile t) => new(
        t.Primary.Id, t.Primary.Title, t.Primary.ArtistDisplay,
        t.Plays.LastPlayedAt?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
}
