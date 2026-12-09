using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.MediaVault.Bulk;

public sealed record ShelfSessionInfo(int Id, string Shelf, MediaCondition? DefaultMedia, SleeveCondition? DefaultSleeve, bool CheckRunout, DateTime StartedAt, DateTime? EndedAt, int CopyCount)
{
    public bool IsActive => EndedAt is null;
}

/// <summary>
/// A shelf session: scan a whole shelf in one go. Every copy added during it gets the session's
/// shelf and default grades, and the runout step is skipped unless the session asks for it.
/// </summary>
public sealed class ShelfSessions(IDbContextFactory<LifeHubDbContext> dbFactory, TimeProvider clock)
{
    public async Task<int> StartAsync(string shelf, MediaCondition? media, SleeveCondition? sleeve, bool checkRunout, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(shelf);
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;
        // One session at a time.
        await db.ShelfSessions.Where(s => s.EndedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.EndedAt, now), cancellationToken);
        var session = new ShelfSession { Shelf = shelf.Trim(), DefaultMediaCondition = media, DefaultSleeveCondition = sleeve, CheckRunout = checkRunout, StartedAt = now };
        db.ShelfSessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);
        return session.Id;
    }

    public async Task<ShelfSessionInfo?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await Project(db.ShelfSessions.Where(s => s.Id == id)).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<ShelfSessionInfo?> ActiveAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await Project(db.ShelfSessions.Where(s => s.EndedAt == null).OrderByDescending(s => s.StartedAt)).FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ShelfSessionInfo>> RecentAsync(int count, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await Project(db.ShelfSessions.OrderByDescending(s => s.StartedAt).Take(count)).ToListAsync(cancellationToken);
    }

    public async Task EndAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;
        await db.ShelfSessions.Where(s => s.Id == id && s.EndedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.EndedAt, now), cancellationToken);
    }

    private static IQueryable<ShelfSessionInfo> Project(IQueryable<ShelfSession> q) =>
        q.Select(s => new ShelfSessionInfo(s.Id, s.Shelf, s.DefaultMediaCondition, s.DefaultSleeveCondition, s.CheckRunout, s.StartedAt, s.EndedAt, s.Copies.Count));
}
