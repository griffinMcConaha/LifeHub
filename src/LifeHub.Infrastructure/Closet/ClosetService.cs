using LifeHub.Core.Closet;
using LifeHub.Core.Common;
using LifeHub.Core.MediaVault.Photos;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.Closet;

/// <summary>Wakes the background reader when there's a photo to read, and tells open pages when a piece changed.</summary>
public sealed class ClosetSignal
{
    private readonly SemaphoreSlim _photos = new(0, 1);

    /// <summary>A piece was read in the background. Raised on the reader's thread.</summary>
    public event Action? Changed;

    public void Wake()
    {
        try { _photos.Release(); }
        catch (SemaphoreFullException) { /* already woken */ }
    }

    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken ct) => _photos.WaitAsync(timeout, ct);

    public void RaiseChanged() => Changed?.Invoke();
}

/// <summary>
/// The closet: pieces, their photos and what was read off them. The reader only ever fills in a piece the owner
/// hasn't checked, and saving a piece ends any reading still to come, so nothing the owner said is overwritten.
/// </summary>
public sealed class ClosetService(IDbContextFactory<LifeHubDbContext> dbFactory, IMediaStorage storage, IClothingReader reader, TimeProvider clock, ClosetSignal signal)
{
    /// <summary>A photo is tried this many times when the reader doesn't answer; then the piece is left for the owner to fill in.</summary>
    public const int MaxReadAttempts = 3;

    public PhotoReaderState ReaderState => reader.State;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<ClothingItem>> AllAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ClothingItems.AsNoTracking().OrderBy(i => i.Id).ToListAsync(ct);
    }

    /// <summary>A new piece from a photo, waiting to be read. With no reader set up it goes straight to the owner.</summary>
    public async Task<int> AddPhotoAsync(StoredImage photo, StoredImage? thumbnail, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(photo);
        var now = Now;
        var item = new ClothingItem
        {
            PhotoPath = await storage.SavePhotoAsync(PhotoKind.Clothing, photo, thumbnail, ct),
            PhotoReadAt = reader.State == PhotoReaderState.Ready ? null : now,
            CreatedAt = now,
            UpdatedAt = now,
        };
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.ClothingItems.Add(item);
        await db.SaveChangesAsync(ct);
        if (item.Reading) signal.Wake();
        return item.Id;
    }

    /// <summary>A piece typed in without a photo.</summary>
    public async Task<int> AddAsync(ClothingEdit edit, CancellationToken ct = default)
    {
        var now = Now;
        var item = new ClothingItem { CreatedAt = now };
        Apply(item, edit, now);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.ClothingItems.Add(item);
        await db.SaveChangesAsync(ct);
        return item.Id;
    }

    /// <summary>Saves what the owner says about a piece. From then on it counts as checked. False when it's gone.</summary>
    public async Task<bool> SaveAsync(int id, ClothingEdit edit, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.ClothingItems.FirstOrDefaultAsync(i => i.Id == id, ct) is not { } item) return false;
        Apply(item, edit, Now);
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// Adds (or replaces) the photo of a piece's tag. The piece goes back to unchecked while it's read, so the size
    /// that comes off it is looked at once; only fields that are still empty get filled.
    /// </summary>
    public async Task<bool> AddTagPhotoAsync(int id, StoredImage photo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(photo);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.ClothingItems.FirstOrDefaultAsync(i => i.Id == id, ct) is not { } item) return false;
        var old = item.TagPhotoPath;
        item.TagPhotoPath = await storage.SavePhotoAsync(PhotoKind.ClothingTag, photo, ct);
        item.UpdatedAt = Now;
        if (reader.State == PhotoReaderState.Ready)
        {
            item.TagReadAt = null;
            item.ReadAttempts = 0;
            item.Checked = false;
        }
        else
        {
            item.TagReadAt = Now;
        }
        await db.SaveChangesAsync(ct);
        await storage.DeleteAsync(old, ct);
        if (item.Reading) signal.Wake();
        return true;
    }

    /// <summary>Removes a piece for good, photos included.</summary>
    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.ClothingItems.FirstOrDefaultAsync(i => i.Id == id, ct) is not { } item) return;
        db.ClothingItems.Remove(item);
        await db.SaveChangesAsync(ct);
        await storage.DeleteAsync(item.PhotoPath, ct);
        await storage.DeleteAsync(item.TagPhotoPath, ct);
    }

    /// <summary>The oldest piece with a photo still to read, leaving out <paramref name="skip"/> (already tried this round).</summary>
    public async Task<ClothingItem?> NextToReadAsync(IReadOnlyCollection<int> skip, CancellationToken ct = default)
    {
        int[] tried = [.. skip]; // an array, which both databases take as one parameter
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.ClothingItems.AsNoTracking()
            .Where(i => ((i.PhotoPath != null && i.PhotoReadAt == null) || (i.TagPhotoPath != null && i.TagReadAt == null)) && !tried.Contains(i.Id))
            .OrderBy(i => i.Id)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// Stores what was read off one photo; null counts as a failed try. <paramref name="path"/> is the photo that was
    /// read: if the owner saved the piece or replaced the photo meanwhile, the reading is dropped.
    /// </summary>
    public async Task SaveReadingAsync(int id, ClothingPhoto shows, string path, ClothingReading? reading, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.ClothingItems.FirstOrDefaultAsync(i => i.Id == id, ct) is not { } item) return;
        var waiting = shows == ClothingPhoto.Piece ? item.PhotoWaiting && item.PhotoPath == path : item.TagWaiting && item.TagPhotoPath == path;
        if (!waiting || item.Checked) return;

        if (reading is null && ++item.ReadAttempts < MaxReadAttempts)
        {
            await db.SaveChangesAsync(ct);
            return;
        }

        item.ReadAttempts = 0;
        item.UpdatedAt = Now;
        if (shows == ClothingPhoto.Piece) item.PhotoReadAt = Now;
        else item.TagReadAt = Now;
        if (reading is not null) Fill(item, shows, reading);
        await db.SaveChangesAsync(ct);
        signal.RaiseChanged();
    }

    private static void Fill(ClothingItem item, ClothingPhoto shows, ClothingReading r)
    {
        var unsure = (item.Unsure ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        if (shows == ClothingPhoto.Piece)
        {
            item.Kind = r.Kind ?? item.Kind;
            item.Color ??= r.Color;
            item.SecondColor ??= r.SecondColor == item.Color ? null : r.SecondColor;
            item.Pattern ??= r.Pattern;
        }
        else
        {
            // The tag says the brand outright; a logo on the piece is only a hint, so the tag wins over it.
            if (r.Brand is not null && unsure.Remove(ClosetFields.Brand)) item.Brand = null;
            item.Size ??= TypedText.OrNull(r.Size, ClothingItem.SizeLength);
            item.Material ??= TypedText.OrNull(r.Material, ClothingItem.MaterialLength);
        }
        item.Brand ??= TypedText.OrNull(r.Brand, ClothingItem.BrandLength);
        unsure.UnionWith(r.Unsure);
        item.Unsure = unsure.Count == 0 ? null : string.Join(',', unsure.Order(StringComparer.Ordinal));
    }

    private static void Apply(ClothingItem item, ClothingEdit edit, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(edit);
        item.Name = TypedText.OrNull(edit.Name, ClothingItem.NameLength);
        item.Kind = edit.Kind;
        item.Color = edit.Color;
        item.SecondColor = edit.SecondColor == edit.Color ? null : edit.SecondColor;
        item.Pattern = edit.Pattern;
        item.Brand = TypedText.OrNull(edit.Brand, ClothingItem.BrandLength);
        item.Size = TypedText.OrNull(edit.Size, ClothingItem.SizeLength);
        item.Material = TypedText.OrNull(edit.Material, ClothingItem.MaterialLength);
        item.Notes = TypedText.OrNull(edit.Notes, ClothingItem.NotesLength);
        item.Unsure = null;
        item.Checked = true;
        if (item.PhotoPath is not null) item.PhotoReadAt ??= now;
        if (item.TagPhotoPath is not null) item.TagReadAt ??= now;
        item.UpdatedAt = now;
    }
}
