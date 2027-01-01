using LifeHub.Core.LifeOs;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.LifeOs;

public sealed class HomeCareService(IDbContextFactory<LifeHubDbContext> factory, LifeOsService life)
{
    public async Task<List<LifeTask>> TasksAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.LifeTasks.AsNoTracking().Where(t => t.Area != null && t.Area.ToLower() == "home").OrderBy(t => t.Id).ToListAsync(ct);
    }

    public async Task AddStartersAsync(IEnumerable<string> keys, CancellationToken ct = default)
    {
        var existing = await TasksAsync(ct);
        foreach (var starter in HomeCare.Starters.Where(s => keys.Contains(s.Key)))
        {
            // Stopped starters stay stopped; reloading the chooser doesn't bring them back.
            if (existing.Any(t => t.Title == starter.Title && t.HomeRoom == starter.Room)) continue;
            await life.SaveTaskAsync(new TaskEdit { Title = starter.Title, Area = HomeCare.Area, HomeRoom = starter.Room,
                HomeEffort = starter.Effort, EstimateMinutes = starter.Minutes, DueDate = life.Today,
                RepeatUnit = starter.Unit, RepeatEvery = starter.Every, RepeatFrom = RepeatFrom.Completion }, ct);
        }
    }

    public async Task<List<HomeStorage>> StorageAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.HomeStorage.AsNoTracking().OrderBy(s => s.Room).ThenBy(s => s.Item).ToListAsync(ct);
    }

    public async Task SaveStorageAsync(int? id, string item, string room, string spot, string? notes, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(item) || string.IsNullOrWhiteSpace(room) || string.IsNullOrWhiteSpace(spot)) throw new ArgumentException("Give the item, room and storage spot.");
        if (item.Trim().Length > 140 || room.Trim().Length > 80 || spot.Trim().Length > 200 || notes?.Length > 2000) throw new ArgumentException("Keep item names under 140, rooms under 80, spots under 200 and notes under 2,000 characters.");
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = id is { } key ? await db.HomeStorage.FindAsync([key], ct) ?? throw new KeyNotFoundException() : new HomeStorage { CreatedAt = life.NowUtc };
        if (id is null)
        {
            if (await db.HomeStorage.CountAsync(ct) >= 1000) throw new ArgumentException("This directory holds up to 1,000 storage notes.");
            db.HomeStorage.Add(row);
        }
        row.Item = item.Trim(); row.Room = room.Trim(); row.Spot = spot.Trim(); row.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteStorageAsync(int id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.HomeStorage.Where(s => s.Id == id).ExecuteDeleteAsync(ct);
    }
}
