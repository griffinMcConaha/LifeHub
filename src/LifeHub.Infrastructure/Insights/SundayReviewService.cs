using LifeHub.Core.Finance;
using LifeHub.Core.Insights;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Insights;

/// <summary>Loads one week's rows for <see cref="SundayReviews"/> (decision 075). Nothing is stored.</summary>
public sealed class SundayReviewService(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    LifeOsService life,
    FinanceStore finance,
    IOptions<LifeHubOptions> options)
{
    public DateOnly Today => life.Today;

    public DateOnly DefaultWeek => SundayReviews.DefaultWeek(life.Today);

    public async Task<SundayReview> BuildAsync(DateOnly? week = null, CancellationToken ct = default)
    {
        var today = life.Today;
        var latest = LifeOsViews.WeekStart(today);
        var weekOf = LifeOsViews.WeekStart(week ?? DefaultWeek);
        if (weekOf > latest) weekOf = latest;
        var end = weekOf.AddDays(6);
        var trendFrom = weekOf.AddDays(-7 * (SundayReviews.TrendWeeks - 1));
        // A day either side in UTC; the review keeps only what falls in the week locally.
        // Kind must be Utc: Npgsql refuses Unspecified values for timestamptz columns.
        var fromUtc = trendFrom.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(-1);
        var weekFromUtc = weekOf.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(-1);
        var toUtc = end.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(2);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var checkIns = await db.CheckIns.AsNoTracking().Where(c => c.Date >= trendFrom && c.Date <= end).ToListAsync(ct);
        var habits = await db.Habits.AsNoTracking().Where(h => !h.Archived)
            .Include(h => h.Logs.Where(l => l.Date >= trendFrom && l.Date <= end))
            .OrderBy(h => h.SortOrder).ThenBy(h => h.Id).ToListAsync(ct);
        var done = await db.LifeTasks.AsNoTracking().Where(t => t.State == TaskState.Done && t.CompletedAt >= fromUtc && t.CompletedAt < toUtc).ToListAsync(ct);
        var skills = await db.DailySkills.AsNoTracking().Where(s => s.Date >= weekOf && s.Date <= end).ToListAsync(ct);
        var sessions = await db.LearningSessions.AsNoTracking().Where(s => s.Date >= weekOf && s.Date <= end).ToListAsync(ct);
        var cardsAdded = await db.StudyCards.AsNoTracking().Where(c => c.CreatedAt >= weekFromUtc && c.CreatedAt < toUtc).Select(c => c.CreatedAt).ToListAsync(ct);
        var copies = await db.Copies.AsNoTracking().Where(c => c.AddedAt >= weekFromUtc && c.AddedAt < toUtc)
            .Include(c => c.Release!).ThenInclude(r => r.Artists).ThenInclude(a => a.Artist).ToListAsync(ct);
        var plays = await db.Plays.AsNoTracking().Where(p => p.PlayedAt >= weekFromUtc && p.PlayedAt < toUtc).Select(p => p.PlayedAt).ToListAsync(ct);
        var wins = await db.WorkWins.AsNoTracking().CountAsync(w => w.Date >= weekOf && w.Date <= end, ct);

        bool InWeek(DateTime utc)
        {
            var d = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), life.Zone));
            return d >= weekOf && d <= end && d <= today;
        }

        // The week ahead only makes sense from the latest review: an older week's "next week" is history.
        WeekPlan? ahead = null;
        IReadOnlyList<WeekBill>? bills = null;
        var next = weekOf.AddDays(7);
        if (weekOf == DefaultWeek)
        {
            var tasks = await life.TasksAsync(7, ct);
            var blocks = await life.BlocksAsync(next.AddDays(-1), next.AddDays(7), ct);
            ahead = LifeOsViews.Week(tasks, blocks, await life.RoutineAsync(ct), next, today, life.Zone, life.NowUtc);
            var money = await finance.OwnAsync(options.Value.Demo, ct);
            if (money is { Failed: false })
            {
                bills = [.. FinanceViews.BillsDue(money, today, (next.AddDays(6).DayNumber - today.DayNumber))
                    .Where(b => b.DueDate is { } d && d >= next && d <= next.AddDays(6))
                    .Select(b => new WeekBill(b.Name, b.DueDate!.Value))];
            }
        }

        var prefs = await life.SuggestionPrefsAsync(ct);
        return SundayReviews.Build(new SundayInputs(
            weekOf,
            today,
            life.Zone,
            checkIns,
            habits,
            done,
            skills,
            sessions,
            cardsAdded.Count(InWeek),
            [.. copies.Where(c => InWeek(c.AddedAt)).Select(c => new WeekAdd(c.AddedAt, c.Release?.Title ?? "Unknown record", c.Release?.ArtistDisplay ?? "",
                c.Release?.MediaType ?? Core.MediaVault.MediaType.Music, c.Release?.Format ?? Core.MediaVault.ReleaseFormat.Other))],
            plays.Count(InWeek),
            wins,
            ahead,
            bills,
            await life.ReviewAsync(weekOf, ct),
            prefs.ExerciseDays));
    }
}
