using LifeHub.Core.MediaVault.Photos;
using LifeHub.Core.MediaVault.Storage;

namespace LifeHub.Core.Closet;

/// <summary>Which of a piece's two photos is being read.</summary>
public enum ClothingPhoto
{
    /// <summary>The whole piece: what it is, its color and pattern.</summary>
    Piece,
    /// <summary>The sewn-in or printed tag: brand, size and fabric.</summary>
    Tag,
}

/// <summary>What a reader made out on one photo. Anything it couldn't is left out rather than guessed.</summary>
public sealed record ClothingReading
{
    public ClothingKind? Kind { get; init; }
    public ClothingColor? Color { get; init; }
    public ClothingColor? SecondColor { get; init; }
    public ClothingPattern? Pattern { get; init; }
    public string? Brand { get; init; }
    public string? Size { get; init; }
    public string? Material { get; init; }

    /// <summary>The fields worth a second look (<see cref="ClosetFields"/>).</summary>
    public IReadOnlyList<string> Unsure { get; init; } = [];
}

/// <summary>The field names used in <see cref="ClothingItem.Unsure"/> and in what the model answers.</summary>
public static class ClosetFields
{
    public const string Kind = "kind", Color = "color", SecondColor = "second_color", Pattern = "pattern", Brand = "brand", Size = "size", Material = "material";
}

/// <summary>Reads one photo of a piece of clothing. Null when it couldn't be read this time.</summary>
public interface IClothingReader
{
    PhotoReaderState State { get; }
    string Name { get; }
    Task<ClothingReading?> ReadAsync(StoredImage photo, ClothingPhoto shows, CancellationToken cancellationToken);
}
