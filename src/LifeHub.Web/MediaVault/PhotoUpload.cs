using LifeHub.Core.MediaVault.Storage;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace LifeHub.Web.MediaVault;

/// <summary>A photo picked on a page, resized in the browser so a 12 MP phone photo arrives as a few hundred KB.</summary>
public static class PhotoUpload
{
    private const string Jpeg = "image/jpeg";

    /// <summary>The longest side kept for a photo saved with a record or a copy.</summary>
    public const int SavedSide = 1600;

    /// <summary>
    /// How long the browser gets to resize a photo. It never answers at all for a file it can't open
    /// as a picture (a damaged one, or a HEIC photo outside Safari), so waiting longer doesn't help.
    /// </summary>
    private static readonly TimeSpan ResizeWait = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Throws <see cref="InvalidOperationException"/> when the browser can't open the file as a picture, and
    /// <see cref="IOException"/> when it's over <paramref name="maxMegabytes"/> even after resizing. Pages catch both.
    /// </summary>
    public static Task<StoredImage> ReadAsync(IBrowserFile file, int maxSide = SavedSide, int maxMegabytes = 8)
    {
        ArgumentNullException.ThrowIfNull(file);
        return ReadResizedAsync(file.RequestImageFileAsync(Jpeg, maxSide, maxSide).AsTask(), maxMegabytes, ResizeWait);
    }

    /// <summary>The rest of <see cref="ReadAsync"/>, once the browser has been asked to resize the photo.</summary>
    public static async Task<StoredImage> ReadResizedAsync(Task<IBrowserFile> resizing, int maxMegabytes, TimeSpan wait)
    {
        ArgumentNullException.ThrowIfNull(resizing);
        IBrowserFile resized;
        try
        {
            resized = await resizing.WaitAsync(wait);
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException or JSException)
        {
            throw new InvalidOperationException("The browser couldn't open that file as a picture.", ex);
        }
        await using var stream = resized.OpenReadStream(maxMegabytes * 1024L * 1024);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return new StoredImage(buffer.ToArray(), Jpeg);
    }
}
