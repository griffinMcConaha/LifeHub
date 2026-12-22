using LifeHub.Core.Cavs;
using LifeHub.Core.Common;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.Cavs;

/// <summary>
/// The public demo's Cavs hub: the offline schedule, a made-up plan of every fourth game with a few choices made,
/// and one member event. Only used in demo mode; a real install picks its own plan games.
/// </summary>
public sealed class CavsSampleData(IDbContextFactory<LifeHubDbContext> dbFactory, CavsService cavs, TimeProvider clock)
{
    public async Task EnsureSeededAsync(CancellationToken ct = default)
    {
        await using (var db = await dbFactory.CreateDbContextAsync(ct))
        {
            if (await db.CavsGames.AnyAsync(ct)) return;
        }
        await SeedAsync(ct);
    }

    public async Task SeedAsync(CancellationToken ct = default)
    {
        await cavs.SyncAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var games = await db.CavsGames.OrderBy(g => g.TipOffUtc).ToListAsync(ct);
        var upcoming = 0;
        for (var i = 0; i < games.Count; i++)
        {
            if (i % 4 != 1) continue;
            var g = games[i];
            g.InPlan = true;
            if (g.TipOffUtc < now) { g.Plan = GamePlan.Going; continue; }
            g.Plan = (upcoming++) switch
            {
                1 => GamePlan.CantMake,
                2 => GamePlan.NotSure,
                3 => GamePlan.Swapped,
                _ => GamePlan.Going,
            };
        }
        var zone = clock.LocalTimeZone;
        var day = LocalTime.DateOf(now, zone).AddDays(9);
        db.CavsEvents.Add(new CavsEvent
        {
            Title = "Members' pregame talk", Place = "Club level, Rocket Arena",
            StartsUtc = LocalTime.ToUtc(day.ToDateTime(new TimeOnly(17, 45)), zone),
            EndsUtc = LocalTime.ToUtc(day.ToDateTime(new TimeOnly(19, 0)), zone),
            Notes = "Sample event.", CreatedAt = now,
        });
        await db.SaveChangesAsync(ct);
    }
}
