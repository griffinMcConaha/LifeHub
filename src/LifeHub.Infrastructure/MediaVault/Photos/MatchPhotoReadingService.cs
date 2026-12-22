using LifeHub.Core.MediaVault.Photos;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.MediaVault.Library;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.MediaVault.Photos;

/// <summary>
/// Reads Match later photo entries in the background and keeps the likely pressings with each,
/// so the queue becomes a list of "is it this one?" rather than empty rows. One entry at a time,
/// since a local model on a small server is slow. Only suggests; nothing is added.
/// </summary>
public sealed partial class MatchPhotoReader(MatchQueue queue, PhotoLookup lookup, IMediaStorage storage, ILogger<MatchPhotoReader> logger)
{
    /// <summary>Reads every waiting photo entry once. Returns how many were read.</summary>
    public async Task<int> ReadWaitingAsync(CancellationToken cancellationToken)
    {
        if (lookup.ReaderState != PhotoReaderState.Ready) return 0;
        var read = 0;
        foreach (var entry in await queue.UnreadPhotosAsync(cancellationToken))
        {
            var photos = new[] { entry.PhotoPath, entry.SecondPhotoPath }
                .Select((path, i) => (Image: Load(path), Hint: i == 0 ? PhotoSubject.Unknown : PhotoSubject.Label))
                .Where(p => p.Image is not null)
                .Select(p => new SnapPhoto(p.Image!, null, p.Hint))
                .ToList();
            if (photos.Count == 0)
            {
                await queue.SaveReadingAsync(entry.Id, null, [], cancellationToken);
                continue;
            }

            var result = await lookup.FindInBackgroundAsync(photos, cancellationToken);
            if (result.ModelFailed && !result.Reading.HasAnything)
            {
                LogFailed(logger, entry.Id);
                await queue.ReadFailedAsync(entry.Id, cancellationToken);
                continue;
            }
            var suggestions = MatchSuggestion.From(result.Ranking, result.Tried);
            await queue.SaveReadingAsync(entry.Id, PhotoSearch.Describe(result.Reading), suggestions, cancellationToken);
            read++;
        }
        return read;
    }

    private StoredImage? Load(string? path)
    {
        if (path is null || storage.Open(path, thumbnail: false) is not { } file) return null;
        using var content = file.Content;
        using var buffer = new MemoryStream();
        content.CopyTo(buffer);
        return new StoredImage(buffer.ToArray(), file.ContentType);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Match later: entry {Id} couldn't be read this time; it will be tried again.")]
    private static partial void LogFailed(ILogger logger, int id);
}

/// <summary>Runs <see cref="MatchPhotoReader"/> when a photo entry is saved, and every 30 minutes for retries.</summary>
public sealed partial class MatchPhotoReadingService(MatchPhotoReader reader, MatchPhotoSignal signal, ILogger<MatchPhotoReadingService> logger) : BackgroundService
{
    private static readonly TimeSpan Round = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Let startup (migrations, seeding) finish first.
        await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken).ConfigureAwait(false);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await reader.ReadWaitingAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogRoundFailed(logger, ex);
            }
            try
            {
                await signal.WaitAsync(Round, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Match later: reading photos failed this round.")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);
}
