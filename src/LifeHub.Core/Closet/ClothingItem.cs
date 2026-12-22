namespace LifeHub.Core.Closet;

/// <summary>What a piece is. Few and plain on purpose: a small model picks one of these from a photo.</summary>
public enum ClothingKind
{
    Tee,
    LongSleeve,
    Polo,
    /// <summary>Anything that buttons up, flannels included.</summary>
    Shirt,
    Jersey,
    Sweater,
    Hoodie,
    Jacket,
    Coat,
    Jeans,
    Pants,
    Joggers,
    Shorts,
    Sneakers,
    Boots,
    DressShoes,
    Sandals,
    Hat,
    Belt,
    Accessory,
    Other,
}

/// <summary>The sections the closet is shown in.</summary>
public enum ClothingGroup
{
    Tops,
    Layers,
    Bottoms,
    Shoes,
    Extras,
}

public enum ClothingColor
{
    Black,
    White,
    Gray,
    Navy,
    Blue,
    LightBlue,
    Green,
    Olive,
    Brown,
    Tan,
    Cream,
    Red,
    Burgundy,
    Orange,
    Yellow,
    Pink,
    Purple,
    Multicolor,
}

public enum ClothingPattern
{
    Solid,
    Striped,
    Plaid,
    Graphic,
    Camo,
    Patterned,
}

/// <summary>
/// One piece of clothing. A photographed piece starts unchecked: the photo reader fills in what it can see, and it
/// counts as the owner's own only once they've saved it. The reader never changes a checked piece.
/// </summary>
public class ClothingItem
{
    public const int NameLength = 120, BrandLength = 60, SizeLength = 20, MaterialLength = 120, NotesLength = 1000;

    public int Id { get; set; }

    /// <summary>The owner's own name for it ("Dad's flannel"). Null shows a name made from the details.</summary>
    public string? Name { get; set; }

    public ClothingKind Kind { get; set; } = ClothingKind.Other;
    public ClothingColor? Color { get; set; }
    public ClothingColor? SecondColor { get; set; }
    public ClothingPattern? Pattern { get; set; }
    public string? Brand { get; set; }

    /// <summary>As the tag says it: "M", "32x30", "10.5". Only ever read from a tag or typed, never judged from the piece.</summary>
    public string? Size { get; set; }

    /// <summary>As the tag says it ("100% cotton"). Fabric can't be told reliably from a photo of the piece.</summary>
    public string? Material { get; set; }

    public string? Notes { get; set; }

    public string? PhotoPath { get; set; }

    /// <summary>When the photo was read or given up on. Null with a photo = still to read.</summary>
    public DateTime? PhotoReadAt { get; set; }

    public string? TagPhotoPath { get; set; }

    /// <summary>When the tag's photo was read or given up on. Null with a tag photo = still to read.</summary>
    public DateTime? TagReadAt { get; set; }

    /// <summary>Failed tries at the photo being read now.</summary>
    public int ReadAttempts { get; set; }

    /// <summary>Field names the reader was unsure of, comma-separated, until the owner has checked the piece.</summary>
    public string? Unsure { get; set; }

    /// <summary>The owner has looked at the details and saved them.</summary>
    public bool Checked { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public bool PhotoWaiting => PhotoPath is not null && PhotoReadAt is null;
    public bool TagWaiting => TagPhotoPath is not null && TagReadAt is null;

    /// <summary>A photo of it is still to be read.</summary>
    public bool Reading => PhotoWaiting || TagWaiting;
}

/// <summary>What the owner typed or picked for a piece.</summary>
public sealed record ClothingEdit
{
    public string? Name { get; init; }
    public ClothingKind Kind { get; init; } = ClothingKind.Other;
    public ClothingColor? Color { get; init; }
    public ClothingColor? SecondColor { get; init; }
    public ClothingPattern? Pattern { get; init; }
    public string? Brand { get; init; }
    public string? Size { get; init; }
    public string? Material { get; init; }
    public string? Notes { get; init; }
}
