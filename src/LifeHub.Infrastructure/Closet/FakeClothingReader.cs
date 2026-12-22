using System.Security.Cryptography;
using LifeHub.Core.Closet;
using LifeHub.Core.MediaVault.Photos;
using LifeHub.Core.MediaVault.Storage;

namespace LifeHub.Infrastructure.Closet;

/// <summary>
/// The offline reader for tests, development and the public demo. It never looks at the picture: the photo's bytes
/// pick one of a few made-up pieces, so the same photo always reads the same.
/// </summary>
public sealed class FakeClothingReader(TimeSpan? latency = null) : IClothingReader
{
    private static readonly ClothingReading[] Pieces =
    [
        new() { Kind = ClothingKind.Shirt, Color = ClothingColor.Red, SecondColor = ClothingColor.Black, Pattern = ClothingPattern.Plaid },
        new() { Kind = ClothingKind.Tee, Color = ClothingColor.Navy, Pattern = ClothingPattern.Solid, Unsure = [ClosetFields.Color] },
        new() { Kind = ClothingKind.Hoodie, Color = ClothingColor.Gray, Pattern = ClothingPattern.Graphic, Brand = "Northfield", Unsure = [ClosetFields.Brand] },
        new() { Kind = ClothingKind.Jeans, Color = ClothingColor.Blue, Pattern = ClothingPattern.Solid },
    ];

    private static readonly ClothingReading[] Tags =
    [
        new() { Brand = "Northfield", Size = "M", Material = "100% cotton" },
        new() { Brand = "Alder & Co", Size = "32x30", Material = "98% cotton, 2% elastane", Unsure = [ClosetFields.Size] },
    ];

    private readonly TimeSpan _latency = latency ?? TimeSpan.FromSeconds(2);

    public PhotoReaderState State => PhotoReaderState.Ready;
    public string Name => "sample reader (demo, no model)";

    public async Task<ClothingReading?> ReadAsync(StoredImage photo, ClothingPhoto shows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(photo);
        await Task.Delay(_latency, cancellationToken);
        var list = shows == ClothingPhoto.Piece ? Pieces : Tags;
        return list[SHA256.HashData(photo.Bytes)[0] % list.Length];
    }
}
