using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.MediaVault.Library;

/// <summary>"Save to Match later": barcodes, photos or text a lookup couldn't place, kept until the owner picks a match.</summary>
public sealed class MatchQueue(IDbContextFactory<LifeHubDbContext> dbFactory, IMediaStorage storage, TimeProvider clock)
{
    public async Task<int> SaveAsync(MatchKind kind, string? value, StoredImage? photo, string? note, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var trimmed = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        // Saving the same barcode twice keeps one entry.
        if (trimmed is not null)
        {
            var existing = await db.MatchQueue.FirstOrDefaultAsync(m => m.Status == MatchStatus.Waiting && m.Kind == kind && m.Value == trimmed, cancellationToken);
            if (existing is not null) return existing.Id;
        }
        var entry = new MatchQueueEntry
        {
            Kind = photo is not null && trimmed is null ? MatchKind.Photo : kind,
            Value = trimmed,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            CreatedAt = clock.GetUtcNow().UtcDateTime,
            PhotoPath = photo is null ? null : await storage.SavePhotoAsync(PhotoKind.MatchLater, photo, cancellationToken),
        };
        db.MatchQueue.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
        return entry.Id;
    }

    public async Task<IReadOnlyList<MatchQueueEntry>> WaitingAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.MatchQueue.AsNoTracking().Where(m => m.Status == MatchStatus.Waiting).OrderByDescending(m => m.CreatedAt).ToListAsync(cancellationToken);
    }

    public async Task<MatchQueueEntry?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.MatchQueue.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
    }

    public async Task SetStatusAsync(int id, MatchStatus status, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        await db.MatchQueue.Where(m => m.Id == id).ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, status), cancellationToken);
    }
}
