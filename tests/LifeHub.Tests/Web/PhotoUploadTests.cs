using LifeHub.Web.MediaVault;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace LifeHub.Tests.Web;

/// <summary>
/// Every page that takes a photo catches IOException and InvalidOperationException and says so. Anything
/// else ends the page, so a file the browser can't open has to arrive as one of those two.
/// </summary>
public class PhotoUploadTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task A_photo_comes_back_as_the_resized_jpeg()
    {
        var image = await PhotoUpload.ReadResizedAsync(Task.FromResult<IBrowserFile>(new Resized()), 6, Wait);
        Assert.Equal([1, 2, 3], image.Bytes);
        Assert.Equal("image/jpeg", image.ContentType);
    }

    [Fact]
    public async Task A_file_the_browser_never_opens_is_given_up_on() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            PhotoUpload.ReadResizedAsync(new TaskCompletionSource<IBrowserFile>().Task, 6, TimeSpan.FromMilliseconds(20)));

    [Fact]
    public async Task A_browser_error_or_its_own_timeout_reads_as_not_a_picture()
    {
        foreach (var error in new Exception[] { new JSException("not an image"), new TaskCanceledException() })
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                PhotoUpload.ReadResizedAsync(Task.FromException<IBrowserFile>(error), 6, Wait));
        }
    }

    [Fact]
    public async Task A_photo_too_large_even_resized_is_an_io_error()
    {
        var large = Task.FromResult<IBrowserFile>(new Resized { Size = 7 * 1024 * 1024 });
        await Assert.ThrowsAsync<IOException>(() => PhotoUpload.ReadResizedAsync(large, 6, Wait));
    }

    private sealed class Resized : IBrowserFile
    {
        public string Name => "photo.jpg";
        public DateTimeOffset LastModified => default;
        public long Size { get; init; } = 3;
        public string ContentType => "image/jpeg";

        public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) =>
            Size > maxAllowedSize ? throw new IOException("too large") : new MemoryStream([1, 2, 3]);
    }
}
