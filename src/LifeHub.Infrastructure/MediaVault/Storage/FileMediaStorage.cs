using System.Security.Cryptography;
using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace LifeHub.Infrastructure.MediaVault.Storage;

/// <summary>
/// Files under &lt;StoragePath&gt;/covers and &lt;StoragePath&gt;/photos. Paths handed out are
/// relative, generated here (never from user input) and validated again on read.
/// </summary>
public sealed class FileMediaStorage(IOptions<LifeHubOptions> options) : IMediaStorage
{
    private static readonly string[] AllowedRoots = ["covers", "photos"];
    private string Root => options.Value.StoragePath;

    public async Task<string> SaveCoverAsync(int releaseId, StoredImage large, StoredImage? thumbnail, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(large);
        var stamp = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
        var relative = $"covers/{releaseId}-{stamp}{large.Extension}";
        await WriteAsync(relative, large.Bytes, cancellationToken);
        var thumb = thumbnail ?? large;
        await WriteAsync(ThumbnailPath(relative, thumb.Extension), thumb.Bytes, cancellationToken);
        return relative;
    }

    public Task<string> SavePhotoAsync(PhotoKind kind, StoredImage image, CancellationToken cancellationToken) =>
        SavePhotoAsync(kind, image, thumbnail: null, cancellationToken);

    public async Task<string> SavePhotoAsync(PhotoKind kind, StoredImage image, StoredImage? thumbnail, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        var name = $"{kind.ToString().ToLowerInvariant()}-{DateTime.UtcNow:yyyyMMddHHmmss}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant()}{image.Extension}";
        var relative = $"photos/{name}";
        await WriteAsync(relative, image.Bytes, cancellationToken);
        if (thumbnail is not null) await WriteAsync(ThumbnailPath(relative, thumbnail.Extension), thumbnail.Bytes, cancellationToken);
        return relative;
    }

    public (Stream Content, string ContentType)? Open(string relativePath, bool thumbnail)
    {
        var full = Resolve(relativePath);
        if (full is null) return null;
        if (thumbnail)
        {
            var dir = Path.GetDirectoryName(full)!;
            var stem = Path.GetFileNameWithoutExtension(full);
            var thumbFile = Directory.Exists(dir) ? Directory.EnumerateFiles(dir, stem + ".thumb.*").FirstOrDefault() : null;
            if (thumbFile is not null) full = thumbFile;
        }
        if (!File.Exists(full)) return null;
        return (File.OpenRead(full), ContentTypeFor(full));
    }

    public Task DeleteAsync(string? relativePath, CancellationToken cancellationToken)
    {
        var full = relativePath is null ? null : Resolve(relativePath);
        if (full is null) return Task.CompletedTask;
        if (File.Exists(full)) File.Delete(full);
        var dir = Path.GetDirectoryName(full)!;
        if (Directory.Exists(dir))
        {
            foreach (var thumb in Directory.EnumerateFiles(dir, Path.GetFileNameWithoutExtension(full) + ".thumb.*")) File.Delete(thumb);
        }
        return Task.CompletedTask;
    }

    internal static string ThumbnailPath(string relative, string extension) =>
        Path.ChangeExtension(relative, null) + ".thumb" + extension;

    /// <summary>Maps a relative path to a file inside the storage root, or null if it would escape it.</summary>
    internal string? Resolve(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath)) return null;
        var normalized = relativePath.Replace('\\', '/').TrimStart('/');
        var first = normalized.Split('/')[0];
        if (!AllowedRoots.Contains(first, StringComparer.Ordinal)) return null;
        var root = Path.GetFullPath(Root);
        var full = Path.GetFullPath(Path.Combine(root, normalized));
        return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? full : null;
    }

    private async Task WriteAsync(string relative, byte[] bytes, CancellationToken ct)
    {
        var full = Resolve(relative) ?? throw new InvalidOperationException("Invalid storage path.");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllBytesAsync(full, bytes, ct);
    }

    private static string ContentTypeFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".webp" => "image/webp",
        ".svg" => "image/svg+xml",
        _ => "image/jpeg",
    };
}
