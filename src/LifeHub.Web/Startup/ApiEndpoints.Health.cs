using System.Globalization;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.LifeOs;
using Microsoft.AspNetCore.Mvc;

namespace LifeHub.Web.Startup;

/// <summary>Apple Health for the check-in (decision 070).</summary>
public static partial class ApiEndpoints
{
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

    private static void MapHealth(RouteGroupBuilder api)
    {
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
}
