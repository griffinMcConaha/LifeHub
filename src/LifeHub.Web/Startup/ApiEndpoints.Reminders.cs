using System.Globalization;
using LifeHub.Core.Insights;
using LifeHub.Infrastructure.Insights;
using Microsoft.AspNetCore.Mvc;

namespace LifeHub.Web.Startup;

/// <summary>Listing, adding, finishing and snoozing reminders.</summary>
public static partial class ApiEndpoints
{
    public sealed record ReminderItem(int Id, string Title, string Date, string? Time, string Status, string Repeat, string? Notes);
    public sealed record NewReminderRequest(string? Title, string? Date, string? Time, ReminderRepeat? Repeat, string? Notes);

    private static void MapReminders(RouteGroupBuilder api)
    {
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
            if (!string.IsNullOrWhiteSpace(body.Date) && !DateOnly.TryParseExact(body.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            {
                return Results.BadRequest(new { error = "Date must look like 2026-12-31." });
            }
            TimeOnly? time = null;
            if (!string.IsNullOrWhiteSpace(body.Time))
            {
                if (!TimeOnly.TryParseExact(body.Time, ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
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
            return Results.Ok(new { snoozedUntil = at.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture) });
        });
    }

    private static ReminderItem ToItem(Reminder r, DateTime now) => new(
        r.Id, r.Title,
        r.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        r.Time?.ToString("HH:mm", CultureInfo.InvariantCulture),
        ReminderRules.Status(r, now).ToString().ToLowerInvariant(),
        r.Repeat.ToString().ToLowerInvariant(),
        r.Notes);
}
