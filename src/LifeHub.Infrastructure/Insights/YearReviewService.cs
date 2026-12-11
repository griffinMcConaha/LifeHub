using LifeHub.Core.Insights;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Finance;
using LifeHub.Infrastructure.LifeOs;
using LifeHub.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.Insights;

/// <summary>Loads one year's rows for <see cref="YearReviews"/>. Nothing is stored.</summary>
public sealed class YearReviewService(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    LifeOsService life,
    FinanceStore finance,
    IOptions<LifeHubOptions> options)
{
    public const int EarliestYear = 2000;

    public DateOnly Today => life.Today;

    public async Task<YearReview> BuildAsync(int year, CancellationToken ct = default)
    {
        year = Math.Clamp(year, EarliestYear, life.Today.Year);
        var from = new DateOnly(year, 1, 1);
        var to = new DateOnly(year, 12, 31);
        // A day either side in UTC; the review keeps only what falls in the year locally.
        // Kind must be Utc: Npgsql refuses Unspecified values for timestamptz columns.
        var fromUtc = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(-1);
        var toUtc = to.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(2);

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var tasks = await db.LifeTasks.AsNoTracking().Where(t => t.CompletedAt >= fromUtc && t.CompletedAt < toUtc).ToListAsync(ct);
        var habits = await db.Habits.AsNoTracking().Include(h => h.Logs.Where(l => l.Date >= from && l.Date <= to)).ToListAsync(ct);
        var checkIns = await db.CheckIns.AsNoTracking().Where(c => c.Date >= from && c.Date <= to).ToListAsync(ct);
        var plays = await db.Plays.AsNoTracking().Where(p => p.PlayedAt >= fromUtc && p.PlayedAt < toUtc)
            .Include(p => p.Release!).ThenInclude(r => r.Artists).ThenInclude(a => a.Artist).ToListAsync(ct);
        var streams = await db.StreamedTracks.AsNoTracking().Where(t => t.PlayedAt >= fromUtc && t.PlayedAt < toUtc).ToListAsync(ct);
        // Steam days are differences, so readings before the year are needed too (one row per game per day: small).
        var steamRows = await db.GamePlaytimes.AsNoTracking().Where(g => g.Date <= to).ToListAsync(ct);
        var copies = await db.Copies.AsNoTracking().Where(c => c.AddedAt >= fromUtc && c.AddedAt < toUtc)
            .Include(c => c.Release!).ThenInclude(r => r.Artists).ThenInclude(a => a.Artist).ToListAsync(ct);

        return YearReviews.Build(new YearInputs(
            year,
            life.Today,
            life.Zone,
            tasks,
            habits,
            await life.GoalsAsync(ct),
            checkIns,
            [.. plays.Select(p => new YearPlay(p.PlayedAt, p.Release?.Title ?? "Unknown record", p.Release?.ArtistDisplay ?? "", p.Source, p.Minutes, p.Release?.MediaType ?? LifeHub.Core.MediaVault.MediaType.Music))],
            [.. copies.Select(c => new YearCopy(c.AddedAt, c.Release?.Title ?? "Unknown record", c.Release?.ArtistDisplay ?? "", c.PricePaid))],
            await finance.OwnAsync(options.Value.Demo, ct),
            streams,
            GamePlaytimeDays.Days(steamRows)));
    }
}
