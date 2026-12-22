using System.Globalization;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.MediaVault.Library;
using Microsoft.AspNetCore.Mvc;

namespace LifeHub.Web.Startup;

/// <summary>What to play, finding a record and logging a play.</summary>
public static partial class ApiEndpoints
{
    public sealed record MusicItem(int ReleaseId, string Title, string Artist, string? LastPlayed);
    public sealed record PickResponse(int ReleaseId, string Title, string Artist, string Reason);
    /// <summary>Minutes: how long a session lasted (games). MediaType: what a title search looks through (music when left out).</summary>
    public sealed record LogPlayRequest(int? ReleaseId, string? Title, PlaySource? Source, int? Minutes = null, MediaType? MediaType = null);
    /// <summary><c>AlreadyLogged</c>: an NFC tap within a few minutes of the last play of this record, so no new play was added.</summary>
    public sealed record LogPlayResponse(int PlayId, int ReleaseId, string Title, string Artist, bool AlreadyLogged = false);

    private static void MapMusic(RouteGroupBuilder api)
    {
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
            if (body.Minutes is { } minutes && !PlayTime.IsValid(minutes))
            {
                return Results.BadRequest(new { error = $"minutes must be 1 to {PlayTime.MaxMinutes}." });
            }
            var snapshot = await queries.LoadAsync(ct);
            var kind = body.MediaType ?? MediaType.Music;
            var music = snapshot.Tiles.Where(t => t.Primary.MediaType == kind).ToList();
            LibraryTile? tile;
            if (body.ReleaseId is { } id)
            {
                tile = snapshot.Tiles.FirstOrDefault(t => t.Releases.Any(r => r.Id == id));
            }
            else if (!string.IsNullOrWhiteSpace(body.Title))
            {
                var matches = PlayedThisList.Order(music, null, body.Title, limit: 2, kind: kind);
                // Shortcuts can't show a picker mid-request: only an unambiguous match is logged.
                if (matches.Count > 1 && !string.Equals(matches[0].Primary.Title, body.Title.Trim(), StringComparison.CurrentCultureIgnoreCase))
                {
                    return Results.Conflict(new { error = "More than one item matches. Send releaseId instead.", matches = matches.Select(ToItem) });
                }
                tile = matches.FirstOrDefault();
            }
            else
            {
                return Results.BadRequest(new { error = "Send releaseId or title." });
            }
            if (tile is null) return Results.NotFound(new { error = "Nothing in the library matches." });

            var release = body.ReleaseId is { } rid ? tile.Releases.First(r => r.Id == rid) : tile.Primary;
            var copy = release.Copies.OrderBy(c => c.AddedAt).FirstOrDefault();
            var source = body.Source is PlaySource.NfcTag ? PlaySource.NfcTag : PlaySource.Shortcut;
            if (source == PlaySource.NfcTag && body.Minutes is null)
            {
                var (tagPlayId, repeat) = await editor.LogPlayOnceAsync(release.Id, copy?.Id, source, ct);
                return Results.Ok(new LogPlayResponse(tagPlayId, release.Id, release.Title, release.ArtistDisplay, repeat));
            }
            var playId = await editor.LogPlayAsync(release.Id, copy?.Id, source, cancellationToken: ct, minutes: body.Minutes);
            return Results.Ok(new LogPlayResponse(playId, release.Id, release.Title, release.ArtistDisplay));
        });
    }

    private static MusicItem ToItem(LibraryTile t) => new(
        t.Primary.Id, t.Primary.Title, t.Primary.ArtistDisplay,
        t.Plays.LastPlayedAt?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
}
