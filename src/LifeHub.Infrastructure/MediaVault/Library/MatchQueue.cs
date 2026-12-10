using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Photos;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.MediaVault.Library;

/// <summary>Wakes the background photo reader when a photo entry is saved, instead of waiting for its next round.</summary>
public sealed class MatchPhotoSignal
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    public void Wake()
    {
        try { _signal.Release(); }
        catch (SemaphoreFullException) { /* already woken */ }
    }

    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => _signal.WaitAsync(timeout, cancellationToken);
}

/// <summary>"Save to Match later": barcodes, photos or text a lookup couldn't place, kept until the owner picks a match.</summary>
public sealed class MatchQueue(IDbContextFactory<LifeHubDbContext> dbFactory, IMediaStorage storage, TimeProvider clock, MatchPhotoSignal? signal = null)
{
    /// <summary>A photo entry is read again at most this many times when the reader fails.</summary>
    public const int MaxReadAttempts = 3;

    public async Task<int> SaveAsync(MatchKind kind, string? value, StoredImage? photo, string? note, CancellationToken cancellationToken = default) =>
        await SaveAsync(kind, value, photo, note, secondPhoto: null, readSummary: null, cancellationToken);

    /// <summary>
    /// Saves an entry. A photo entry from "From a photo" can carry a second photo and what was read
    /// so far; the background reader then works out suggestions for it.
    /// </summary>
    public async Task<int> SaveAsync(MatchKind kind, string? value, StoredImage? photo, string? note, StoredImage? secondPhoto, string? readSummary, CancellationToken cancellationToken = default)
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
            SecondPhotoPath = secondPhoto is null ? null : await storage.SavePhotoAsync(PhotoKind.MatchLater, secondPhoto, cancellationToken),
            ReadSummary = string.IsNullOrWhiteSpace(readSummary) ? null : readSummary.Trim()[..Math.Min(readSummary.Trim().Length, 500)],
        };
        db.MatchQueue.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
        if (entry.Kind == MatchKind.Photo) signal?.Wake();
        return entry.Id;
    }

    /// <summary>Photo entries still waiting to be read, oldest first.</summary>
    public async Task<IReadOnlyList<MatchQueueEntry>> UnreadPhotosAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.MatchQueue.AsNoTracking()
            .Where(m => m.Status == MatchStatus.Waiting && m.Kind == MatchKind.Photo && m.PhotoPath != null && m.ReadAt == null && m.ReadAttempts < MaxReadAttempts)
            .OrderBy(m => m.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Stores what was read and the suggestions worked out from it.</summary>
    public async Task SaveReadingAsync(int id, string? summary, IReadOnlyList<MatchSuggestion> suggestions, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var entry = await db.MatchQueue.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (entry is null) return;
        entry.ReadAttempts++;
        entry.ReadAt = clock.GetUtcNow().UtcDateTime;
        if (!string.IsNullOrWhiteSpace(summary)) entry.ReadSummary = summary[..Math.Min(summary.Length, 500)];
        entry.Suggestions = suggestions.Count == 0 ? null : MatchSuggestion.Serialize(suggestions);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>A read that failed (the reader didn't answer): tried again later, up to <see cref="MaxReadAttempts"/> times.</summary>
    public async Task ReadFailedAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var entry = await db.MatchQueue.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (entry is null) return;
        entry.ReadAttempts++;
        // After the last try it counts as read, with nothing found, so the queue stops saying "reading".
        if (entry.ReadAttempts >= MaxReadAttempts) entry.ReadAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);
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
