using System.Globalization;
using LifeHub.Core.MediaVault.Export;

namespace LifeHub.Core.Closet;

/// <summary>The closet as a spreadsheet: one row per piece, photos left out.</summary>
public static class ClosetCsv
{
    private static readonly string[] Header = ["Name", "Type", "Color", "Second color", "Pattern", "Brand", "Size", "Fabric", "Notes", "Checked", "Added", "Last worn"];

    public static string Write(IEnumerable<ClothingItem> items, IReadOnlyDictionary<int, DateOnly>? lastWorn = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        var rows = items.OrderBy(i => ClosetViews.GroupOf(i.Kind)).ThenBy(i => i.Kind).ThenBy(i => i.Id).Select(i => new[]
        {
            ClosetViews.NameOf(i), ClosetViews.Label(i.Kind), i.Color is { } c ? ClosetViews.Label(c) : "", i.SecondColor is { } s ? ClosetViews.Label(s) : "",
            i.Pattern?.ToString() ?? "", i.Brand ?? "", i.Size ?? "", i.Material ?? "", i.Notes ?? "", i.Checked ? "yes" : "no",
            i.CreatedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            lastWorn is not null && lastWorn.TryGetValue(i.Id, out var worn) ? worn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "",
        });
        return string.Concat(rows.Prepend(Header).Select(r => string.Join(',', r.Select(CollectionCsv.Escape)) + "\r\n"));
    }
}
