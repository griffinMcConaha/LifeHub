using LifeHub.Core.MediaVault.Lookup;
using LifeHub.Core.MediaVault.Photos;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.MediaVault.Lookup;

namespace LifeHub.Infrastructure.MediaVault.Photos;

/// <summary>One photo from "From a photo": the image, a barcode the device decoded from it, and what the owner said it shows.</summary>
public sealed record SnapPhoto(StoredImage Image, string? DeviceBarcode, PhotoSubject Hint = PhotoSubject.Unknown);

public enum PhotoPhase { Reading, Searching, Done }

/// <summary>What the add page shows while a photo is worked on.</summary>
public sealed record PhotoProgress(PhotoPhase Phase, string Message, SourceStatus? Source = null);

public sealed record PhotoLookupResult(
    PhotoReading Reading,
    IReadOnlyList<PhotoQuery> Tried,
    IReadOnlyList<LookupMatch> Matches,
    IReadOnlyList<PhotoMatch> Ranking,
    bool AnyFailed,
    bool ModelUsed,
    bool ModelFailed)
{
    /// <summary>What each photo shows, in the order given (from the reader, else the owner's hint).</summary>
    public IReadOnlyList<PhotoSubject> Subjects { get; init; } = [];

    /// <summary>The query a later "Search again" should repeat: the most precise one that found something, else the first tried.</summary>
    public LookupQuery? BestQuery =>
        Tried.FirstOrDefault(q => Ranking.Any(r => r.Agrees.Contains(q.From)))?.Query ?? Tried.FirstOrDefault()?.Query;
}

/// <summary>
/// Photo to candidates: a barcode decoded on the device first (exact, free, no model), then the
/// photo reader for everything else, then searches in order of precision through the same
/// <see cref="LookupCoordinator"/> every other add method uses. Candidates come back ranked by how
/// many printed details they agree with. Nothing is picked or added here.
/// </summary>
public sealed class PhotoLookup(LookupCoordinator lookup, IRecordPhotoReader reader)
{
    public PhotoReaderState ReaderState => reader.State;
    public string ReaderName => reader.Name;

    /// <summary>Starts loading the reader in the background, so a photo the owner is about to send doesn't wait for it.</summary>
    public void WarmUp()
    {
        if (reader.State == PhotoReaderState.Ready) _ = reader.WarmUpAsync(CancellationToken.None);
    }

    /// <summary>The demo's sample reader, which reads every photo as one of the sample records.</summary>
    public bool ReaderIsSample => reader is FakeRecordPhotoReader;

    public Task<PhotoLookupResult> FindAsync(IReadOnlyList<SnapPhoto> photos, Action<PhotoProgress> progress, CancellationToken cancellationToken = default) =>
        FindAsync(photos, progress, reader.ReadAsync, cancellationToken);

    /// <summary>The same with nobody watching: no progress, and a slow reader gets longer to answer.</summary>
    public Task<PhotoLookupResult> FindInBackgroundAsync(IReadOnlyList<SnapPhoto> photos, CancellationToken cancellationToken) =>
        FindAsync(photos, _ => { }, reader.ReadInBackgroundAsync, cancellationToken);

    private async Task<PhotoLookupResult> FindAsync(
        IReadOnlyList<SnapPhoto> photos, Action<PhotoProgress> progress,
        Func<StoredImage, PhotoSubject, CancellationToken, Task<PhotoReading?>> readPhoto, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(photos);
        ArgumentNullException.ThrowIfNull(progress);

        var reading = photos.Where(p => !string.IsNullOrWhiteSpace(p.DeviceBarcode))
            .Select(p => PhotoReading.FromDeviceBarcode(p.DeviceBarcode!))
            .Aggregate(PhotoReading.Empty, PhotoReading.Merge);

        var subjects = photos.Select(p => p.Hint).ToArray();

        // 1. A barcode the device decoded pins the pressing on its own: no model needed.
        PhotoLookupResult? byBarcode = null;
        if (reading.Barcode is not null)
        {
            byBarcode = await SearchAsync(reading, progress, cancellationToken) with { Subjects = subjects };
            if (byBarcode.Ranking.Any(r => r.PinsPressing)) return byBarcode;
        }

        // 2. The reader, one photo at a time, merged.
        if (reader.State != PhotoReaderState.Ready || photos.Count == 0)
        {
            return byBarcode ?? Empty(reading) with { Subjects = subjects };
        }
        var modelFailed = false;
        for (var i = 0; i < photos.Count; i++)
        {
            progress(new PhotoProgress(PhotoPhase.Reading, photos.Count > 1 ? $"Reading photo {i + 1} of {photos.Count}…" : "Reading the photo…"));
            var read = await readPhoto(photos[i].Image, photos[i].Hint, cancellationToken);
            if (read is null)
            {
                modelFailed = true;
                continue;
            }
            if (read.Subject != PhotoSubject.Unknown) subjects[i] = read.Subject;
            reading = PhotoReading.Merge(reading, read);
        }

        var result = await SearchAsync(reading, progress, cancellationToken);
        return result with { ModelUsed = true, ModelFailed = modelFailed, Subjects = subjects };
    }

    /// <summary>Searches with a reading as it stands (also after the owner corrects it): most precise first, stopping once a pressing is pinned.</summary>
    public async Task<PhotoLookupResult> SearchAsync(PhotoReading reading, Action<PhotoProgress> progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(progress);
        var plan = PhotoSearch.Plan(reading);
        var tried = new List<PhotoQuery>();
        var found = new Dictionary<string, LookupMatch>(StringComparer.Ordinal);
        var anyFailed = false;
        IReadOnlyList<PhotoMatch> ranking = [];

        foreach (var q in plan)
        {
            tried.Add(q);
            progress(new PhotoProgress(PhotoPhase.Searching, $"Searching by {q.From}…"));
            var matches = await lookup.SearchAsync(q.Query, status =>
            {
                if (status.State == SourceState.Failed) anyFailed = true;
                progress(new PhotoProgress(PhotoPhase.Searching, $"Searching by {q.From}…", status));
            }, cancellationToken);
            foreach (var m in matches) found.TryAdd(m.Candidate.Key, m);
            ranking = PhotoSearch.Rank(found.Values.Select(m => m.Candidate), reading);
            if (ranking.Count > 0 && ranking[0].PinsPressing) break;
        }

        progress(new PhotoProgress(PhotoPhase.Done, ranking.Count == 1 ? "1 result" : $"{ranking.Count} results"));
        var ordered = ranking.Select(r => found[r.Candidate.Key]).ToList();
        return new PhotoLookupResult(reading, tried, ordered, ranking, anyFailed, ModelUsed: false, ModelFailed: false);
    }

    /// <summary>Reads only the runout text off one photo; null when there's no reader or it couldn't read.</summary>
    public async Task<IReadOnlyList<RunoutSideReading>?> ReadRunoutAsync(StoredImage photo, CancellationToken cancellationToken = default)
    {
        if (reader.State != PhotoReaderState.Ready) return null;
        var read = await reader.ReadAsync(photo, PhotoSubject.Runout, cancellationToken);
        // The demo's sample reader hands back every side of its sample record at once, on purpose.
        return read is null ? null : ReaderIsSample ? read.Runouts : OneSide(read.Runouts);
    }

    /// <summary>
    /// One photo of the dead wax shows one face of the disc, so one side. A small model sometimes
    /// splits one etching into several "sides" ("SVBB-1-11307 G24", "K", "MASTERED BY"); put the
    /// pieces back together, in order, under the first side it named.
    /// </summary>
    public static IReadOnlyList<RunoutSideReading> OneSide(IReadOnlyList<RunoutSideReading> sides)
    {
        ArgumentNullException.ThrowIfNull(sides);
        if (sides.Count <= 1) return sides;
        return [new RunoutSideReading(sides[0].Side, string.Join(' ', sides.Select(s => s.Text)), sides.Min(s => s.Confidence))];
    }

    private static PhotoLookupResult Empty(PhotoReading reading) => new(reading, [], [], [], false, false, false);
}
