using LifeHub.Core.Insights;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.MediaVault.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LifeHub.Web.Startup;

/// <summary>A small API for iPhone Shortcuts: what to play, find a record, log a play, and reminders.</summary>
public static class ApiEndpoints
{
    public sealed record MusicItem(int ReleaseId, string Title, string Artist, string? LastPlayed);
    public sealed record PickResponse(int ReleaseId, string Title, string Artist, string Reason);
    /// <summary>Minutes: how long a session lasted (games). MediaType: what a title search looks through (music when left out).</summary>
    public sealed record LogPlayRequest(int? ReleaseId, string? Title, PlaySource? Source, int? Minutes = null, MediaType? MediaType = null);
    /// <summary><c>AlreadyLogged</c>: an NFC tap within a few minutes of the last play of this record, so no new play was added.</summary>
    public sealed record LogPlayResponse(int PlayId, int ReleaseId, string Title, string Artist, bool AlreadyLogged = false);

    public sealed record ReminderItem(int Id, string Title, string Date, string? Time, string Status, string Repeat, string? Notes);
    public sealed record NewReminderRequest(string? Title, string? Date, string? Time, ReminderRepeat? Repeat, string? Notes);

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

        // ---------- Reminders ----------

        api.MapGet("/reminders", async (bool? all, [FromServices] ReminderService reminders, CancellationToken ct) =>
        {
            var now = reminders.NowLocal;
            var open = await reminders.OpenAsync(ct);
            var list = all == true ? open : open.Where(r => ReminderRules.IsDue(r, now)).ToList();
            return Results.Ok(list.OrderBy(ReminderRules.When).Select(r => ToItem(r, now)));
        });

        api.MapPost("/reminders", async (NewReminderRequest body, [FromServices] ReminderService reminders, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Title)) return Results.BadRequest(new { error = "Send a title." });
            var date = reminders.Today;
            if (!string.IsNullOrWhiteSpace(body.Date) && !DateOnly.TryParseExact(body.Date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out date))
            {
                return Results.BadRequest(new { error = "Date must look like 2026-12-31." });
            }
            TimeOnly? time = null;
            if (!string.IsNullOrWhiteSpace(body.Time))
            {
                if (!TimeOnly.TryParseExact(body.Time, ["HH:mm", "H:mm"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var t))
                {
                    return Results.BadRequest(new { error = "Time must look like 09:30." });
                }
                time = t;
            }
            // Shortcuts can't send a link: only a LifeHub reminder is created, never one that opens a page.
            var r = await reminders.AddAsync(new(body.Title, date, time, body.Repeat ?? ReminderRepeat.None, null, body.Notes), ct);
            return Results.Ok(ToItem(r, reminders.NowLocal));
        });

        api.MapPost("/reminders/{id:int}/done", async (int id, [FromServices] ReminderService reminders, CancellationToken ct) =>
        {
            if (!(await reminders.OpenAsync(ct)).Any(r => r.Id == id)) return Results.NotFound(new { error = "No open reminder with that id." });
            await reminders.DoneAsync(id, ct);
            return Results.NoContent();
        });

        api.MapPost("/reminders/{id:int}/snooze", async (int id, string? until, [FromServices] ReminderService reminders, CancellationToken ct) =>
        {
            var snooze = SnoozeFor.Hour;
            if (!string.IsNullOrWhiteSpace(until) && (!Enum.TryParse(until, ignoreCase: true, out snooze) || !Enum.IsDefined(snooze)))
            {
                return Results.BadRequest(new { error = "until must be hour, evening or tomorrow." });
            }
            if (!(await reminders.OpenAsync(ct)).Any(r => r.Id == id)) return Results.NotFound(new { error = "No open reminder with that id." });
            var at = await reminders.SnoozeAsync(id, snooze, ct);
            return Results.Ok(new { snoozedUntil = at.ToString("yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture) });
        });

        return endpoints;
    }

    private static ReminderItem ToItem(Reminder r, DateTime now) => new(
        r.Id, r.Title,
        r.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        r.Time?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
        ReminderRules.Status(r, now).ToString().ToLowerInvariant(),
        r.Repeat.ToString().ToLowerInvariant(),
        r.Notes);

    private static MusicItem ToItem(LibraryTile t) => new(
        t.Primary.Id, t.Primary.Title, t.Primary.ArtistDisplay,
        t.Plays.LastPlayedAt?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
}
