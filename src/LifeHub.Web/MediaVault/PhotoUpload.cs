using LifeHub.Core.MediaVault.Storage;
using Microsoft.AspNetCore.Components.Forms;

namespace LifeHub.Web.MediaVault;

/// <summary>A photo picked on a page, resized in the browser so a 12 MP phone photo arrives as a few hundred KB.</summary>
public static class PhotoUpload
{
    private const string Jpeg = "image/jpeg";

    /// <summary>The longest side kept for a photo saved with a record or a copy.</summary>
    public const int SavedSide = 1600;

    /// <summary>Throws <see cref="IOException"/> when it's over <paramref name="maxMegabytes"/> even after resizing.</summary>
    public static async Task<StoredImage> ReadAsync(IBrowserFile file, int maxSide = SavedSide, int maxMegabytes = 8)
    {
        ArgumentNullException.ThrowIfNull(file);
        var resized = await file.RequestImageFileAsync(Jpeg, maxSide, maxSide);
        await using var stream = resized.OpenReadStream(maxMegabytes * 1024L * 1024);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return new StoredImage(buffer.ToArray(), Jpeg);
    }
}
