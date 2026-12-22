using LifeHub.Core.Closet;
using LifeHub.Core.MediaVault.Photos;
using LifeHub.Core.MediaVault.Storage;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LifeHub.Infrastructure.Closet;

/// <summary>
/// Reads closet photos one at a time in the background. A small server takes up to a minute or two per photo, so the
/// owner photographs a stack of clothes, puts the phone away and checks the results later.
/// </summary>
public sealed partial class ClosetPhotoReader(ClosetService closet, IClothingReader reader, IMediaStorage storage, ILogger<ClosetPhotoReader> logger)
{
    /// <summary>After this many failures in a row the reader is taken to be down, and the rest wait for the next round.</summary>
    private const int FailuresBeforeStopping = 2;

    /// <summary>Reads every waiting photo once, photos added meanwhile included. Returns how many pieces were read.</summary>
    public async Task<int> ReadWaitingAsync(CancellationToken ct)
    {
        if (reader.State != PhotoReaderState.Ready) return 0;
        var tried = new HashSet<int>();
        int read = 0, failedInARow = 0;
        while (failedInARow < FailuresBeforeStopping && await closet.NextToReadAsync(tried, ct) is { } item)
        {
            tried.Add(item.Id);
            var ok = true;
            if (item.PhotoWaiting) ok = await ReadAsync(item.Id, ClothingPhoto.Piece, item.PhotoPath!, ct);
            if (ok && item.TagWaiting) ok = await ReadAsync(item.Id, ClothingPhoto.Tag, item.TagPhotoPath!, ct);
            if (ok) read++;
            else LogFailed(logger, item.Id);
            failedInARow = ok ? 0 : failedInARow + 1;
        }
        return read;
    }

    private async Task<bool> ReadAsync(int id, ClothingPhoto shows, string path, CancellationToken ct)
    {
        // A photo that's gone can't be read later either: an empty reading leaves the piece to the owner.
        var reading = await LoadAsync(path, ct) is { } photo ? await reader.ReadAsync(photo, shows, ct) : new ClothingReading();
        await closet.SaveReadingAsync(id, shows, path, reading, ct);
        return reading is not null;
    }

    private async Task<StoredImage?> LoadAsync(string path, CancellationToken ct)
    {
        if (storage.Open(path, thumbnail: false) is not { } file) return null;
        await using var content = file.Content;
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        return new StoredImage(buffer.ToArray(), file.ContentType);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Closet: a photo of piece {Id} couldn't be read this time.")]
    private static partial void LogFailed(ILogger logger, int id);
}

/// <summary>Runs <see cref="ClosetPhotoReader"/> when a photo is added, and every 30 minutes for ones that failed.</summary>
public sealed partial class ClosetPhotoReadingService(ClosetPhotoReader reader, ClosetSignal signal, ILogger<ClosetPhotoReadingService> logger) : BackgroundService
{
    private static readonly TimeSpan Round = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Let startup (migrations, seeding) finish first.
        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken).ConfigureAwait(false);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Closet: reading photos failed this round.")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);
}
