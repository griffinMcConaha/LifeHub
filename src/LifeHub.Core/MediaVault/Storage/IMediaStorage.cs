namespace LifeHub.Core.MediaVault.Storage;

public sealed record StoredImage(byte[] Bytes, string ContentType)
{
    public string Extension => ContentType switch
    {
        "image/png" => ".png",
        "image/webp" => ".webp",
        "image/svg+xml" => ".svg",
        _ => ".jpg",
    };
}

public enum PhotoKind
{
    Sleeve,
    Label,
    Runout,
    MatchLater,
    /// <summary>A piece of clothing (the Closet).</summary>
    Clothing,
    ClothingTag,
}

/// <summary>
/// Covers and photos on our own storage. Covers are downloaded once and served from here:
/// the browser never loads an image from MusicBrainz, the Cover Art Archive or Discogs.
/// </summary>
public interface IMediaStorage
{
    /// <summary>Stores a cover (large plus optional thumbnail) and returns the relative path for <c>Release.CoverPath</c>.</summary>
    Task<string> SaveCoverAsync(int releaseId, StoredImage large, StoredImage? thumbnail, CancellationToken cancellationToken);

    /// <summary>Stores one of the owner's own photos (already resized in the browser) and returns its relative path.</summary>
    Task<string> SavePhotoAsync(PhotoKind kind, StoredImage image, CancellationToken cancellationToken);

    /// <summary>The same with a small version beside it, for pages that show many photos at once.</summary>
    Task<string> SavePhotoAsync(PhotoKind kind, StoredImage image, StoredImage? thumbnail, CancellationToken cancellationToken);

    /// <summary>Opens a stored file, or its thumbnail when it has one. Null when it doesn't exist.</summary>
    (Stream Content, string ContentType)? Open(string relativePath, bool thumbnail);

    Task DeleteAsync(string? relativePath, CancellationToken cancellationToken);
}

/// <summary>Downloads an image once (real) or produces a fixture image (fake).</summary>
public interface IImageFetcher
{
    Task<StoredImage?> FetchAsync(Uri url, CancellationToken cancellationToken);
}
