using System.Globalization;
using LifeHub.Core.MediaVault;
using LifeHub.Core.MediaVault.Entities;
using LifeHub.Core.MediaVault.Services;
using LifeHub.Infrastructure.MediaVault.Library;
using LifeHub.Web.Shell;
using MudBlazor;

namespace LifeHub.Web.MediaVault;

/// <summary>Finds records in the collection and on the wishlist from the command palette.</summary>
public sealed class MediaVaultPaletteProvider(LibraryQueries queries) : IPaletteProvider
{
    public const string CollectionGroup = "Your collection";
    public const string WishlistGroup = "Wishlist";
    private const int Limit = 8;

    public async Task<IReadOnlyList<PaletteItem>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        var snapshot = await queries.LoadAsync(cancellationToken);
        return Find(snapshot.Tiles, snapshot.Wishlist, query);
    }

    /// <summary>
    /// Every word of the query must appear in the title, artist, label, catalog number or barcode
    /// (in any order); the palette then ranks the matches. Catalog numbers match with or without spaces.
    /// </summary>
    public static IReadOnlyList<PaletteItem> Find(IEnumerable<LibraryTile> tiles, IEnumerable<Release> wishlist, string query)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return [];

        var items = new List<PaletteItem>();
        foreach (var tile in tiles)
        {
            var hay = Haystack(tile.Releases);
            if (!Matches(hay, words)) continue;
            var r = tile.Primary;
            items.Add(new PaletteItem(
                $"mv-{tile.GroupKey}", CollectionGroup, r.Title, IconFor(r),
                Href: MediaUrls.Item(tile.GroupKey),
                Subtitle: Subtitle(r, tile.CopyCount > 1 ? $"{tile.CopyCount} copies" : null),
                ImageUrl: MediaUrls.Cover(r),
                Keywords: hay));
            if (items.Count == Limit) break;
        }

        var wished = 0;
        foreach (var r in wishlist)
        {
            var hay = Haystack([r]);
            if (!Matches(hay, words)) continue;
            items.Add(new PaletteItem(
                $"mv-wish-{r.Id}", WishlistGroup, r.Title, Icons.Material.Rounded.FavoriteBorder,
                Href: "/media/wishlist",
                Subtitle: Subtitle(r, "On your wishlist"),
                ImageUrl: MediaUrls.Cover(r),
                Keywords: hay));
            if (++wished == 4) break;
        }
        return items;
    }

    private static string Haystack(IEnumerable<Release> releases) => string.Join(' ', releases.SelectMany(r => new[]
    {
        r.Title, r.ArtistDisplay, r.LabelName, r.CatalogNumber, r.CatalogNumber?.Replace(" ", "", StringComparison.Ordinal), r.Barcode,
    }).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase));

    private static bool Matches(string hay, string[] words) =>
        words.All(w => hay.Contains(w, StringComparison.CurrentCultureIgnoreCase));

    private static string Subtitle(Release r, string? extra) => string.Join(" · ", new[]
    {
        r.ArtistDisplay,
        r.Year?.ToString(CultureInfo.InvariantCulture),
        r.Format.ToString(),
        extra,
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    private static string IconFor(Release r) => r.MediaType switch
    {
        MediaType.Book => Icons.Material.Rounded.MenuBook,
        MediaType.Game => Icons.Material.Rounded.SportsEsports,
        MediaType.Movie => Icons.Material.Rounded.Movie,
        _ => Icons.Material.Rounded.Album,
    };
}
