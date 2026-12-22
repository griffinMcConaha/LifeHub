using System.Globalization;
using LifeHub.Core.Insights;
using LifeHub.Core.LifeOs;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Web.LifeOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LifeHub.Web.Startup;

/// <summary>A small API for iPhone Shortcuts: what to play, find a record, log a play, reminders, the LifeOS logs, tasks, habits and Apple Health.</summary>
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

    /// <summary>
    /// Apple Health for the check-in (decision 070). Send the night's sleep as <c>sleepText</c> (one sample a line:
    /// <c>start|end|stage</c>, ISO 8601 with offset), as <c>sleep</c> (a list of samples), or already summed as
    /// <c>sleepHours</c>; and today's exercise as <c>exerciseMinutes</c>. <c>Date</c> is today when left out.
    /// <c>RestingHeartRate</c> (beats a minute) and <c>Hrv</c> (heart rate variability, milliseconds) let LifeHub
    /// estimate energy against your usual (decision 082).
    /// </summary>
    public sealed record HealthRequest(string? Date, string? SleepText, IReadOnlyList<HealthSampleItem>? Sleep, decimal? SleepHours, int? ExerciseMinutes,
        decimal? RestingHeartRate = null, decimal? Hrv = null);
    public sealed record HealthSampleItem(string? Start, string? End, string? Value);
    /// <summary>
    /// What the day's check-in holds after the send. <c>Kept</c> names numbers left alone because you typed
    /// them yourself. <c>Skipped</c> counts sleep lines that couldn't be read.
    /// </summary>
    public sealed record HealthResponse(string Date, decimal? SleepHours, int? MovementMinutes, IReadOnlyList<string> Saved, IReadOnlyList<string> Kept, int Skipped, string Summary,
        int? SleepQuality = null, int? Energy = null);

    /// <summary>How far ahead a decision's look-back can be set from a Shortcut.</summary>
    public const int MaxReviewInDays = 730;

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

        // ---------- LifeOS logs (decision 051) ----------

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

        // ---------- Tasks and habits from a Shortcut (decision 075) ----------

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

        // ---------- Apple Health for the check-in (decision 070) ----------

        // Health data is private: nothing here logs the values. Only the day's totals, the two ratings worked out
        // from them and the morning's heart readings are stored (decision 082); the samples never are.
        api.MapPost("/health", async (HealthRequest body, [FromServices] LifeOsService life, CancellationToken ct) =>
        {
            var day = life.Today;
            if (!string.IsNullOrWhiteSpace(body.Date))
            {
                if (!TryDate(body.Date, out day)) return Results.BadRequest(new { error = "Date must look like 2026-12-31." });
                if (day > life.Today) return Results.BadRequest(new { error = "A check-in can't be in the future." });
                if (day < life.Today.AddDays(-HealthImport.MaxDaysBack)) return Results.BadRequest(new { error = $"Health can fill check-ins up to {HealthImport.MaxDaysBack} days back." });
            }
            if (body.ExerciseMinutes is < 0 or > HealthImport.MaxExerciseMinutes)
            {
                return Results.BadRequest(new { error = $"exerciseMinutes must be 0 to {HealthImport.MaxExerciseMinutes}." });
            }
            if (body.SleepHours is < 0 or > 24) return Results.BadRequest(new { error = "sleepHours must be 0 to 24." });
            if (body.RestingHeartRate is { } rhrSent && (rhrSent < HealthImport.MinRestingHeartRate || rhrSent > HealthImport.MaxRestingHeartRate))
            {
                return Results.BadRequest(new { error = $"restingHeartRate must be {HealthImport.MinRestingHeartRate} to {HealthImport.MaxRestingHeartRate}." });
            }
            if (body.Hrv is { } hrvSent && (hrvSent <= 0 || hrvSent > HealthImport.MaxHeartRateVariability))
            {
                return Results.BadRequest(new { error = $"hrv must be above 0 and at most {HealthImport.MaxHeartRateVariability}." });
            }

            var (samples, skipped) = HealthImport.ParseLines(body.SleepText);
            foreach (var item in body.Sleep ?? [])
            {
                if (HealthImport.TryTime(item.Start, out var start) && HealthImport.TryTime(item.End, out var end) && end > start)
                {
                    samples.Add(new SleepSample(start, end, item.Value));
                }
                else
                {
                    skipped++;
                }
            }
            if (samples.Count > HealthImport.MaxSamples) return Results.BadRequest(new { error = $"Send at most {HealthImport.MaxSamples} sleep samples." });

            // A summed number wins over samples; an empty night (the phone was locked, or no watch) changes nothing.
            var sleep = body.SleepHours is { } h ? Math.Round(h, 1, MidpointRounding.AwayFromZero) : HealthImport.SleepHours(samples, day, life.Zone);
            if (sleep == 0) sleep = null;
            // Quality needs the night's stages, so a summed sleepHours alone leaves it to you.
            var quality = HealthImport.SleepQuality(samples, day, life.Zone);
            int? resting = body.RestingHeartRate is { } r ? (int)Math.Round(r, MidpointRounding.AwayFromZero) : null;
            int? hrv = body.Hrv is { } v ? Math.Max(1, (int)Math.Round(v, MidpointRounding.AwayFromZero)) : null;
            if (sleep is null && body.ExerciseMinutes is null && resting is null && hrv is null)
            {
                return Results.BadRequest(new { error = "Nothing to save: no sleep for that night, no exercise minutes and no heart readings. If the phone was locked, Health may have returned nothing.", skipped });
            }

            var (row, applied) = await life.SaveHealthAsync(day, new HealthNumbers(sleep, body.ExerciseMinutes, quality, null, resting, hrv), ct);
            var saved = new List<string>();
            var kept = new List<string>();
            if (applied.SleepSet) saved.Add("sleep");
            if (applied.MovementSet) saved.Add("movement");
            if (applied.QualitySet) saved.Add("sleep quality");
            if (applied.EnergySet) saved.Add("energy");
            if (applied.SleepKept) kept.Add("sleep");
            if (applied.MovementKept) kept.Add("movement");
            if (applied.QualityKept) kept.Add("sleep quality");
            if (applied.EnergyKept) kept.Add("energy");
            return Results.Ok(new HealthResponse(Day(day), row.SleepHours, row.MovementMinutes, saved, kept, skipped, HealthSummary(row, kept),
                row.SleepQuality, row.Energy));
        });

        api.MapGet("/today", async ([FromServices] LifeOsLogsService logs, [FromServices] LoanService loans, CancellationToken ct) =>
        {
            var nudges = await logs.NudgesAsync(ct);
            // The bell's wording, then the two lines only Today shows: who you're waiting on and late records.
            var lines = LifeOsLogsNotificationSource.Build(nudges).Select(n => new TodayLine(n.Title, n.Detail)).ToList();
            if (nudges.Waiting.Count > 0)
            {
                var who = nudges.Waiting.Select(g => g.Person).ToList();
                var names = who.Count <= 3 ? JoinNames(who) : $"{string.Join(", ", who.Take(3))} and others";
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

        return endpoints;
    }

    /// <summary>"Sleep 7.2 hours, movement 35 minutes", plus what was kept because you typed it.</summary>
    private static string HealthSummary(CheckIn row, IReadOnlyList<string> kept)
    {
        var parts = new List<string>();
        if (row.SleepHours is { } h) parts.Add($"sleep {h.ToString("0.#", CultureInfo.InvariantCulture)} hours");
        if (row.MovementMinutes is { } m) parts.Add($"movement {m} minutes");
        if (row.SleepQuality is { } q) parts.Add($"sleep quality {q} of 5");
        if (row.Energy is { } e) parts.Add($"energy {e} of 5");
        var text = parts.Count == 0 ? "Check-in saved." : "Check-in has " + string.Join(", ", parts) + ".";
        if (kept.Count > 0) text += $" Kept the {string.Join(" and ", kept)} you typed.";
        return text;
    }

    private static bool TryDate(string text, out DateOnly date) =>
        DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static string Day(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string JoinNames(IReadOnlyList<string> names) => names.Count switch
    {
        1 => names[0],
        2 => $"{names[0]} and {names[1]}",
        _ => $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}",
    };

    private static PersonItem ToItem(Connection p) => new(p.Id, p.Name, p.LastContact is { } d ? Day(d) : null);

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
