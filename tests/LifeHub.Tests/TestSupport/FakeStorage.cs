using LifeHub.Core.MediaVault.Storage;

namespace LifeHub.Tests.TestSupport;

public sealed class InMemoryStorage : IMediaStorage
{
    public Dictionary<string, StoredImage> Files { get; } = [];

    public Task<string> SaveCoverAsync(int releaseId, StoredImage large, StoredImage? thumbnail, CancellationToken cancellationToken)
    {
        var path = $"covers/{releaseId}{large.Extension}";
        Files[path] = large;
        return Task.FromResult(path);
    }

    public Task<string> SavePhotoAsync(PhotoKind kind, StoredImage image, CancellationToken cancellationToken) =>
        SavePhotoAsync(kind, image, null, cancellationToken);

    public Task<string> SavePhotoAsync(PhotoKind kind, StoredImage image, StoredImage? thumbnail, CancellationToken cancellationToken)
    {
        var path = $"photos/{kind}-{Files.Count}{image.Extension}";
        Files[path] = image;
        return Task.FromResult(path);
    }

    public (Stream Content, string ContentType)? Open(string relativePath, bool thumbnail) =>
        Files.TryGetValue(relativePath, out var f) ? (new MemoryStream(f.Bytes), f.ContentType) : null;

    public Task DeleteAsync(string? relativePath, CancellationToken cancellationToken)
    {
        if (relativePath is not null) Files.Remove(relativePath);
        return Task.CompletedTask;
    }
}

public sealed class StubImageFetcher : IImageFetcher
{
    public int Calls { get; private set; }

    public Task<StoredImage?> FetchAsync(Uri url, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult<StoredImage?>(new StoredImage([1, 2, 3], "image/jpeg"));
    }
}

public sealed class FixedClock(DateTime utcNow) : TimeProvider
{
    public DateTime Now { get; set; } = utcNow;
    public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);
}
