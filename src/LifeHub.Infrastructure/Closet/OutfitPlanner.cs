using System.Globalization;
using LifeHub.Core.Calendar;
using LifeHub.Core.Cavs;
using LifeHub.Core.Closet;
using LifeHub.Core.Common;
using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Calendar;
using LifeHub.Infrastructure.Cavs;
using LifeHub.Infrastructure.Data;
using LifeHub.Infrastructure.Insights;
using LifeHub.Infrastructure.LifeOs;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.Closet;

/// <summary>What a day holds, as far as getting dressed goes.</summary>
public sealed record DayToDress(Occasion Occasion, string? Because, bool CavsGame);

/// <summary>What was worn when, what the day calls for, and the gaps the owner hasn't put away.</summary>
public sealed class OutfitPlanner(
    IDbContextFactory<LifeHubDbContext> dbFactory, LifeOsService life, LinkedCalendarService calendars, CavsService cavs, InsightService insights)
{
    /// <summary>Everything in the closet with the last day each piece was worn before <paramref name="day"/>.</summary>
    public async Task<IReadOnlyDictionary<int, DateOnly>> LastWornAsync(DateOnly day, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ClothingWears.AsNoTracking().Where(w => w.Date < day).GroupBy(w => w.ItemId)
            .Select(g => new { Id = g.Key, Last = g.Max(w => w.Date) }).ToDictionaryAsync(x => x.Id, x => x.Last, ct);
    }

    /// <summary>The pieces logged for a day.</summary>
    public async Task<IReadOnlySet<int>> WornOnAsync(DateOnly day, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return (await db.ClothingWears.AsNoTracking().Where(w => w.Date == day).Select(w => w.ItemId).ToListAsync(ct)).ToHashSet();
    }

    /// <summary>Logs an outfit for a day in place of what was there. An empty list clears the day.</summary>
    public async Task WearAsync(IReadOnlyCollection<int> pieces, DateOnly day, CancellationToken ct = default)
    {
        int[] ids = [.. pieces];
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var before = await db.ClothingWears.Where(w => w.Date == day).ToListAsync(ct);
        // A piece deleted in another tab meanwhile is left out.
        var exist = await db.ClothingItems.Where(i => ids.Contains(i.Id)).Select(i => i.Id).ToListAsync(ct);
        db.ClothingWears.RemoveRange(before.Where(w => !exist.Contains(w.ItemId)));
        db.ClothingWears.AddRange(exist.Where(id => before.All(w => w.ItemId != id)).Select(id => new ClothingWear { ItemId = id, Date = day }));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Reads the linked calendars, the schedule, the weekly routine and the Cavs plan for a day.</summary>
    public async Task<DayToDress> DayAsync(DateOnly day, CancellationToken ct = default)
    {
        var plans = new List<(TimeOnly At, DayPlan Plan)>();
        void Add(string title, TimeOnly? at, bool work) =>
            plans.Add((at ?? TimeOnly.MinValue, new(title, at is { } t ? t.ToString("h:mm tt", CultureInfo.InvariantCulture) : "all day", work)));

        foreach (var e in await calendars.EventsAsync(day, day, ct)) Add(e.Title, e.AllDay ? null : LocalClock(e.StartUtc), false);
        foreach (var b in await life.BlocksAsync(day, day, ct)) Add(b.Title, LocalClock(b.StartUtc), b.Area == "Work");
        foreach (var r in await life.RoutineAsync(ct)) if (r.OnDay(day.DayOfWeek)) Add(r.Title, r.Start, r.Area == "Work");
        var (occasion, because) = WearDays.OccasionFor(plans.OrderBy(p => p.At).Select(p => p.Plan));

        var hub = await cavs.HubAsync(ct);
        var game = hub.Upcoming.SelectMany(m => m.Games).Append(hub.NextPlanGame)
            .Any(g => g?.Game is { Plan: GamePlan.Going } && DateOnly.FromDateTime(g.TipOffLocal) == day);
        return new(occasion, because, game);
    }

    public async Task<(IReadOnlyList<ClosetGap> Gaps, int PutAway)> GapsAsync(IReadOnlyCollection<ClothingItem> closet, CancellationToken ct = default)
    {
        var all = ClosetGaps.Find(closet);
        var hidden = await insights.HiddenAsync([.. all.Select(g => g.Key)], ct);
        return ([.. all.Where(g => !hidden.Contains(g.Key))], hidden.Count);
    }

    /// <summary>Puts a gap away until it changes.</summary>
    public Task PutAwayAsync(ClosetGap gap, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(gap);
        return insights.DismissAsync(gap.Key, ct);
    }

    /// <summary>Makes a task of a gap for the owner's inbox, and puts the gap away.</summary>
    public async Task AddTaskAsync(ClosetGap gap, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(gap);
        await life.AddTaskAsync(gap.Task, null, null, "Personal", ct: ct);
        await insights.DismissAsync(gap.Key, ct);
    }

    /// <summary>Brings back every gap put away, and nothing else that shares the list.</summary>
    public async Task BringBackAsync(IReadOnlyCollection<ClothingItem> closet, CancellationToken ct = default)
    {
        string[] keys = [.. ClosetGaps.Find(closet).Select(g => g.Key)];
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.DismissedInsights.Where(d => keys.Contains(d.Key)).ExecuteDeleteAsync(ct);
    }

    private TimeOnly LocalClock(DateTime utc) => TimeOnly.FromDateTime(LocalTime.From(utc, life.Zone));
}
