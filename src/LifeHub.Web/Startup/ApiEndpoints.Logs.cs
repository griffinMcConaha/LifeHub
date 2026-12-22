using LifeHub.Core.Common;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Web.LifeOs;
using Microsoft.AspNetCore.Mvc;

namespace LifeHub.Web.Startup;

/// <summary>Wins, decisions, people and what's on today (decision 051).</summary>
public static partial class ApiEndpoints
{
    public sealed record NewWinRequest(string? Title, string? Impact, string? Tag, string? Date);
    public sealed record WinItem(int Id, string Title, string Date, string? Impact, string? Tag);
    /// <summary>ReviewInDays: when to look back, 1 to 730 days from today (90 when left out, as on the Journal page).</summary>
    public sealed record NewDecisionRequest(string? Title, string? Why, string? Expected, int? ReviewInDays);
    public sealed record DecisionItem(int Id, string Title, string Date, string? ReviewOn);
    public sealed record TalkedRequest(string? Name);
    public sealed record PersonItem(int Id, string Name, string? LastContact);
    public sealed record TodayLine(string Title, string Detail);
    /// <summary>Summary: the lines' titles as one sentence, for Siri to read out.</summary>
    public sealed record TodayResponse(string Summary, IReadOnlyList<TodayLine> Lines);

    /// <summary>How far ahead a decision's look-back can be set from a Shortcut.</summary>
    public const int MaxReviewInDays = 730;

    private static void MapLogs(RouteGroupBuilder api)
    {
        api.MapPost("/wins", async (NewWinRequest body, [FromServices] LifeOsLogsService logs, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Title)) return Results.BadRequest(new { error = "Send a title." });
            DateOnly? date = null;
            if (!string.IsNullOrWhiteSpace(body.Date))
            {
                if (!TryDate(body.Date, out var d)) return Results.BadRequest(new { error = "Date must look like 2026-12-31." });
                if (d > logs.Today) return Results.BadRequest(new { error = "A win can't be in the future." });
                date = d;
            }
            var w = await logs.AddWinAsync(body.Title, body.Impact, body.Tag, date, ct);
            return Results.Ok(new WinItem(w.Id, w.Title, Day(w.Date), w.Impact, w.Tag));
        });

        api.MapPost("/decisions", async (NewDecisionRequest body, [FromServices] LifeOsLogsService logs, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Title)) return Results.BadRequest(new { error = "Send a title." });
            var days = body.ReviewInDays ?? 90;
            if (days is < 1 or > MaxReviewInDays) return Results.BadRequest(new { error = $"reviewInDays must be 1 to {MaxReviewInDays}." });
            var d = await logs.AddDecisionAsync(body.Title, body.Why, body.Expected, logs.Today.AddDays(days), ct);
            return Results.Ok(new DecisionItem(d.Id, d.Title, Day(d.Date), d.ReviewOn is { } on ? Day(on) : null));
        });

        api.MapPost("/people/talked", async (TalkedRequest body, [FromServices] LifeOsLogsService logs, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Name)) return Results.BadRequest(new { error = "Send a name." });
            var name = body.Name.Trim();
            var people = await logs.ConnectionsAsync(ct);
            // The same rule as Waiting On: "Dana" counts for Dana Lee. A full name that matches exactly wins.
            var exact = people.Where(p => string.Equals(p.Name.Trim(), name, StringComparison.CurrentCultureIgnoreCase)).ToList();
            var matches = exact.Count > 0 ? exact : people.Where(p => LifeOsLogs.SamePerson(name, p.Name)).ToList();
            if (matches.Count == 0) return Results.NotFound(new { error = "Nobody in People matches. Add them on the People page first." });
            // Shortcuts can't show a picker mid-request: two people with that name means nothing is changed.
            if (matches.Count > 1)
            {
                return Results.Conflict(new { error = "More than one person matches. Send their full name.", matches = matches.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).Select(p => ToItem(p)) });
            }
            var person = matches[0];
            await logs.TalkedAsync(person.Id, logs.Today, ct);
            return Results.Ok(new PersonItem(person.Id, person.Name, Day(logs.Today)));
        });

        api.MapGet("/today", async ([FromServices] LifeOsLogsService logs, [FromServices] LoanService loans, CancellationToken ct) =>
        {
            var nudges = await logs.NudgesAsync(ct);
            // The bell's wording, then the two lines only Today shows: who you're waiting on and late records.
            var lines = LifeOsLogsNotificationSource.Build(nudges).Select(n => new TodayLine(n.Title, n.Detail)).ToList();
            if (nudges.Waiting.Count > 0)
            {
                var who = nudges.Waiting.Select(g => g.Person).ToList();
                var names = who.Count <= 3 ? Phrases.Join(who) : $"{string.Join(", ", who.Take(3))} and others";
                lines.Add(new TodayLine($"Waiting on {names}", nudges.WaitingTasks == 1 ? "1 thing to follow up." : $"{nudges.WaitingTasks} things to follow up."));
            }
            var late = (await loans.OutAsync(ct)).Where(v => v.Overdue).ToList();
            if (late.Count > 0)
            {
                lines.Add(late.Count == 1
                    ? new TodayLine($"Ask {late[0].Borrower} for {late[0].Title} back", "Past the back-by day.")
                    : new TodayLine($"{late.Count} records to get back", "Past the back-by day."));
            }
            var summary = lines.Count == 0 ? "Nothing else today." : string.Join(". ", lines.Select(l => l.Title)) + ".";
            return Results.Ok(new TodayResponse(summary, lines));
        });
    }

    private static PersonItem ToItem(Connection p) => new(p.Id, p.Name, p.LastContact is { } d ? Day(d) : null);
}
