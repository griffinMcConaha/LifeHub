using LifeHub.Core.MediaVault.Entities;

namespace LifeHub.Web.MediaVault;

/// <summary>Where each collection sticker lands (decision 064): a library tab, with a format picked for music.</summary>
public static class CollectionLinks
{
    /// <summary>The path a sticker's short link is served at: <c>/t/{code}</c>.</summary>
    public const string TagPrefix = "/t/";

    public static string TagPath(string code) => TagPrefix + code;

    public static string For(TagCollection collection) => collection switch
    {
        TagCollection.Vinyl => "/media?tab=music&format=vinyl",
        TagCollection.Cds => "/media?tab=music&format=cd",
        TagCollection.Cassettes => "/media?tab=music&format=cassette",
        TagCollection.Music => "/media?tab=music",
        TagCollection.Movies => "/media?tab=movies",
        TagCollection.Games => "/media?tab=games",
        TagCollection.Books => "/media?tab=books",
        TagCollection.Wishlist => "/media?tab=wishlist",
        _ => "/media",
    };

    /// <summary>Where a sticker that isn't set up goes: the NFC tags page, ready to say what it opens.</summary>
    public static string SetUp(string code) => "/media/tags?code=" + Uri.EscapeDataString(code);
}
