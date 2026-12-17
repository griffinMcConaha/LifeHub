namespace LifeHub.Core.MediaVault.Entities;

/// <summary>What a collection sticker opens. Stored by name, so the numbers are free to change.</summary>
public enum TagCollection
{
    Vinyl,
    Cds,
    Cassettes,
    Music,
    Movies,
    Games,
    Books,
    Wishlist,
    Everything,
}

/// <summary>
/// An NFC sticker that opens one collection (decision 064). The sticker holds only a short link,
/// <c>/t/{code}</c>; what it opens lives here, so a sticker can be pointed somewhere else without
/// writing it again.
/// </summary>
public class CollectionTag
{
    /// <summary>Codes use lowercase letters and digits, leaving out ones that are easy to misread (0/o, 1/l/i).</summary>
    public const string CodeAlphabet = "abcdefghjkmnpqrstuvwxyz23456789";
    public const int NewCodeLength = 6;
    public const int MinCodeLength = 4;
    public const int MaxCodeLength = 16;
    public const int MaxNameLength = 60;

    public int Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public TagCollection Collection { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastTappedAt { get; set; }

    /// <summary>True for a code this app could have made: 4–16 characters from <see cref="CodeAlphabet"/>, any case.</summary>
    public static bool IsValidCode(string? code) =>
        code is { Length: >= MinCodeLength and <= MaxCodeLength }
        && code.All(c => CodeAlphabet.Contains(char.ToLowerInvariant(c), StringComparison.Ordinal));

    /// <summary>The stored form of a code: lowercase, so a tag app that changes case still matches.</summary>
    public static string NormalizeCode(string code) => code.Trim().ToLowerInvariant();

    /// <summary>The name a new sticker gets, and how each collection reads on the page.</summary>
    public static string Label(TagCollection collection) => collection switch
    {
        TagCollection.Vinyl => "Vinyl",
        TagCollection.Cds => "CDs",
        TagCollection.Cassettes => "Cassettes",
        TagCollection.Music => "All music",
        TagCollection.Movies => "Movies & TV",
        TagCollection.Games => "Games",
        TagCollection.Books => "Books",
        TagCollection.Wishlist => "Wishlist",
        TagCollection.Everything => "Whole library",
        _ => collection.ToString(),
    };

    /// <summary>The stickers offered first: one each for vinyl, CDs, movies, games and books.</summary>
    public static IReadOnlyList<TagCollection> StarterSet { get; } =
        [TagCollection.Vinyl, TagCollection.Cds, TagCollection.Movies, TagCollection.Games, TagCollection.Books];
}
