using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.MediaVault.Library;

public sealed record AddResult(int ReleaseId, int CopyId, OwnershipKind Kind, bool AddedAnotherCopy, string Title, string ArtistDisplay);

/// <summary>
/// The one way anything enters the library. Scan, Discogs import, pasted lists, shelf sessions and
/// "Mark owned" all call <see cref="AddCopyAsync"/>, so the duplicate → extra copy rule and the
/// wishlist → bought rule hold for every add method.
/// </summary>
public sealed partial class LibraryWriter(
    IDbContextFactory<LifeHubDbContext> dbFactory,
    IMediaStorage storage,
    IImageFetcher images,
    TimeProvider clock,
    ILogger<LibraryWriter> logger)
{
    public async Task<OwnershipResult> CheckOwnershipAsync(IncomingRelease incoming, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var candidates = await CandidatesFor(db, incoming).ToListAsync(cancellationToken);
        return Ownership.Resolve(incoming, candidates);
    }

    public async Task<AddResult> AddCopyAsync(ReleaseDetails details, CopyDraft draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(draft);
        var now = clock.GetUtcNow().UtcDateTime;

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var (release, kind) = await FindOrCreateReleaseAsync(db, details, now, cancellationToken);
        var addedAnother = kind == OwnershipKind.SameGroup || release.Copies.Count > 0;

        var copy = new Copy
        {
            MediaCondition = draft.MediaCondition,
            SleeveCondition = draft.SleeveCondition,
            GradingNotes = Trim(draft.GradingNotes),
            Shelf = Trim(draft.Shelf),
            PricePaid = draft.PricePaid,
            Store = Trim(draft.Store),
            PurchaseDate = draft.PurchaseDate,
            Rating = draft.Rating is >= 1 and <= 5 ? draft.Rating : null,
            Notes = Trim(draft.Notes),
            Source = draft.Source,
            ShelfSessionId = draft.ShelfSessionId,
            DiscogsInstanceId = draft.DiscogsInstanceId,
            SleevePhotoPath = draft.SleevePhotoPath,
            LabelPhotoPath = draft.LabelPhotoPath,
            RunoutPhotoPath = draft.RunoutPhotoPath,
        };
        Ownership.AddCopy(release, copy, now);
        AttachRunoutReadings(release, copy, draft.RunoutReadings);

        await db.SaveChangesAsync(cancellationToken);
        await EnsureCoverAsync(db, release, details, cancellationToken);

        LogAdded(logger, release.Id, kind);
        return new AddResult(release.Id, copy.Id, kind, addedAnother, release.Title, details.Summary.ArtistDisplay);
    }

    /// <summary>Adds a release to the wishlist (or returns the open entry if it's already there).</summary>
    public async Task<int> AddToWishlistAsync(ReleaseDetails details, WishlistPriority priority, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var (release, _) = await FindOrCreateReleaseAsync(db, details, now, cancellationToken);
        var open = release.WishlistEntries.FirstOrDefault(w => w.IsOpen);
        if (open is null)
        {
            open = new WishlistEntry { Release = release, Priority = priority, AddedAt = now };
            release.WishlistEntries.Add(open);
        }
        await db.SaveChangesAsync(cancellationToken);
        await EnsureCoverAsync(db, release, details, cancellationToken);
        return open.Id;
    }

    /// <summary>Adds another copy of a release that's already in the database (the "Add a copy" path).</summary>
    public async Task<AddResult> AddCopyToExistingAsync(int releaseId, CopyDraft draft, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var release = await db.Releases
            .Include(r => r.Copies).Include(r => r.WishlistEntries).Include(r => r.Identifiers)
            .Include(r => r.Artists).ThenInclude(a => a.Artist)
            .FirstAsync(r => r.Id == releaseId, cancellationToken);
        var addedAnother = release.Copies.Count > 0;
        var copy = new Copy
        {
            MediaCondition = draft.MediaCondition,
            SleeveCondition = draft.SleeveCondition,
            Shelf = Trim(draft.Shelf),
            PricePaid = draft.PricePaid,
            Store = Trim(draft.Store),
            PurchaseDate = draft.PurchaseDate,
            Source = draft.Source,
            ShelfSessionId = draft.ShelfSessionId,
            DiscogsInstanceId = draft.DiscogsInstanceId,
            GradingNotes = Trim(draft.GradingNotes),
            Notes = Trim(draft.Notes),
        };
        Ownership.AddCopy(release, copy, now);
        AttachRunoutReadings(release, copy, draft.RunoutReadings);
        await db.SaveChangesAsync(cancellationToken);
        return new AddResult(release.Id, copy.Id, OwnershipKind.SameRelease, addedAnother, release.Title, release.ArtistDisplay);
    }

    /// <summary>Undo for a just-added copy. Removes the release too if nothing else refers to it.</summary>
    public async Task UndoAddAsync(int copyId, CancellationToken cancellationToken = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        var copy = await db.Copies.Include(c => c.Release!).ThenInclude(r => r.Copies)
            .Include(c => c.Release!).ThenInclude(r => r.WishlistEntries)
            .FirstOrDefaultAsync(c => c.Id == copyId, cancellationToken);
        if (copy?.Release is null) return;
        var release = copy.Release;
        db.Copies.Remove(copy);
        foreach (var photo in new[] { copy.SleevePhotoPath, copy.LabelPhotoPath, copy.RunoutPhotoPath }) await storage.DeleteAsync(photo, cancellationToken);
        // Re-open wishlist entries this add closed.
        foreach (var w in release.WishlistEntries.Where(w => w.BoughtAt == copy.AddedAt)) w.BoughtAt = null;
        var releaseOrphaned = release.Copies.Count == 1 && release.WishlistEntries.Count == 0
            && !await db.Plays.AnyAsync(p => p.ReleaseId == release.Id, cancellationToken);
        if (releaseOrphaned)
        {
            db.Releases.Remove(release);
            await storage.DeleteAsync(release.CoverPath, cancellationToken);
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private static IQueryable<Release> CandidatesFor(LifeHubDbContext db, IncomingRelease incoming) =>
        db.Releases
            .Include(r => r.Copies)
            .Include(r => r.WishlistEntries)
            .Include(r => r.Identifiers)
            .Include(r => r.Artists).ThenInclude(a => a.Artist)
            .Where(r => (incoming.DiscogsReleaseId != null && r.DiscogsReleaseId == incoming.DiscogsReleaseId)
                        || (incoming.MusicBrainzReleaseId != null && r.MusicBrainzReleaseId == incoming.MusicBrainzReleaseId)
                        || (incoming.GroupId != null && r.GroupId == incoming.GroupId));

    private async Task<(Release Release, OwnershipKind Kind)> FindOrCreateReleaseAsync(LifeHubDbContext db, ReleaseDetails details, DateTime now, CancellationToken ct)
    {
        var s = details.Summary;
        var incoming = new IncomingRelease(s.DiscogsReleaseId ?? details.DiscogsReleaseId, s.MusicBrainzReleaseId ?? details.MusicBrainzReleaseId, s.GroupId);
        var candidates = await CandidatesFor(db, incoming).ToListAsync(ct);
        var ownership = Ownership.Resolve(incoming, candidates);
        if (ownership.Kind == OwnershipKind.SameRelease) return (ownership.ExistingRelease!, ownership.Kind);

        var artistCache = new Dictionary<string, Artist>(StringComparer.OrdinalIgnoreCase);
        foreach (var credit in details.Artists)
        {
            artistCache[credit.Name] = await FindArtistAsync(db, credit, ct) ?? new Artist
            {
                Name = credit.Name,
                SortName = credit.SortName ?? ReleaseFactory.SortNameFor(credit.Name),
                MusicBrainzId = credit.MusicBrainzId,
                DiscogsId = credit.DiscogsId,
            };
        }
        var genreCache = new Dictionary<string, Genre>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in details.Genres)
        {
            genreCache[name] = await db.Genres.FirstOrDefaultAsync(g => g.Name == name, ct) ?? new Genre { Name = name };
        }

        var release = ReleaseFactory.Create(details, c => artistCache[c.Name], n => genreCache[n], now);
        db.Releases.Add(release);
        return (release, ownership.Kind);
    }

    private static async Task<Artist?> FindArtistAsync(LifeHubDbContext db, ArtistCredit credit, CancellationToken ct)
    {
        if (credit.DiscogsId is { } did)
        {
            var byDiscogs = await db.Artists.FirstOrDefaultAsync(a => a.DiscogsId == did, ct);
            if (byDiscogs is not null) return byDiscogs;
        }
        if (credit.MusicBrainzId is { } mbid)
        {
            var byMb = await db.Artists.FirstOrDefaultAsync(a => a.MusicBrainzId == mbid, ct);
            if (byMb is not null) return byMb;
        }
        var byName = await db.Artists.FirstOrDefaultAsync(a => a.Name == credit.Name, ct);
        if (byName is not null)
        {
            // Learn ids from whichever source mentions the artist next.
            byName.DiscogsId ??= credit.DiscogsId;
            byName.MusicBrainzId ??= credit.MusicBrainzId;
        }
        return byName;
    }

    /// <summary>Saves each reading; links it to the pressing's runout identifier when they match exactly.</summary>
    private static void AttachRunoutReadings(Release release, Copy copy, IReadOnlyList<RunoutReading> readings)
    {
        var runouts = release.Identifiers.Where(i => i.Type == IdentifierType.MatrixRunout).ToList();
        foreach (var reading in readings.Where(r => !string.IsNullOrWhiteSpace(r.Text)))
        {
            var matched = runouts.FirstOrDefault(i => RunoutMatcher.Compare(reading.Text, i.Value) == RunoutMatchLevel.Matches);
            copy.RunoutReadings.Add(new CopyRunoutReading { Copy = copy, Side = reading.Side, Text = reading.Text.Trim(), MatchedIdentifier = matched });
        }
    }

    private async Task EnsureCoverAsync(LifeHubDbContext db, Release release, ReleaseDetails details, CancellationToken ct)
    {
        if (release.CoverPath is not null) return;
        var largeUrl = details.CoverLargeUrl ?? details.CoverThumbnailUrl;
        if (largeUrl is null) return;
        try
        {
            var large = await images.FetchAsync(largeUrl, ct);
            if (large is null) return;
            var thumb = details.CoverThumbnailUrl is { } t && t != largeUrl ? await images.FetchAsync(t, ct) : null;
            release.CoverPath = await storage.SaveCoverAsync(release.Id, large, thumb, ct);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
        {
            // A missing cover never blocks adding a record; the tile shows a placeholder.
            LogCoverFailed(logger, release.Id, ex.Message);
        }
    }

    private static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    [LoggerMessage(Level = LogLevel.Information, Message = "Added copy to release {ReleaseId} ({Kind})")]
    private static partial void LogAdded(ILogger logger, int releaseId, OwnershipKind kind);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cover download failed for release {ReleaseId}: {Error}")]
    private static partial void LogCoverFailed(ILogger logger, int releaseId, string error);
}
