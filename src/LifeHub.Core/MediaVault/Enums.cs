namespace LifeHub.Core.MediaVault;

public enum MediaType
{
    Music,
    Game,
    Book,
    Movie,
}

/// <summary>The physical format of a whole release (one pressing/edition).</summary>
public enum ReleaseFormat
{
    Vinyl,
    CD,
    Cassette,
    Cartridge,
    Disc,
    Hardcover,
    Paperback,
    Other,
}

public enum ArtistRole
{
    Primary,
    Featured,
    Author,
    Developer,
}

/// <summary>Identifier kinds as Discogs reports them.</summary>
public enum IdentifierType
{
    Barcode,
    MatrixRunout,
    LabelCode,
    RightsSociety,
    MasteringSid,
    MouldSid,
    PressingPlant,
    Other,
}

/// <summary>Goldmine grading as used by Discogs, best first. Null on a copy means "Needs grading".</summary>
public enum MediaCondition
{
    Mint,
    NearMint,
    VeryGoodPlus,
    VeryGood,
    GoodPlus,
    Good,
    Fair,
    Poor,
}

/// <summary>Sleeve grading: the Goldmine scale plus the sleeve-only values Discogs allows.</summary>
public enum SleeveCondition
{
    Mint,
    NearMint,
    VeryGoodPlus,
    VeryGood,
    GoodPlus,
    Good,
    Fair,
    Poor,
    Generic,
    NotGraded,
    NoCover,
}

public enum CopySource
{
    Scan,
    DiscogsImport,
    List,
    Manual,
    ShelfSession,
    /// <summary>Added from "From a photo" (snap to add).</summary>
    Photo,
}

/// <summary>How a copy came to be in the collection. Null = not said (treated as bought).</summary>
public enum Acquisition
{
    Bought,
    Gift,
    Inherited,
    /// <summary>Not known where it came from.</summary>
    Unknown,
}

public enum PlaySource
{
    Manual,
    NfcTag,
    Spotify,
    Steam,
    Shortcut,
}

public enum WishlistPriority
{
    Low,
    Medium,
    High,
}

public enum MatchKind
{
    Barcode,
    Photo,
    Text,
}

public enum MatchStatus
{
    Waiting,
    Resolved,
    Dismissed,
}
