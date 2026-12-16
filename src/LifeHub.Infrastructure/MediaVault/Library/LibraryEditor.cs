using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.MediaVault.Library;

/// <summary>The owner's edits to a copy, from the detail view.</summary>
public sealed record CopyEdit(
    MediaCondition? MediaCondition,
    SleeveCondition? SleeveCondition,
    string? GradingNotes,
    string? Shelf,
    decimal? PricePaid,
    string? Store,
    DateOnly? PurchaseDate,
    int? Rating,
    string? Notes,
    Acquisition? Acquired = null);

/// <summary>Changes made after something is in the library: plays, favourites, copy details, photos.</summary>
public sealed class LibraryEditor(IDbContextFactory<LifeHubDbContext> dbFactory, IMediaStorage storage, TimeProvider clock)
{
    public async Task<int> LogPlayAsync(int releaseId, int? copyId, PlaySource source, DateTime? playedAt = null, CancellationToken cancellationToken = default, int? minutes = null)
    {
        if (minutes is { } m && !PlayTime.IsValid(m))
        {
            throw new ArgumentOutOfRangeException(nameof(minutes), m, $"A session is 1 to {PlayTime.MaxMinutes} minutes.");
        }
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        if (!await db.Releases.AnyAsync(r => r.Id == releaseId, cancellationToken))
        {
            throw new InvalidOperationException($"Release {releaseId} does not exist.");
        }
        if (copyId is not null && !await db.Copies.AnyAsync(c => c.Id == copyId && c.ReleaseId == releaseId, cancellationToken))
        {
            copyId = null; // a copy from another pressing: count the play against the release only
        }
        var play = new Play { ReleaseId = releaseId, CopyId = copyId, Source = source, PlayedAt = playedAt ?? clock.GetUtcNow().UtcDateTime, Minutes = minutes };
        db.Plays.Add(play);
        await db.SaveChangesAsync(cancellationToken);
        return play.Id;
    }

    /// <summary>How close a second tag tap must be to count as the same play (decision 040).</summary>
    public static readonly TimeSpan RepeatWindow = TimeSpan.FromMinutes(5);

    // One tag play at a time, so two reads of the same sticker arriving together can't both find
    // "no recent play" and both log one. LifeHub runs as a single app, so this in-process gate is enough.
    private readonly SemaphoreSlim _tagGate = new(1, 1);

    /// <summary>
    /// Logs a play from a tag unless this release was already played in the last few minutes:
    /// phones often read a sticker twice, and a record isn't played twice in five minutes.
    /// Returns the play that counts and whether it was already there.
    /// </summary>
    public async Task<(int PlayId, bool AlreadyLogged)> LogPlayOnceAsync(int releaseId, int? copyId, PlaySource source, CancellationToken cancellationToken = default)
    {
        await _tagGate.WaitAsync(cancellationToken);
        try
        {
            var since = clock.GetUtcNow().UtcDateTime - RepeatWindow;
            await using (var db = await dbFactory.CreateDbContextAsync(cancellationToken))
            {
                var recent = await db.Plays
                    .Where(p => p.ReleaseId == releaseId && p.PlayedAt >= since)
                    .OrderByDescending(p => p.PlayedAt)
                    .Select(p => (int?)p.Id)
                    .FirstOrDefaultAsync(cancellationToken);
                if (recent is { } id) return (id, true);
            }
            return (await LogPlayAsync(releaseId, copyId, source, cancellationToken: cancellationToken), false);
        }
        finally
        {
            _tagGate.Release();
        }
    }

    /// <summary>When this release was last played, if ever.</summary>
    public async Task<DateTime?> LastPlayedAsync(int releaseId, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.Plays.Where(p => p.ReleaseId == releaseId).MaxAsync(p => (DateTime?)p.PlayedAt, cancellationToken);
    }

    public async Task DeletePlayAsync(int playId, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        await db.Plays.Where(p => p.Id == playId).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>Stars or un-stars a track; returns whether it is now a favourite.</summary>
    public async Task<bool> ToggleFavoriteAsync(int trackId, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var existing = await db.FavoriteTracks.FirstOrDefaultAsync(f => f.TrackId == trackId, cancellationToken);
        if (existing is not null)
        {
            db.FavoriteTracks.Remove(existing);
        }
        else
        {
            if (!await db.Tracks.AnyAsync(t => t.Id == trackId, cancellationToken)) return false;
            db.FavoriteTracks.Add(new FavoriteTrack { TrackId = trackId });
        }
        await db.SaveChangesAsync(cancellationToken);
        return existing is null;
    }

    public async Task UpdateCopyAsync(int copyId, CopyEdit edit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var copy = await db.Copies.FirstAsync(c => c.Id == copyId, cancellationToken);
        copy.MediaCondition = edit.MediaCondition;
        copy.SleeveCondition = edit.SleeveCondition;
        copy.GradingNotes = Trim(edit.GradingNotes);
        copy.Shelf = Trim(edit.Shelf);
        copy.PricePaid = edit.PricePaid is >= 0 ? edit.PricePaid : null;
        copy.Store = Trim(edit.Store);
        copy.PurchaseDate = edit.PurchaseDate;
        copy.Rating = edit.Rating is >= 1 and <= 5 ? edit.Rating : null;
        copy.Notes = Trim(edit.Notes);
        copy.Acquired = edit.Acquired;
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Stores one of the owner's photos for a copy, replacing any earlier photo of that kind.</summary>
    public async Task<string> SetCopyPhotoAsync(int copyId, PhotoKind kind, StoredImage image, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var copy = await db.Copies.FirstAsync(c => c.Id == copyId, cancellationToken);
        var path = await storage.SavePhotoAsync(kind, image, cancellationToken);
        var old = kind switch
        {
            PhotoKind.Sleeve => copy.SleevePhotoPath,
            PhotoKind.Label => copy.LabelPhotoPath,
            PhotoKind.Runout => copy.RunoutPhotoPath,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Copies have sleeve, label and runout photos."),
        };
        switch (kind)
        {
            case PhotoKind.Sleeve: copy.SleevePhotoPath = path; break;
            case PhotoKind.Label: copy.LabelPhotoPath = path; break;
            default: copy.RunoutPhotoPath = path; break;
        }
        await db.SaveChangesAsync(cancellationToken);
        await storage.DeleteAsync(old, cancellationToken);
        return path;
    }

    /// <summary>
    /// Removes a copy. The release stays (with its plays and wishlist history) unless nothing refers
    /// to it any more, in which case it and its cover go too.
    /// </summary>
    public async Task<bool> DeleteCopyAsync(int copyId, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var copy = await db.Copies.Include(c => c.Release!).ThenInclude(r => r.Copies)
            .Include(c => c.Release!).ThenInclude(r => r.WishlistEntries)
            .FirstOrDefaultAsync(c => c.Id == copyId, cancellationToken);
        if (copy?.Release is null) return false;
        var release = copy.Release;
        var photos = new[] { copy.SleevePhotoPath, copy.LabelPhotoPath, copy.RunoutPhotoPath };

        await db.Plays.Where(p => p.CopyId == copyId).ExecuteUpdateAsync(s => s.SetProperty(p => p.CopyId, (int?)null), cancellationToken);
        db.Copies.Remove(copy);
        var releaseGone = release.Copies.Count == 1 && release.WishlistEntries.Count == 0
            && !await db.Plays.AnyAsync(p => p.ReleaseId == release.Id, cancellationToken);
        if (releaseGone) db.Releases.Remove(release);
        await db.SaveChangesAsync(cancellationToken);

        foreach (var p in photos) await storage.DeleteAsync(p, cancellationToken);
        if (releaseGone) await storage.DeleteAsync(release.CoverPath, cancellationToken);
        return releaseGone;
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public async Task SetWishlistPriorityAsync(int entryId, WishlistPriority priority, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        await db.WishlistEntries.Where(w => w.Id == entryId).ExecuteUpdateAsync(s => s.SetProperty(w => w.Priority, priority), cancellationToken);
    }

    /// <summary>Takes a release off the wishlist; the release goes too if nothing else refers to it.</summary>
    public async Task RemoveFromWishlistAsync(int entryId, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var entry = await db.WishlistEntries.Include(w => w.Release!).ThenInclude(r => r.Copies)
            .Include(w => w.Release!).ThenInclude(r => r.WishlistEntries)
            .FirstOrDefaultAsync(w => w.Id == entryId, cancellationToken);
        if (entry?.Release is null) return;
        var release = entry.Release;
        db.WishlistEntries.Remove(entry);
        var orphan = release.Copies.Count == 0 && release.WishlistEntries.Count == 1
            && !await db.Plays.AnyAsync(p => p.ReleaseId == release.Id, cancellationToken);
        if (orphan) db.Releases.Remove(release);
        await db.SaveChangesAsync(cancellationToken);
        if (orphan) await storage.DeleteAsync(release.CoverPath, cancellationToken);
    }
}
