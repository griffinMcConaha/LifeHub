using LifeHub.Infrastructure.LifeOs;
using Microsoft.AspNetCore.Mvc;

namespace LifeHub.Web.Startup;

/// <summary>Adding a task and marking a habit done (decision 075).</summary>
public static partial class ApiEndpoints
{
    /// <summary>
    /// A task from a Shortcut (decision 075). <c>Today</c> puts it on Today's list; otherwise it goes to the Inbox.
    /// <c>Link</c> is a web address, for a Shortcut run from the Share Sheet.
    /// </summary>
    public sealed record NewTaskRequest(string? Title, bool? Today, string? Due, int? Minutes, string? Notes, string? Link);
    public sealed record TaskItem(int Id, string Title, string State, string? PlannedFor, string? Due, string? Link);
    /// <summary>A habit by name ("Gym" counts for "Gym session"). <c>Date</c> is today when left out.</summary>
    public sealed record HabitDoneRequest(string? Name, string? Date);
    /// <summary><c>AlreadyDone</c>: it was marked for that day before this send, so nothing changed.</summary>
    public sealed record HabitDoneResponse(int Id, string Name, string Date, bool AlreadyDone);

    /// <summary>How far back a habit can be marked from a Shortcut.</summary>
    public const int MaxHabitDaysBack = 7;

    private static void MapTasks(RouteGroupBuilder api)
    {
        api.MapPost("/tasks", async (NewTaskRequest body, [FromServices] LifeOsService life, CancellationToken ct) =>
        {
            var title = body.Title?.Trim();
            if (string.IsNullOrEmpty(title)) return Results.BadRequest(new { error = "Send a title." });
            if (title.Length > 500) return Results.BadRequest(new { error = "The title can be at most 500 characters." });
            DateOnly? due = null;
            if (!string.IsNullOrWhiteSpace(body.Due))
            {
                if (!TryDate(body.Due, out var d)) return Results.BadRequest(new { error = "Due must look like 2026-12-31." });
                due = d;
            }
            if (body.Minutes is < 1 or > 1440) return Results.BadRequest(new { error = "minutes must be 1 to 1440." });
            if (body.Notes is { Length: > 4000 }) return Results.BadRequest(new { error = "Notes can be at most 4000 characters." });
            string? link = null;
            if (!string.IsNullOrWhiteSpace(body.Link))
            {
                // Only an ordinary web address is kept, since the task page shows it as a link.
                if (body.Link.Trim().Length > 1000
                    || !Uri.TryCreate(body.Link.Trim(), UriKind.Absolute, out var uri)
                    || uri.Scheme is not ("http" or "https"))
                {
                    return Results.BadRequest(new { error = "link must be a web address starting with https://." });
                }
                link = uri.ToString();
            }
            var t = await life.CaptureTaskAsync(title, body.Today == true, due, body.Minutes, body.Notes, link, ct);
            return Results.Ok(new TaskItem(t.Id, t.Title, t.State.ToString(), t.PlannedFor is { } p ? Day(p) : null, t.DueDate is { } dd ? Day(dd) : null, t.Link));
        });

        api.MapPost("/habits/done", async (HabitDoneRequest body, [FromServices] LifeOsService life, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Name)) return Results.BadRequest(new { error = "Send a habit name." });
            var day = life.Today;
            if (!string.IsNullOrWhiteSpace(body.Date))
            {
                if (!TryDate(body.Date, out day)) return Results.BadRequest(new { error = "Date must look like 2026-12-31." });
                if (day > life.Today) return Results.BadRequest(new { error = "A habit can't be marked for a day that hasn't come." });
                if (day < life.Today.AddDays(-MaxHabitDaysBack)) return Results.BadRequest(new { error = $"Habits can be marked up to {MaxHabitDaysBack} days back." });
            }
            var name = body.Name.Trim();
            var habits = await life.HabitsAsync(ct);
            // A full name that matches exactly wins; otherwise the start of a name counts ("Gym" for "Gym session").
            var exact = habits.Where(h => string.Equals(h.Name.Trim(), name, StringComparison.CurrentCultureIgnoreCase)).ToList();
            var matches = exact.Count > 0 ? exact : habits.Where(h => h.Name.Trim().StartsWith(name, StringComparison.CurrentCultureIgnoreCase)).ToList();
            if (matches.Count == 0) return Results.NotFound(new { error = "No habit matches. Add it on the Habits page first.", habits = habits.Select(h => h.Name) });
            if (matches.Count > 1) return Results.Conflict(new { error = "More than one habit matches. Send its full name.", matches = matches.Select(h => h.Name) });
            var habit = matches[0];
            var already = await life.MarkHabitDoneAsync(habit.Id, day, ct);
            return Results.Ok(new HabitDoneResponse(habit.Id, habit.Name, Day(day), already));
        });
    }
}
