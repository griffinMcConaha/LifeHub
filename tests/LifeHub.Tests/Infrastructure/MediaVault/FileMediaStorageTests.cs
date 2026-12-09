using LifeHub.Core.MediaVault.Storage;
using LifeHub.Infrastructure.MediaVault.Storage;
using LifeHub.Infrastructure.Options;

namespace LifeHub.Tests.Infrastructure.MediaVault;

public sealed class FileMediaStorageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lifehub-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FileMediaStorage _storage;

    public FileMediaStorageTests() =>
        _storage = new FileMediaStorage(Microsoft.Extensions.Options.Options.Create(new LifeHubOptions { StoragePath = _root }));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task Covers_keep_a_large_copy_and_a_thumbnail()
    {
        var path = await _storage.SaveCoverAsync(7, new StoredImage([1, 1], "image/jpeg"), new StoredImage([2], "image/jpeg"), default);

        using (var large = _storage.Open(path, thumbnail: false)!.Value.Content) Assert.Equal(2, large.Length);
        using (var thumb = _storage.Open(path, thumbnail: true)!.Value.Content) Assert.Equal(1, thumb.Length);
        await _storage.DeleteAsync(path, default);
        Assert.Null(_storage.Open(path, thumbnail: false));
    }

    [Theory]
    [InlineData("../secrets.txt")]
    [InlineData("covers/../../etc/passwd")]
    [InlineData("keys/key-1.xml")]
    [InlineData("/etc/passwd")]
    [InlineData("")]
    public void Paths_outside_covers_and_photos_are_refused(string path) => Assert.Null(_storage.Resolve(path));
}
