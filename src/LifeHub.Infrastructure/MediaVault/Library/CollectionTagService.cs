using System.Security.Cryptography;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LifeHub.Infrastructure.MediaVault.Library;

/// <summary>
/// Collection stickers (decision 064): each one holds a short code, and this decides what the code
/// opens. Each call is its own short unit of work.
/// </summary>
public sealed class CollectionTagService(IDbContextFactory<LifeHubDbContext> dbFactory, TimeProvider clock)
{
    public async Task<IReadOnlyList<CollectionTag>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var tags = await db.CollectionTags.AsNoTracking().ToListAsync(ct);
        return [.. tags.OrderBy(t => t.Collection).ThenBy(t => t.CreatedAt).ThenBy(t => t.Id)];
    }

    public async Task<CollectionTag?> FindAsync(string code, CancellationToken ct = default)
    {
        if (!CollectionTag.IsValidCode(code)) return null;
        var normal = CollectionTag.NormalizeCode(code);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.CollectionTags.AsNoTracking().FirstOrDefaultAsync(t => t.Code == normal, ct);
    }

    /// <summary>
    /// Adds a sticker. With no <paramref name="code"/> a new one is made; with one (a sticker that was
    /// written before and isn't linked to anything now), that code is used as it is.
    /// </summary>
    public async Task<CollectionTag> CreateAsync(TagCollection collection, string? name = null, string? code = null, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(collection)) throw new ArgumentOutOfRangeException(nameof(collection));
        if (code is not null && !CollectionTag.IsValidCode(code)) throw new ArgumentException("That sticker code isn't one LifeHub makes.", nameof(code));
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        string chosen;
        if (code is not null)
        {
            chosen = CollectionTag.NormalizeCode(code);
            if (await db.CollectionTags.AnyAsync(t => t.Code == chosen, ct))
                throw new InvalidOperationException("That sticker is already set up. Change what it opens instead.");
        }
        else
        {
            chosen = await NewUnusedCodeAsync(db, ct);
        }
        var tag = new CollectionTag
        {
            Code = chosen,
            Name = CleanName(name) ?? CollectionTag.Label(collection),
            Collection = collection,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.CollectionTags.Add(tag);
        await db.SaveChangesAsync(ct);
        return tag;
    }

    /// <summary>Adds a sticker for each starter collection (vinyl, CDs, movies, games, books) that has none yet.</summary>
    public async Task<IReadOnlyList<CollectionTag>> CreateStarterSetAsync(CancellationToken ct = default)
    {
        HashSet<TagCollection> have;
        await using (var db = await dbFactory.CreateDbContextAsync(ct))
        {
            have = [.. await db.CollectionTags.Select(t => t.Collection).Distinct().ToListAsync(ct)];
        }
        var made = new List<CollectionTag>();
        foreach (var collection in CollectionTag.StarterSet.Where(c => !have.Contains(c)))
        {
            made.Add(await CreateAsync(collection, ct: ct));
        }
        return made;
    }

    /// <summary>Points a sticker at another collection and/or renames it. The sticker itself doesn't change.</summary>
    public async Task<bool> UpdateAsync(int id, TagCollection collection, string? name, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(collection)) throw new ArgumentOutOfRangeException(nameof(collection));
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var tag = await db.CollectionTags.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (tag is null) return false;
        var clean = CleanName(name);
        // A name that only ever echoed the old collection follows the new one.
        if (clean is null || (clean == CollectionTag.Label(tag.Collection) && collection != tag.Collection)) clean = CollectionTag.Label(collection);
        tag.Collection = collection;
        tag.Name = clean;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.CollectionTags.Where(t => t.Id == id).ExecuteDeleteAsync(ct);
    }

    /// <summary>A sticker was tapped: returns what it opens and notes when, or null for a code that isn't set up.</summary>
    public async Task<CollectionTag?> TapAsync(string code, CancellationToken ct = default)
    {
        if (!CollectionTag.IsValidCode(code)) return null;
        var normal = CollectionTag.NormalizeCode(code);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var tag = await db.CollectionTags.FirstOrDefaultAsync(t => t.Code == normal, ct);
        if (tag is null) return null;
        tag.LastTappedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return tag;
    }

    internal static string? CleanName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var trimmed = name.Trim();
        return trimmed.Length > CollectionTag.MaxNameLength ? trimmed[..CollectionTag.MaxNameLength] : trimmed;
    }

    private static async Task<string> NewUnusedCodeAsync(LifeHubDbContext db, CancellationToken ct)
    {
        // 31^6 is about 890 million codes, so a clash is rare; a few tries is plenty.
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var code = NewCode();
            if (!await db.CollectionTags.AnyAsync(t => t.Code == code, ct)) return code;
        }
        throw new InvalidOperationException("Couldn't make a new sticker code. Try again.");
    }

    internal static string NewCode() =>
        string.Create(CollectionTag.NewCodeLength, 0, static (span, _) =>
        {
            for (var i = 0; i < span.Length; i++) span[i] = CollectionTag.CodeAlphabet[RandomNumberGenerator.GetInt32(CollectionTag.CodeAlphabet.Length)];
        });
}
